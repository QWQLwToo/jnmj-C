  function steamRequest(a, stage, url, body, manual = false) {
    active(a); a.stage = stage;
    parseURL(url, STEAM_HOSTS, stage);
    const started = performance.now();
    return new Promise((resolve, reject) => {
      let done = false, handle;
      const finish = (error, response) => {
        if (done) return;
        done = true; clearTimeout(timer); a.requests.delete(cancel);
        record(stage, started, response?.status || 0, error?.message);
        error ? reject(error) : resolve(response);
      };
      const cancel = () => { finish(failure('REQUEST_CANCELLED', stage)); handle?.abort(); };
      const timer = setTimeout(() => { finish(failure('REQUEST_TIMEOUT', stage)); handle?.abort(); }, 25000);
      a.requests.add(cancel);
      try {
        handle = GM_xmlhttpRequest({method: body === undefined ? 'GET' : 'POST', url,
          timeout: 25000, nocache: true, anonymous: true, cookieScope: a.state,
          responseType: 'text', cookie: a.cookies.header(url),
          ...(manual ? {redirect: 'manual'} : {}),
          headers: {Accept: '*/*', 'Content-Type': 'application/x-www-form-urlencoded'},
          data: body === undefined ? undefined : new URLSearchParams(body).toString(),
          onload: r => {
            if (done) return;
            try {
              active(a); parseURL(r.finalUrl || url, STEAM_HOSTS, stage);
              assert(r.status >= 200 && r.status < (manual ? 400 : 300), 'HTTP_' + r.status, stage);
              // TM's fetch-backed manual redirect can omit the empty body.
              if (manual && r.status >= 300 && r.responseText == null) r.responseText = '';
              assert(typeof r.responseText === 'string' && r.responseText.length <= 524288, 'RESPONSE_TOO_LARGE', stage);
              if (stage === 'steam_preflight') console.info('[统一登录器]', JSON.stringify({stage,
                status: r.status, hasLocation: !!responseHeader(r.responseHeaders, 'location'),
                hasSetCookie: !!responseHeader(r.responseHeaders, 'set-cookie')}));
              a.cookies.read(r.responseHeaders || '', r.finalUrl || url);
              finish(null, r);
            } catch (error) { finish(error); }
          },
          onerror: () => finish(failure('NETWORK_ERROR', stage)),
          ontimeout: () => finish(failure('REQUEST_TIMEOUT', stage)),
          onabort: () => finish(failure('REQUEST_CANCELLED', stage))
        });
      } catch (_) { finish(failure('GM_REQUEST_UNAVAILABLE', stage)); }
    });
  }
  async function steamAPI(a, method, input, stage) {
    assert(['BeginAuthSessionViaQR', 'PollAuthSessionStatus'].includes(method), 'ENDPOINT_INVALID', stage);
    const r = await steamRequest(a, stage, 'https://api.steampowered.com/IAuthenticationService/' + method + '/v1/',
      {input_json: JSON.stringify(input)});
    const result = responseHeader(r.responseHeaders, 'x-eresult');
    assert(result === '1', 'STEAM_RESULT_' + (/^\d+$/.test(result) ? result : 'MISSING'), stage);
    let value;
    try { value = JSON.parse(r.responseText).response; } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(value && typeof value === 'object' && !Array.isArray(value), 'RESPONSE_SCHEMA_CHANGED', stage);
    return value;
  }
  function steamQRURL(value) {
    const u = parseURL(value, new Set(['s.team']), 'steam_qr');
    assert(/^\/q\/\d+\/\d+$/.test(u.pathname) && !u.search && !u.hash, 'STEAM_QR_TARGET_MISMATCH', 'steam_qr');
    return u.href;
  }
  function renderSteamQR(a) {
    const matrix = encodeBiliQR(steamQRURL(a.steamChallenge.challenge_url), {ecc: 'M'});
    assert(matrix, 'STEAM_QR_ENCODING_FAILED', 'steam_qr');
    const size = matrix.size + 8, rects = [];
    for (let y = 0; y < matrix.size; y++) for (let x = 0; x < matrix.size; x++) {
      if (matrix.modules[y][x]) rects.push(`<rect x="${x + 4}" y="${y + 4}" width="1" height="1"/>`);
    }
    hideQR(a);
    a.image = URL.createObjectURL(new Blob([
      `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size} ${size}" width="280" height="280" shape-rendering="crispEdges"><rect width="100%" height="100%" fill="white"/><g fill="black">${rects.join('')}</g></svg>`
    ], {type: 'image/svg+xml'}));
    ui.screen.alt = 'Steam 登录'; ui.screen.src = a.image; ui.screen.hidden = false;
  }
  function steamCheckpoint(a) {
    // One owned attempt, 30-minute local diagnostic retention, private extension
    // storage. It is not a claim about Steam token lifetime. No QR is persisted.
    if (!a.steamWeb && !a.steam) return;
    a.steamPendingUntil ||= Date.now() + 1800000;
    GM_setValue(STEAM_PENDING_KEY, {v: 1, state: a.state, expires: a.steamPendingUntil,
      steamWeb: a.steamWeb, steam: a.steam, cookies: [...a.cookies.items.entries()]});
  }
  function restoreSteamCheckpoint(a) {
    const r = GM_getValue(STEAM_PENDING_KEY, null);
    if (!r) return;
    if (r.v !== 1 || !/^[a-f0-9]{32}$/.test(r.state) || !(r.expires > Date.now()) || r.expires > Date.now() + 1800000) {
      GM_deleteValue(STEAM_PENDING_KEY); return;
    }
    if (r.steam) a.steam = validateSteamAuth(r.steam);
    if (r.steamWeb) {
      fields(r.steamWeb, ['refresh_token', 'steamID'], 'steam_restore');
      assert((r.steamWeb.sessionid === '' && !r.steamWeb.finalized) || /^[a-f0-9]{24,64}$/.test(r.steamWeb.sessionid), 'STEAM_SESSION_COOKIE_UNAVAILABLE', 'steam_restore');
      assert(/^\d{17}$/.test(r.steamWeb.steamID), 'STEAM_ACCOUNT_INVALID', 'steam_restore');
      a.steamWeb = r.steamWeb;
    }
    assert(Array.isArray(r.cookies) && r.cookies.length <= 40, 'STEAM_COOKIE_SCHEMA_CHANGED', 'steam_restore');
    for (const [key, c] of r.cookies) {
      assert(typeof key === 'string' && c && ['steamcommunity.com', 'steampowered.com', 'login.steampowered.com'].includes(c.domain) &&
        typeof c.name === 'string' && typeof c.value === 'string' && c.value.length <= 16384 && !/[\r\n;]/.test(c.value) &&
        typeof c.path === 'string' && c.path.startsWith('/'), 'STEAM_COOKIE_SCHEMA_CHANGED', 'steam_restore');
      a.cookies.items.set(key, c);
    }
    a.state = r.state; a.steamPendingUntil = r.expires; a.expires = r.expires;
  }
  function steamJWTPayload(token) {
    const parts = String(token).split('.');
    assert(parts.length === 3 && parts[1].length < 16384, 'STEAM_TOKEN_SCHEMA_CHANGED', 'steam_poll');
    try { return JSON.parse(atob(parts[1].replace(/-/g, '+').replace(/_/g, '/'))); }
    catch (_) { throw failure('STEAM_TOKEN_SCHEMA_CHANGED', 'steam_poll'); }
  }
  function validateSteamAuth(value) {
    const r = fields(value, ['access_token', 'steamID'], 'steam_auth');
    assert(/^\d{17}$/.test(r.steamID), 'STEAM_ACCOUNT_INVALID', 'steam_auth');
    assert(Number.isFinite(value.retainedUntil) && value.retainedUntil > Date.now() && value.retainedUntil <= Date.now() + 86400000,
      'SAVED_SESSION_EXPIRED', 'steam_auth');
    const expires = Number(value.expires) || 0;
    assert(expires === 0 || (Number.isFinite(expires) && expires > Date.now()), 'SAVED_SESSION_EXPIRED', 'steam_auth');
    return {...r, expires, retainedUntil: value.retainedUntil};
  }
  function steamOAuthCallback(a, raw) {
    const u = parseURL(raw, new Set(['10th-ly-login.sanguosha.com']), 'steam_oauth');
    const p = uniqueParams(u.hash.slice(1), 'steam_oauth');
    assert(p.state === a.state, 'STEAM_STATE_MISMATCH', 'steam_oauth');
    const {access_token} = fields(p, ['access_token'], 'steam_oauth');
    const seconds = Number(p.expires_in) || 0;
    assert(seconds >= 0 && seconds < 1e10, 'STEAM_TOKEN_SCHEMA_CHANGED', 'steam_oauth');
    if (p.steamid) assert(p.steamid === a.steamWeb.steamID, 'ACCOUNT_MISMATCH', 'steam_oauth');
    return {access_token, steamID: a.steamWeb.steamID, expires: seconds ? Date.now() + seconds * 1000 : 0,
      retainedUntil: Date.now() + 86400000};
  }
  function steamConsent(a, html, permission = false) {
    // Official /oauth/login response: #openidForm posts to /oauth/auth.
    // Parse inert HTML, bind every authorization to the original app/state.
    const doc = new DOMParser().parseFromString(html, 'text/html');
    const forms = doc.querySelectorAll(permission ? 'form#authForm' : 'form#openidForm');
    assert(forms.length === 1, 'STEAM_OAUTH_FORM_UNAVAILABLE', 'steam_oauth');
    const form = forms[0];
    const target = new URL(form.getAttribute('action'), 'https://steamcommunity.com');
    assert(target.href === 'https://steamcommunity.com/oauth/' + (permission ? 'auth_response' : 'auth') &&
      form.getAttribute('method')?.toUpperCase() === 'POST', 'STEAM_OAUTH_FORM_TARGET_MISMATCH', 'steam_oauth');
    const params = Object.create(null);
    const allowed = new Set(permission ? ['client_id', 'redirect_uri', 'state', 'nonce', 'response_type', 'client_nonce'] :
      ['action', 'client_id', 'state', 'mobileminimal', 'response_type', 'client_nonce', 'nonce']);
    for (const input of form.querySelectorAll('input[type="hidden"]')) {
      const name = input.getAttribute('name'), value = input.getAttribute('value') || '';
      assert(allowed.has(name) && !Object.hasOwn(params, name), 'STEAM_OAUTH_FORM_SCHEMA_CHANGED', 'steam_oauth');
      params[name] = value;
    }
    console.info('[统一登录器]', JSON.stringify({stage: 'steam_consent', action: params.action,
      appMatches: params.client_id === STEAM_APP, stateMatches: params.state === a.state,
      hasNonce: !!params.nonce, hasClientNonce: !!params.client_nonce, permission}));
    assert(params.client_id === STEAM_APP && params.state === a.state && params.response_type === 'token' &&
      (permission || params.mobileminimal === '1'), 'STEAM_OAUTH_FORM_BINDING_MISMATCH', 'steam_oauth');
    assert(params.nonce, 'STEAM_OAUTH_FORM_SCHEMA_CHANGED', 'steam_oauth');
    if (permission) {
      assert(params.redirect_uri === 'https://10th-ly-login.sanguosha.com/steam/oauth/callback.html',
        'STEAM_OAUTH_FORM_TARGET_MISMATCH', 'steam_oauth');
      const scopes = [...form.querySelectorAll('.oauthPermissionText')].map(x => x.textContent.trim());
      console.info('[统一登录器]', JSON.stringify({stage: 'steam_permission', scopes}));
      assert(scopes.length === 1 && /SteamID/.test(scopes[0]), 'STEAM_OAUTH_SCOPE_CHANGED', 'steam_oauth');
      params.response = 'allow';
    } else assert(params.action === 'steam_openid_login', 'STEAM_OAUTH_FORM_SCHEMA_CHANGED', 'steam_oauth');
    return params;
  }
  async function prepareSteamSession(a) {
    // Community setup is deferred until after QR authorization; it is still mandatory.
    const initial = await steamRequest(a, 'steam_preflight', steamOAuthURL(a.state), undefined, true);
    const redirect = responseHeader(initial.responseHeaders, 'location');
    assert(redirect && initial.status >= 300, 'STEAM_REDIRECT_UNAVAILABLE', 'steam_preflight');
    const target = new URL(redirect, steamOAuthURL(a.state));
    assert(target.origin === 'https://steamcommunity.com' && target.pathname === '/oauth/loginform/',
      'STEAM_PREFLIGHT_SESSION_PRESENT', 'steam_preflight');
    let sid = a.cookies.forURL('https://steamcommunity.com/').find(c => c.name === 'sessionid')?.value;
    if (!sid) {
      // Fetch-backed manual redirects omit Set-Cookie in Chrome. The official
      // login document publishes this same CSRF session in g_sessionID.
      // Read only that scalar; never execute the returned document.
      const page = await steamRequest(a, 'steam_session', target.href);
      const end = new URL(page.finalUrl || target.href);
      assert(end.origin === target.origin && end.pathname === target.pathname,
        'STEAM_SESSION_PAGE_MISMATCH', 'steam_session');
      sid = a.cookies.forURL(target.href).find(c => c.name === 'sessionid')?.value;
      if (!sid) {
        const matches = [...page.responseText.matchAll(/\bg_sessionID\s*=\s*["']([a-f0-9]{24,64})["']\s*;/g)];
        assert(matches.length === 1, 'STEAM_SESSION_COOKIE_UNAVAILABLE', 'steam_session');
        sid = matches[0][1];
        a.cookies.read('Set-Cookie: sessionid=' + sid + '; Path=/; Secure', target.href);
      }
    }
    assert(sid && /^[a-f0-9]{24,64}$/.test(sid), 'STEAM_SESSION_COOKIE_UNAVAILABLE', 'steam_preflight');
    a.steamSessionID = sid;
  }
  async function prepareSteam(a) {
    for (let attempt = 1; attempt <= 4; attempt++) {
      active(a);
      try {
        a.steamChallenge = await steamAPI(a, 'BeginAuthSessionViaQR',
          {device_details: {device_friendly_name: navigator.userAgent, platform_type: 2}, website_id: 'Community'}, 'steam_qr');
        break;
      } catch (error) {
        active(a);
        if (!['NETWORK_ERROR', 'REQUEST_TIMEOUT'].includes(error.message) || attempt === 4) throw error;
        a.stage = 'steam_qr_retry';
        a.qrRetryNumber = attempt;
        console.info('[统一登录器]', JSON.stringify({stage: 'steam_qr_retry', attempt, maxAttempts: 4, code: error.message}));
        await sleep(attempt * 1000);
      }
    }
    fields(a.steamChallenge, ['client_id', 'request_id', 'challenge_url'], 'steam_qr');
    assert(/^\d+$/.test(a.steamChallenge.client_id) && Number(a.steamChallenge.interval) > 0 &&
      Number(a.steamChallenge.interval) <= 30, 'STEAM_QR_SCHEMA_CHANGED', 'steam_qr');
    renderSteamQR(a);
  }
  async function waitForSteam(a) {
    prefetchEntryArtwork(a);
    let transientFailures = 0;
    while (!a.steamWeb) {
      await sleep(Math.max(1000, Number(a.steamChallenge.interval) * 1000)); active(a);
      let r;
      try {
        r = await steamAPI(a, 'PollAuthSessionStatus',
          {client_id: a.steamChallenge.client_id, request_id: a.steamChallenge.request_id}, 'steam_poll');
        transientFailures = 0;
      } catch (error) {
        if (['NETWORK_ERROR', 'REQUEST_TIMEOUT'].includes(error.message) && ++transientFailures <= 3 && Date.now() < a.expires) continue;
        throw error;
      }
      if (r.refresh_token) {
        const {refresh_token, access_token} = fields(r, ['refresh_token', 'access_token'], 'steam_poll');
        // Parsing is only for correlation; server verification remains mandatory.
        const token = steamJWTPayload(access_token);
        assert(/^\d{17}$/.test(token.sub) && Number(token.exp) * 1000 > Date.now(), 'STEAM_ACCOUNT_INVALID', 'steam_poll');
        a.steamWeb = {refresh_token, steamID: token.sub, sessionid: a.steamSessionID || ''};
        a.expires = Date.now() + 1800000;
        steamCheckpoint(a); hideQR(a); delete a.steamChallenge;
        return;
      }
      assert(!r.agreement_session_url, 'STEAM_AGREEMENT_REQUIRED', 'steam_poll');
      if (r.new_client_id) {
        assert(/^\d+$/.test(r.new_client_id), 'STEAM_QR_SCHEMA_CHANGED', 'steam_poll');
        a.steamChallenge.client_id = r.new_client_id;
      }
      if (r.new_challenge_url) { a.steamChallenge.challenge_url = steamQRURL(r.new_challenge_url); renderSteamQR(a); }
    }
  }
  async function authorizeSteam(a) {
    const w = a.steamWeb;
    if (!w.finalized && !w.sessionid) {
      await prepareSteamSession(a);
      w.sessionid = a.steamSessionID;
      steamCheckpoint(a);
    }
    if (!w.finalized) {
      const r = await steamRequest(a, 'steam_finalize', 'https://login.steampowered.com/jwt/finalizelogin',
        {nonce: w.refresh_token, sessionid: w.sessionid, redir: steamOAuthURL(a.state)});
      let value;
      try { value = JSON.parse(r.responseText); } catch (_) { throw failure('INVALID_JSON', 'steam_finalize'); }
      assert(String(value.steamID) === w.steamID, 'ACCOUNT_MISMATCH', 'steam_finalize');
      assert(Array.isArray(value.transfer_info), 'RESPONSE_SCHEMA_CHANGED', 'steam_finalize');
      const transfers = value.transfer_info.filter(t => {
        try { return new URL(t.url).origin === 'https://steamcommunity.com'; } catch (_) { return false; }
      });
      assert(transfers.length === 1, 'STEAM_TRANSFER_UNAVAILABLE', 'steam_finalize');
      const transfer = transfers[0];
      const u = parseURL(transfer.url, new Set(['steamcommunity.com']), 'steam_transfer');
      assert(u.pathname === '/login/settoken', 'STEAM_TRANSFER_TARGET_MISMATCH', 'steam_transfer');
      fields(transfer.params, ['nonce', 'auth'], 'steam_transfer');
      w.transfer = transfer; w.finalized = true; steamCheckpoint(a);
    }
    if (!w.transferred) {
      const r = await steamRequest(a, 'steam_transfer', w.transfer.url, {...w.transfer.params, steamID: w.steamID});
      let value;
      try { value = JSON.parse(r.responseText); } catch (_) { throw failure('INVALID_JSON', 'steam_transfer'); }
      assert(value.result === 1, 'STEAM_TRANSFER_REJECTED', 'steam_transfer');
      w.transferred = true; steamCheckpoint(a);
    }
    let r = await steamRequest(a, 'steam_oauth', steamOAuthURL(a.state), undefined, true);
    if (!responseHeader(r.responseHeaders, 'location') && r.status === 200) {
      const params = steamConsent(a, r.responseText);
      r = await steamRequest(a, 'steam_consent', 'https://steamcommunity.com/oauth/auth', params, true);
    }
    if (!responseHeader(r.responseHeaders, 'location') && r.status === 200) {
      const params = steamConsent(a, r.responseText, true);
      r = await steamRequest(a, 'steam_permission', 'https://steamcommunity.com/oauth/auth_response', params, true);
    }
    const redirect = responseHeader(r.responseHeaders, 'location');
    assert(redirect, 'STEAM_OAUTH_REDIRECT_UNAVAILABLE', 'steam_oauth');
    a.steam = steamOAuthCallback(a, new URL(redirect, steamOAuthURL(a.state)).href);
    steamCheckpoint(a);
  }
  function steamSigned(access_token, timestamp = Math.floor(Date.now() / 1000)) {
    return {access_token, timestamp, sign: md5('access_token=' + access_token + '&timestamp=' + timestamp + '9YeFQW05TdB8JHjDsc1XiU6tOrm4xvk2')};
  }
  async function exchangeSteam(a) {
    if (!a.steam && !a.steamWeb) {
      if (!a.steamChallenge) await prepareSteam(a);
      else if (!a.image) renderSteamQR(a);
      await waitForSteam(a);
    }
    if (!a.steam) await authorizeSteam(a);
    if (!a.steam.web) a.steam = validateSteamAuth(a.steam); /* 网页登录的令牌直接来自 Steam 回调，没有扫码那条链上的 steamID 可对 */
    if (!a.grant) {
      a.stage = 'steam_grant';
      const r = await transport(a, 'https://10th-ly-login.sanguosha.com/steam/oauth/login',
        {body: steamSigned(a.steam.access_token), form: true, limit: 131072});
      let value;
      try { value = JSON.parse(r.responseText); } catch (_) { throw failure('INVALID_JSON', 'steam_grant'); }
      success(value, 'steam_grant');
      console.info('[统一登录器]', JSON.stringify({stage: 'steam_grant_schema', fields: Object.keys(value.data || {}), channel: value.data?.channel_id}));
      const grant = validateSteamGrant(value.data);
      assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'steam_grant');
      a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000;
      remember(a); GM_deleteValue(STEAM_PENDING_KEY); delete a.steamWeb; a.cookies.clear();
    }
    return a.grant;
  }

