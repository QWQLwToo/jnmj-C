  const CHANNEL_ADAPTERS = Object.freeze({
    vivo: exchangeVivo, huawei: exchangeHuawei, honor: exchangeHonor, xiaomi: exchangeXiaomi,
    steam: exchangeSteam, bilibili: exchangeBili, oppo: exchangeOppo
  });
  async function exchange(a) {
    active(a);
    if (Object.hasOwn(CHANNEL_ADAPTERS, a.provider)) return CHANNEL_ADAPTERS[a.provider](a);
    if (a.provider === 'wx' && !a.wegame && !a.wxCode) {
      if (!a.wxUUID) await prepareWX(a);
      await waitForWX(a);
    }
    if (a.provider !== 'wx' && !a.qq && !a.wegame) {
      if (!a.redirect) { if (!a.image) await prepare(a); await waitForQQ(a); }
      a.qq = await redeem(a);
      hideQR(a); a.cookies.clear(); a.qrsig = ''; a.redirect = '';
    }
    if (!a.wegame) {
      if (!a.wegameResponse) a.wegameResponse = await json(a, 'wegame', 'https://m.wegame.com.cn/web/oauth2.0/union_login', {
        appid: CONFIG.wga_appid, app_key: CONFIG.wga_app_key, login_type: 'game_login',
        third_type: a.provider === 'wx' ? 1 : 0, login_state_type: a.provider === 'wx' ? 1 : 2,
        login_state_openid: a.provider === 'wx' ? '' : a.qq.openid,
        login_state_token: a.provider === 'wx' ? a.wxCode : a.qq.access_token
      });
      const r = success(a.wegameResponse, 'wegame');
      a.wegame = {...fields(r, ['openid', 'access_token'], 'wegame'),
        uid: String(r.pc_rail_id || r.openid), channel: String(r.channel_result || '00000000'),
        ...nativeSession(r)};
    }
    if (a.wegame.atExpires && Date.now() >= a.wegame.atExpires) await refreshNative(a);
    const wg = a.wegame;
    if (!a.channel) {
      const r = await json(a, 'channel', queryURL('https://m.wegame.com.cn/web/oauth2.0/get_channel_info', {
        access_token: wg.access_token, channel: '00000000'
      }));
      a.channel = String(r.last_month_channel || wg.channel);
    }
    if (!a.session) {
      const ext = {session_type: 'st_dummy', sessionId: 'hy_gameid', pfkey: 'pfKey',
        pf: (a.provider === 'wx' ? 'WeChat' : 'QQ') + '_m-' + a.channel + '-android-00000000-wegame_m_' + CONFIG.wga_appid + '_' + wg.uid,
        openid: wg.openid, openkey: wg.access_token};
      const r = success(await json(a, 'sgs_session', 'https://anysdk.dobest.cn/v1/login', {
        appid: CONFIG.TD_SDK_APP_ID, channel: CONFIG.TD_CHANNEL_ID || CONFIG.channel_id || '',
        package_id: CONFIG.TD_CONFIG_ID, platform_id: CONFIG.any_platform_id, platform_name: CONFIG.any_platform_name,
        base: {group_id: CONFIG.TD_GROUP_ID || '0', device_id: a.device, version_code: '314', version_name: '1.0.314',
          device_mobile: '', device_network: '', device_os: 'android', device_os_version: '', device_pixel: '', device_type: '1', device_version_code: ''},
        ext: JSON.stringify(ext), data: {thirdparty: CONFIG.any_platform_name, pid: CONFIG.any_platform_id,
          gid: CONFIG.TD_SDK_APP_ID, uid: wg.uid, username: wg.openid, session: wg.access_token,
          thirdAdult: '0', thirdRealNameStatus: '0', thirdAge: '0'}
      }), 'sgs_session');
      let data = r.data;
      if (typeof data === 'string') {
        try { data = JSON.parse(data); } catch (_) { throw failure('RESPONSE_SCHEMA_CHANGED', 'sgs_session'); }
      }
      a.session = fields(data, ['session'], 'sgs_session').session;
    }
    if (!a.grant) {
      const r = success(await json(a, 'sgs_grant', queryURL('https://10th-sdk-login.sanguosha.com/wegame/app/login', {
        ticket: a.session, is_adult: '1' // Official SDK default for this verified route.
      })), 'sgs_grant');
      const grant = validateGrant(r.data);
      assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'sgs_grant');
      a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000;
      remember(a);
    }
    return a.grant;
  }

  // NativeLogin.loginSuccess (official APK 1.0.314) uses at_expires seconds
  // from receipt, minus one second, and saves ct for refresh_ct_proxy. The
  // server's is_timeout response revokes renewal. Never invent an 8-hour lease.
  function nativeSession(r) {
    const seconds = Number(r.at_expires);
    const atExpires = Number.isFinite(seconds) && seconds > 1 && seconds < 1e9 ?
      Date.now() + (seconds - 1) * 1000 : 0;
    const ct = typeof r.ct === 'string' && r.ct.length <= 32768 ? r.ct : '';
    return {atExpires, ct};
  }
  async function refreshNative(a) {
    assert(a.wegame.ct, 'SAVED_SESSION_EXPIRED', 'restore');
    const r = await json(a, 'channel_restore', 'https://m.wegame.com.cn/web/oauth2.0/refresh_ct_proxy', {
      appid: CONFIG.wga_appid, app_key: CONFIG.wga_app_key, openid: a.wegame.openid, ct: a.wegame.ct
    });
    if (Object.hasOwn(r, 'code')) success(r, 'channel_restore');
    assert(Number(r.is_timeout || 0) !== 1, 'SAVED_SESSION_EXPIRED', 'channel_restore');
    assert(!r.openid || r.openid === a.wegame.openid, 'ACCOUNT_MISMATCH', 'channel_restore');
    const auth = nativeSession(r);
    assert(auth.ct && auth.atExpires > Date.now(), 'RESPONSE_SCHEMA_CHANGED', 'channel_restore');
    a.wegame = {...a.wegame, ...fields(r, ['access_token'], 'channel_restore'), ...auth};
    if (a.account) remember(a);
  }
  function remembered() {
    const r = GM_getValue(SESSION_KEY, null);
    if (!r) return null;
    try {
      assert((r.v === 1 || r.v === 2) && ['qq', 'wx', 'bilibili', 'steam', 'oppo', 'xiaomi', 'vivo', 'huawei', 'honor'].includes(r.provider) &&
        typeof r.id === 'string' &&
        /^[a-f0-9]{32}$/.test(r.id), 'SAVED_SESSION_INVALID', 'restore');
      assert(Number.isFinite(r.created) && r.created <= Date.now(), 'SAVED_SESSION_INVALID', 'restore');
      if (r.provider === 'oppo') {
        // Legacy sessions paired an account token with a fixed ID. Ignore
        // them without deleting other stored state; require a fresh scan.
        if (r.oppo?.credentialType !== 'game-ticket') return null;
        const oppo = {...fields(r.oppo, ['token', 'ssoid'], 'restore'), credentialType: 'game-ticket'};
        return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: 'oppo', created: r.created, oppo};
      }
      // Channel game sessions are restored like QQ/WX tokens: each refresh
      // re-validates them with AnySDK; a rejection forgets them and rescans.
      if (r.provider === 'xiaomi' || r.provider === 'vivo') {
        const saved = r[r.provider];
        const credential = {...fields(saved, ['uid', 'session'], 'restore'),
          username: typeof saved.username === 'string' ? saved.username.slice(0, 128) : ''};
        return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: r.provider, created: r.created,
          [r.provider]: credential};
      }
      if (r.provider === 'huawei') {
        const saved = r.huawei?.auth;
        const auth = {...fields(saved, ['uid', 'session'], 'restore'),
          username: typeof saved.username === 'string' ? saved.username.slice(0, 128) : '', expires: Number(saved.expires)};
        assert(auth.expires > Date.now(), 'SAVED_SESSION_EXPIRED', 'restore');
        return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: 'huawei', created: r.created,
          huawei: {auth, gameUID: fields(r.huawei, ['gameUID'], 'restore').gameUID}};
      }
      if (r.provider === 'honor') {
        const auth = {...fields(r.honor?.auth, ['uid', 'session'], 'restore'), expires: Number(r.honor.auth.expires) || 0};
        assert(!auth.expires || auth.expires > Date.now(), 'SAVED_SESSION_EXPIRED', 'restore');
        return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: 'honor', created: r.created, honor: {auth}};
      }
      if (r.provider === 'steam') {
        return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: 'steam', created: r.created,
          steam: validateSteamAuth(r.steam)};
      }
      if (r.provider === 'bilibili') {
        const bili = validateBiliAuth(r.bili);
        assert(bili.expires * 1000 > Date.now(), 'SAVED_SESSION_EXPIRED', 'restore');
        return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: 'bilibili', created: r.created, bili};
      }
      const wg = fields(r.wegame, ['openid', 'access_token', 'uid', 'channel'], 'restore');
      wg.ct = typeof r.wegame.ct === 'string' && r.wegame.ct.length <= 32768 ? r.wegame.ct : '';
      wg.atExpires = Number(r.wegame.atExpires) || 0;
      assert(Number.isFinite(wg.atExpires) && wg.atExpires >= 0 && wg.atExpires < 1e14,
        'SAVED_SESSION_INVALID', 'restore');
      // v1 discarded the server expiry/refresh token. Migrate without resetting
      // its authorization: the SGS service still verifies that existing token.
      if (wg.atExpires && Date.now() >= wg.atExpires && !wg.ct) throw failure('SAVED_SESSION_EXPIRED', 'restore');
      return {...fields(r, ['id', 'account', 'device'], 'restore'), v: 2, provider: r.provider,
        created: r.created, wegame: wg};
    } catch (error) {
      GM_deleteValue(SESSION_KEY);
      lifecycle('session.forgotten', {...sessionFacts(r), reason: error?.message || 'SAVED_SESSION_INVALID'});
      return null;
    }
  }
  function remember(a) {
    const previous = GM_getValue(SESSION_KEY, null);
    const fresh = !a.savedId;
    if (fresh) { a.savedId = random(); a.created = Date.now(); }
    a.expires = Infinity; // QR deadline is not an authenticated session lifetime.
    if (previous?.id && previous.id !== a.savedId) {
      lifecycle('session.overwritten', {...sessionFacts(previous), byProvider: a.provider || 'qq', byAccount: a.account ?? null});
    }
    const channelName = c => typeof c.username === 'string' ? c.username.slice(0, 128) : '';
    const auth = a.provider === 'xiaomi' || a.provider === 'vivo' ? {[a.provider]: {
        ...fields(a[a.provider], ['uid', 'session'], 'remember'), username: channelName(a[a.provider])}} :
      a.provider === 'huawei' ? {huawei: {auth: {...fields(a.huawei.auth, ['uid', 'session'], 'remember'),
        username: channelName(a.huawei.auth), expires: a.huawei.auth.expires}, gameUID: a.huawei.gameUID}} :
      a.provider === 'honor' ? {honor: {auth: {...fields(a.honor.auth, ['uid', 'session'], 'remember'),
        expires: a.honor.auth.expires || 0}}} :
      a.provider === 'steam' ? {steam: validateSteamAuth(a.steam)} : a.provider === 'bilibili' ? {bili: validateBiliAuth(a.bili)} :
      a.provider === 'oppo' ? {oppo: {...fields(a.oppo, ['token', 'ssoid'], 'remember'),
        credentialType: a.oppo.credentialType}} :
      {wegame: {...fields(a.wegame, ['openid', 'access_token', 'uid', 'channel'], 'remember'),
        ct: a.wegame.ct || '', atExpires: a.wegame.atExpires || 0}};
    GM_setValue(SESSION_KEY, {v: 2, provider: a.provider || 'qq', id: a.savedId, created: a.created,
      account: a.account, device: a.device, ...auth});
    const expiresAt = authExpiry({provider: a.provider || 'qq', ...auth});
    if (fresh || previous?.id !== a.savedId) lifecycle('session.saved', {...sessionFacts(a), expiresAt});
    else if (authExpiry(previous) !== expiresAt) lifecycle('session.renewed', {...sessionFacts(a), expiresAt});
    delete a.qq; delete a.wxCode; delete a.wxUUID; delete a.wegameResponse;
  }
  function forget(a, reason = 'UNSPECIFIED') {
    if (a?.provider === 'steam') GM_deleteValue(STEAM_PENDING_KEY);
    const r = GM_getValue(SESSION_KEY, null);
    if (a?.savedId && r?.id === a.savedId) {
      GM_deleteValue(SESSION_KEY);
      lifecycle('session.forgotten', {...sessionFacts(r), reason});
    }
    try { if (sessionStorage.getItem(TAB_KEY) === a?.savedId) sessionStorage.removeItem(TAB_KEY); } catch (_) {}
    if (a?.savedId && GM_getValue(HANDOFF_KEY, null)?.id === a.savedId) GM_deleteValue(HANDOFF_KEY);
  }
  function invalidateOnError(a, error) {
    if (a && error.stage === 'channel_restore' && error.message === 'RESPONSE_SCHEMA_CHANGED') {
      // An unsupported renewal response is not proof of revoked credentials.
      // Keep the saved checkpoint until an explicit channel click replaces it;
      // never trap that click in the same failed renewal or auto-start a scan.
      a.renewalFailed = true;
    }
    if (/^OFFICIAL_REJECTED_|ACCOUNT_MISMATCH|SAVED_SESSION_EXPIRED|BILI_CHANNEL_MISMATCH/.test(error.message)) {
      // A protocol rejection must not silently spend another Steam scan.
      // Preserve the completed authorization checkpoint for explicit retry.
      if (a?.provider === 'steam' && a.steamWeb && error.message !== 'ACCOUNT_MISMATCH') return;
      forget(a, error.message); restoreMiddle(); clearAttempt();
    }
  }
  function unlock() {
    if (releaseLock) { releaseLock(); releaseLock = null; }
  }
  async function resume(reenter = false) {
    const saved = remembered();
    if (!saved) { lifecycle('restore.none'); return; }
    if (busy) return;
    const facts = sessionFacts(saved);
    lifecycle('restore.begin', facts);
    busy = true; setProvidersBusy(true);
    let mine = null;
    try {
      await acquireLock();
      assert(!disposed, 'PAGE_CLOSED', 'restore');
      attempt = {generation: ++attemptGeneration, state: random(), provider: saved.provider, savedId: saved.id, created: saved.created,
        expires: Infinity, device: saved.device, account: saved.account,
        wegame: saved.wegame, bili: saved.bili, steam: saved.steam, oppo: saved.oppo,
        xiaomi: saved.xiaomi, vivo: saved.vivo, huawei: saved.huawei, honor: saved.honor, stage: 'restore', cookies: new Cookies(), requests: new Set()};
      mine = attempt;
      // exchange renews expired tokens and validates live tokens with SGS.
      await exchange(attempt); await showMiddle(attempt);
      if (reenter) openGame(mine, true);
      lifecycle('restore.ok', {...facts, ageMs: sessionAge(saved.created), expiresAt: authExpiry(attempt)});
    } catch (error) {
      if (mine && attempt !== mine) return;
      lifecycle('restore.fail', {...facts, code: error?.message || 'LOGIN_FLOW_FAILED', stage: error?.stage || 'restore'});
      invalidateOnError(attempt, error);
      if (!disposed) errorUI(error);
    } finally { unlock(); busy = false; setProvidersBusy(false); }
  }

  function hideQR(a) {
    if (ui) { ui.screen.hidden = true; ui.screen.removeAttribute('src'); }
    if (ui?.oppoLink) { ui.oppoLink.hidden = true; ui.oppoLink.removeAttribute('href'); ui.oppoLink.textContent = ''; }
    if (a?.image) { URL.revokeObjectURL(a.image); a.image = ''; }
  }
  function setProvidersBusy(value) {
    for (const key of ['qq', 'wx', 'bilibili', 'steam', 'oppo', 'xiaomi', 'vivo', 'huawei', 'honor']) if (ui?.[key]) ui[key].disabled = value;
  }
  function clearAttempt() {
    const a = attempt; attempt = null;
    if (a) {
      for (const cancel of [...a.requests]) cancel();
      hideQR(a); a.cookies.clear();
      for (const key of Object.keys(a)) delete a[key];
    }
    unlock();
  }
  async function acquireLock() {
    assert(navigator.locks?.request, 'WEB_LOCKS_UNAVAILABLE', 'setup');
    return new Promise((resolve, reject) => {
      navigator.locks.request('jnd-wegame-qq-login', {ifAvailable: true}, async lock => {
        if (!lock) { reject(failure('OTHER_TAB_ACTIVE', 'setup')); return; }
        await new Promise(release => { releaseLock = release; resolve(); });
      }).catch(() => reject(failure('WEB_LOCK_FAILED', 'setup')));
    });
  }
  function errorUI(error) {
    const code = /^[A-Z][A-Z_0-9-]*$/.test(error?.message || '') ? error.message : 'LOGIN_FLOW_FAILED';
    const stage = /^[a-z_]+$/.test(error?.stage || '') ? error.stage : attempt?.stage || 'setup';
    const detail = {error: code, stage, version: VERSION};
    microError = {code, stage, provider: attempt?.provider || null};
    lifecycle('error', {code, stage, provider: attempt?.provider || null});
    const request = error.requestDiagnostic || (attempt?.provider === 'honor' ? attempt.requestDiagnostic : null);
    if (request) detail.request = request;
    ui.output.textContent = JSON.stringify(detail, null, request ? 2 : undefined);
    ui.menu.hidden = false; ui.handle.setAttribute('aria-expanded', 'true');
    record(stage, performance.now(), request?.status || 0, code);
  }
  function restoreMiddle() {
    if (!middle) return;
    middle.node.remove(); middle.box.classList.remove('jnd-wg-active');
    for (const [node, display] of middle.hidden) node.style.display = display;
    middle.box.classList.toggle('login-box-unity', middle.wasUnity);
    middle = null;
  }
  async function entryDOM(a) {
    const read = () => {
      const box = document.querySelector('.login-box'), choice = document.querySelector('#selectGame');
      return box && choice ? {box, choice} : null;
    };
    const found = read(); if (found) return found;
    return new Promise((resolve, reject) => {
      const done = (error, result) => {
        observer.disconnect(); clearTimeout(timer); a.requests.delete(cancel);
        if (error) reject(error); else resolve(result);
      };
      const cancel = () => done(failure('PAGE_CLOSED', 'entry_ui'));
      const observer = new MutationObserver(() => { const result = read(); if (result) done(null, result); });
      const timer = setTimeout(() => done(failure('OFFICIAL_ENTRY_DOM_CHANGED', 'entry_ui')), 10000);
      a.requests.add(cancel); observer.observe(document.documentElement, {childList: true, subtree: true});
    });
  }
  async function fetchEntryArtwork(a) {
    const stage = 'entry_config';
    // Public artwork only. Keep the foreground scan stage unchanged.
    const response = await transport(a, 'https://web-login-api.sanguosha.com/v1_1/background/info',
      {stage, limit: 131072});
    let value;
    try { value = JSON.parse(response.responseText); } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(value && typeof value === 'object' && !Array.isArray(value), 'RESPONSE_SCHEMA_CHANGED', stage);
    const result = success(value, stage);
    // Official /login/x/index uses MICRO_ENV_FLAG_10TH and only gameId 100.
    // 10th-client.0b24.js, checked 2026-09-21; SHA-256:
    // 8835472d253415c4e6b15c38083dd6a8e04737e11f13d76e685991cdc94ecc44.
    // Keep the official wide artwork and base 732px frame; do not stretch a
    // 273px tile from the three-entry page. Recheck config/DOM at runtime.
    const image = fields(result.data?.['100client_game'], ['img', 'flag_img'], stage);
    for (const value of Object.values(image)) parseURL(value, new Set(['wwwoss.sanguosha.com']), stage);
    active(a);
    return image;
  }
  function prefetchEntryImages(a, artwork) {
    for (const url of new Set(Object.values(artwork))) {
      active(a);
      const image = new Image(), started = performance.now();
      let settled = false;
      const finish = code => {
        if (settled) return;
        settled = true; clearTimeout(timer); a.requests.delete(cancel);
        image.onload = image.onerror = null;
        record('entry_image', started, 0, code);
        if (code) image.removeAttribute('src');
      };
      const cancel = () => finish('REQUEST_CANCELLED');
      const timer = setTimeout(() => finish('REQUEST_TIMEOUT'), 20000);
      a.requests.add(cancel);
      image.onload = () => finish();
      image.onerror = () => finish('ENTRY_IMAGE_LOAD_FAILED');
      // Same page and URLs as the final CSS backgrounds, so the browser can
      // reuse its image cache. No extra DOM, substitute artwork or login delay.
      image.src = url;
    }
  }
  function prefetchEntryArtwork(a) {
    // Scope to this attempt. Cancellation uses the same request registry.
    // Consume speculative failures immediately; the required path retries once.
    if (!a.entryArtwork) a.entryArtwork = fetchEntryArtwork(a).then(image => {
      prefetchEntryImages(a, image);
      return {image};
    }).catch(() => ({image: null}));
  }
  async function entryArtwork(a) {
    active(a); a.stage = 'entry_config';
    const cached = a.entryArtwork ? await a.entryArtwork : null;
    active(a);
    return cached?.image || await fetchEntryArtwork(a);
  }
  async function showMiddle(a) {
    active(a);
    if (middle) return;
    const image = await entryArtwork(a);
    // The official web nickname lookup accepts a CAS account name. There is
    // no verified pre-game UserID lookup for this channel; leave its slot empty.
    active(a);
    const {box, choice: officialChoice} = await entryDOM(a);
    active(a);
    const node = document.createElement('div'); node.id = 'jnd-wg-game-choice';
    node.className = officialChoice.className;
    const style = document.createElement('style');
    // The host pages share the base frame/account styles. These dimensions
    // come from 10th-client.0b24.css (SHA-256 75cc9ec8234a7b202897ab03c5e3ad0feb58e81f91e741fb385dc321dbc66b19).
    style.textContent = '.login-box.jnd-wg-active #sgsPassApp,.login-box.jnd-wg-active #toggleThirdLogin,.login-box.jnd-wg-active #selectGame{display:none!important}#jnd-wg-game-choice .game-item[gid="100"]{height:202px;width:550px;background-repeat:no-repeat;position:relative}#jnd-wg-game-choice .game-label{pointer-events:none}#jnd-wg-game-choice .goto-btn:disabled{opacity:.45;cursor:default}';
    const list = document.createElement('div'); list.className = 'game-list';
    const card = document.createElement('div'); card.className = 'game-item on';
    card.setAttribute('gid', '100');
    card.setAttribute('aria-label', '三国杀·一将成名');
    card.style.backgroundImage = 'url("' + image.img + '")';
    const flag = document.createElement('label'); flag.className = 'game-label';
    flag.style.backgroundImage = 'url("' + image.flag_img + '")'; card.append(flag);
    list.append(card);
    const row = document.createElement('div'); row.className = 'account-box';
    const accountInfo = document.createElement('div'); accountInfo.className = 'account-info';
    const name = document.createElement('span'); name.className = 'nickname ell'; name.textContent = '';
    const logout = document.createElement('a'); logout.className = 'quit-btn'; logout.href = '#'; logout.textContent = '退出登录';
    logout.addEventListener('click', e => { e.preventDefault(); void logoutAccount(a); });
    const enter = document.createElement('input'); enter.type = 'button'; enter.className = 'goto-btn'; enter.title = '进入游戏';
    enter.addEventListener('click', () => enterGame(a));
    accountInfo.append(name, logout); row.append(accountInfo, enter); node.append(style, list, row);
    const hidden = [...box.querySelectorAll('#sgsPassApp,#toggleThirdLogin,#selectGame')].map(el => [el, el.style.display]);
    for (const [el] of hidden) el.style.display = 'none';
    middle = {node, hidden, box, enter, wasUnity: box.classList.contains('login-box-unity')};
    box.classList.remove('login-box-unity');
    box.classList.add('jnd-wg-active'); box.append(node);
    a.stage = 'ready'; ui.output.textContent = '扫码成功';
  }
  // Presentation from https://login.dobest.cn/sdo/Logout/appLogout.php,
  // css/exit.css and images/{loading,bg}.png, checked 2026-09-21.
  // CSS SHA-256: 8958c4eea6d1d8b4d546ba8eb6b56c5b0ecf6b7d95c2001075e7568755241420.
  // These are the original sprites, not a remote executable dependency.
  const LOGOUT_ART = {
    loading: 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAQQAAAE8CAMAAAAR/z/4AAAAGXRFWHRTb2Z0d2FyZQBBZG9iZSBJbWFnZVJlYWR5ccllPAAAAVxQTFRF+Pj4+/v7+fn59vb29PT08PDw+vr68vLy9/f38fHx9fX18/Pz6urq5eXl4uLit7e3PK/o5ubm7Ozs7u7u6Ojo5+fn4+Pj4eHh6enp6+vr7e3t5OTk4ODgsLCwttr109PTvr6+7+/v5/P8/f7/bMPu9Pr+srKytbW1u7u71dXVwcHBurq6mNXzw+f4ubm5uLi4ysrK1tbWzc3Ny8vLxMTE19fX9/v+0uj5s7Oz8Pf9/P3/6vf97vb9dsXueMfvUbfqlM3xR7Pp7ff9xsbGz+v5uNv1zMzMxcXFvb29jNDxyOj5yOP4v7+/vN32j9HyasLtXbrrbsDttra20ez6RrLp2+36sbGx6PP8ZsDtwMDAuuP3rtz19vv+vOT3tLS0RLLpw8PDwsLCzs7OrNz18fj9RrPpyMjIycnJ0un5ZL/t6vT87/f9acLtvLy8/Pz83d3d/f39/v7+////AAAAgBjaegAAAHR0Uk5T/////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////wD2dMVrAAADwElEQVR42uzc509aURiAcRRnK0XwYkHbqmUIKu69R92jarV772kZ/39S7NVzm7RpYvSQvLzPc3MSvt5fONwTcvP6CrornuYrfdiaX2jW18L8loeQ3ExkZxR+B2ayic3kOcJen9q90Ld3hvA0EVeLEL//wkX4/kDxz+K9hIuwlFSMkFxyEZpVPyGbQQABBBBAAAEEEEAAAQQQQAABBBBAAAEEEEAAAQQQQAABBBBAAAEEEEAAAQQQQAABBBBAAAEEEEAAAQQQQAABBBBAAAEEEEAAAQQQQAABBBBAqBiED5rHiTx/5SJ8UT1Y5rGL8E71iKFnLsLsnOJhU3OzLsL4xEEiu6xQYDmbOPg87iLEpyYW948UDqA72l+ceB8/m702PXW8vbt6R1uru9vHU9Nns9eGg/Iavnv5Hn39Nh4/H0UYFLidg8WrDQQQQAABBBBAAAEEEEAAAQQQQAABBBBAAAEEEEAAAQQQQAABBBBAsIyQlxcIIIAAAggggAACCCCUGyEnLxBAAAEEEEAAAYTyIZzICwQQQAABBBBAKBNClbxAAAEEEEAAoRwIdfICAQQQQAABhHIgVMsLBBBAAAEEEMqB4JMXCCCAAAII1hEa5AUCCCCAAIJ1BL+8QAABBBBAsI5wTV4ggAACCCBYR6iRFwgggAACCNYRrssLBBBAAAEE6wj18gIBBBBAsIvQKC8QQAABBBCsI9TKCwQQQAABBOsIXfK6eoQWeYFgBaFNXiBYQQjLCwQrCDF5gWAFoUleIIBgCyEqLxCsIDjyAsEKQkReIFhBCMkLBCsIAXmBAIIthHZ5gWAFoVVeIIBgC+GGvEAAAQSLCDflBQIIthBuyQsEGwiZoLwyV41QJBBAAAEEEED4F0LBPxS8rayHpRUcaygYBH8q0xpQV3uoNZPyG4SxoZDSxoYMwkDACUXU5YScSGDAIKScSNRRVyQacaIpgzDZFGtSWDQW+xMhrLNYODxpELpb2lr09fueX3oIjbUa6yqtbg+hXmWNpeUhHNao7dD7j9GvtqB3WPKprKG0+g1Cf1211jyE3iq19XoIJ2rzENJ5taUNwg8Qir6Ngto2DEKnXoROg7CjF2HHIDzRi9BjEHp0AuRBcHtjEF7rRRg1CKMgFH3reg9L6wZhJacWYcUgfMwXNAKc3vQngzCodzuMGIS1nMrypWvNILzN5bQyDHvbwae2Qd5U4XUdEEAAAQQQ/o+Q7qzI0hdCGOmoyEYuhNDxsyLrAAEEEEAAAQQQLo/AoRkEEEAAAYS/+iXAAH7LJZyR+putAAAAAElFTkSuQmCC',
    bg: 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAABIAAAEECAMAAAAS6JRXAAAAGXRFWHRTb2Z0d2FyZQBBZG9iZSBJbWFnZVJlYWR5ccllPAAAARFQTFRF8/Pz9PT0+Pj49fX19/f3sLCwBZXtGMH1Tsb2CafwBpruE7z0DbPzELf0OLn0Pr/1RsP2B6DvCq7yFr/1Vcr3MrPyLa7xKanwX8/4W833FrXzJ6nwKbTyNrn0Or71Ssn2Rsb2Tcb2IKjwU8r3Wc33GK3xFbj0Ja3xV8z3Jq3xUMv3CJbtLsD1Dq/yPMf2EqHvG7TzH8L1MLv0N8X2L7LyGKfwK67xKbz1QsL2EJzuUcn3CZvuGrz0OMb2P8L1DaLvI8D1Jrn0CZftNMT2IqnwHqTvC5zuW874C6jwNr718fHx8vLy7+/v+fn59vb28PDw+vr6+/v76+vr/Pz87e3t7u7u/f397Ozs/v7+////AAAAWKKhHgAAAFt0Uk5T////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////AJz6uLwAAADhSURBVHja7MjpXgFxFIfxI2IiM4RSkSxF2QrtCyqkSJZs938hzf9zXv4uYA7m++55yFPqRJXLaw97offMoZJohFg1R+mwcvrsY4XHMGnK67mf3SU1jQKm7tEua96bRYZhVIp77OrELIN0Pfa5w87iukKRbD3IbmoR5YI+nrysfLuvpNqUd7OH4wOl9eamJbCXvewle20DGgGxawbWb02A2PUHVmn1gIw1ADLWF5CxvoGMJYIDWLCcwIL1A2QsF7BgbQELVh/IWL9AxhoCsWsMxK4pWKU1BxuxFsBem7T+BRgAMQcN8hsU57YAAAAASUVORK5CYII='
  };
  async function logoutTransition() {
    // Fail explicitly if the packaged official artwork cannot be decoded.
    await Promise.all(Object.values(LOGOUT_ART).map(src => new Promise((resolve, reject) => {
      const image = new Image();
      const timer = setTimeout(() => reject(failure('LOGOUT_ASSET_UNAVAILABLE', 'logout')), 2000);
      image.onload = () => { clearTimeout(timer); resolve(); };
      image.onerror = () => { clearTimeout(timer); reject(failure('LOGOUT_ASSET_UNAVAILABLE', 'logout')); };
      image.src = src;
    })));
    assert(!disposed, 'PAGE_CLOSED', 'logout');
    const host = document.createElement('div'); host.id = 'jnd-wegame-logout';
    const root = host.attachShadow({mode: 'closed'});
    const style = document.createElement('style');
    style.textContent = `:host{all:initial;display:block;position:fixed;inset:0;background:#fff;z-index:2147483647;font:12px/1.5 serif;color:#666}*{padding:0;margin:0;box-sizing:content-box}.topBox{width:215px;margin:100px auto;background:url("${LOGOUT_ART.loading}") no-repeat;height:40px;padding:20px;overflow:hidden}.message{text-align:center}.exitLoding{background:url("${LOGOUT_ART.loading}") left -300px no-repeat;height:10px;width:216px;margin:10px 0 0}.exitLoding span{display:block;background:url("${LOGOUT_ART.bg}") repeat-x;height:10px}`;
    const box = document.createElement('div'); box.className = 'topBox';
    const message = document.createElement('p'); message.className = 'message';
    const percent = document.createElement('span');
    message.append('系统正在为您退出，请稍候... ', percent, '%'); // Exact official copy approved by the user.
    const bar = document.createElement('p'); bar.className = 'exitLoding';
    bar.setAttribute('role', 'progressbar'); bar.setAttribute('aria-label', '退出登录');
    bar.setAttribute('aria-valuemin', '0'); bar.setAttribute('aria-valuemax', '100');
    const fill = document.createElement('span'); bar.append(fill);
    box.append(message, bar); root.append(style, box); document.body.append(host);
    try {
      // Official CheckTimeout: 0..30 in steps of 2, then 30..100 in steps
      // of 7, one step every 40ms. This is presentation, not server progress.
      for (let step = 0; step <= 25 && !disposed; step++) {
        const value = step <= 15 ? step * 2 : (step - 15) * 7 + 30;
        fill.style.width = value + '%'; percent.textContent = String(value);
        bar.setAttribute('aria-valuenow', String(value));
        await sleep(40);
      }
    } finally { host.remove(); }
  }
  async function logoutAccount(a) {
    if (busy || disposed || attempt !== a) return;
    busy = true; ui.qq.disabled = true;
    try {
      // Revoke local restoration before any animation; closing/reloading this
      // page during the transition must not restore the logged-out account.
      // Local only: no channel or SGS revocation endpoint is called.
      lifecycle('logout', {...sessionFacts(a), serverRevoked: false});
      forget(a, 'LOGOUT'); clearAttempt(); ui.output.textContent = ''; ui.menu.hidden = true;
      ui.handle.setAttribute('aria-expanded', 'false');
      await logoutTransition();
    } catch (error) {
      if (!disposed) errorUI(error);
    } finally {
      if (!disposed) { restoreMiddle(); busy = false; ui.qq.disabled = false; }
    }
  }

  async function enterGame(a) {
    if (busy) return;
    busy = true; middle.enter.disabled = true;
    let navigating = false;
    try {
      active(a); await acquireLock();
      const saved = remembered();
      assert(saved?.id === a.savedId, 'SAVED_SESSION_EXPIRED', 'handoff');
      // A selection page may remain open longer than its initial game grant.
      if (!a.grant || Date.now() >= a.grantExpires) {
        delete a.grant; delete a.session; await exchange(a);
      }
      openGame(a); navigating = true;
    } catch (error) {
      invalidateOnError(a, error);
      errorUI(error); unlock();
    } finally { if (!navigating) { busy = false; if (middle) middle.enter.disabled = false; } }
  }
  function openGame(a, restored = false) {
    active(a);
    assert(a.grant && Date.now() < a.grantExpires, 'GRANT_EXPIRED', 'handoff');
    const name = PREFIX + random();
    const isBili = a.provider === 'bilibili';
    const isSteam = a.provider === 'steam';
    const payload = isSteam ? {grant: validateSteamGrant(a.grant)} : isBili ?
      {bili: validateBiliAuth(a.bili), grant: validateBiliGrant(a.grant)} : {grant: validateGrant(a.grant)};
    GM_setValue(HANDOFF_KEY, {name, id: a.savedId, provider: a.provider || 'qq', expires: Date.now() + 30000, ...payload});
    lifecycle('game.enter', sessionFacts(a));
    // Only an opaque routing nonce crosses the navigation; credentials stay in
    // private extension storage and are consumed synchronously at document-start.
    try {
      sessionStorage.setItem(TAB_KEY, a.savedId);
      if (!restored) sessionStorage.removeItem(TAB_RESTORE_KEY);
      window.name = name;
      location.assign(ORIGIN + (isSteam ? '/10/pc/index.php?channel_id=' + payload.grant.channel_id :
        isBili ? '/10/pc/bilibiliWD_index.php?channel_id=120133' :
        a.provider === 'honor' ? '/10/pc/index.php?channel_id=' + HONOR_CHANNEL :
        a.provider === 'huawei' ? '/10/pc/index.php?channel_id=' + HUAWEI_CHANNEL :
        a.provider === 'vivo' ? '/10/pc/index.php?channel_id=' + VIVO_CHANNEL :
        a.provider === 'xiaomi' ? '/10/pc/index.php?channel_id=' + XIAOMI_CHANNEL :
        a.provider === 'oppo' ? '/10/pc/index.php?channel_id=320123' : '/10/pc/index.php?channel_id=320023'));
    }
    catch (_) { window.name = ''; GM_deleteValue(HANDOFF_KEY); throw failure('NAVIGATION_FAILED', 'handoff'); }
    delete a.grant; delete a.session;
  }
  // 网页登录（作者 10-21：OPPO／vivo／Steam 扫码卡上的「使用网页登录」）：官方登录页由壳在同一账号容器的浮层里打开，
  // 走完后壳把结果交回来（Steam 回调地址、OPPO 回调 code、vivo 选定子账号后写下的两个 Cookie），从这里接上扫码之后的同一条换取链。
  const HONOR_WEB_CALLBACK = 'hms://redirect_url';
  const WEB_PROVIDERS = new Set(WEB_CHANNEL_PROVIDER_IDS);
  const webStates = new Map();
  let webDeadline = 0;
  function notifyWebSession() {
    try { window.__JND_NOTIFY_LOGIN_SESSION?.(); } catch (_) {}
  }
  function retireWebAuthorization(keepState = false) {
    const authorization = webAuthorization;
    webAuthorization = null;
    if (authorization) {
      authorization.cancelled = true;
      clearTimeout(authorization.expiryTimer);
      for (const cancel of [...authorization.requests]) cancel();
    }
    if (!keepState) { webStates.clear(); webDeadline = 0; }
  }
  function activeWebAuthorization(authorization) {
    assert(authorization && webAuthorization === authorization && !authorization.cancelled,
      'REQUEST_CANCELLED', 'web_login');
  }
  function cancelWebAuthorization(requestId = 0) {
    if (requestId && webAuthorization?.requestId !== Number(requestId)) return false;
    retireWebAuthorization(false); microError = null; notifyWebSession(); return true;
  }
  function takeWebState(provider) {
    const state = webStates.get(provider); webStates.delete(provider);
    assert(state && Date.now() < webDeadline, 'WEB_RESULT_INVALID', provider + '_web');
    return state;
  }
  // 只为拿 QQ 电脑版登录页地址发一次请求：不挂在扫码尝试上（出错后尝试可能已清掉），只允许 QQ 域名
  function webFetchText(url, hosts, authorization) {
    parseURL(url, hosts, 'web_login');
    return new Promise((resolve, reject) => {
      let settled = false, handle = null;
      const finish = (error, value) => {
        if (settled) return;
        settled = true; clearTimeout(timer); authorization.requests.delete(cancel);
        error ? reject(error) : resolve(value);
      };
      const cancel = () => { try { handle?.abort?.(); } catch (_) {} finish(failure('REQUEST_CANCELLED', 'web_login')); };
      const timer = setTimeout(() => finish(failure('REQUEST_TIMEOUT', 'web_login')), 15000);
      authorization.requests.add(cancel);
      try {
        activeWebAuthorization(authorization);
        handle = GM_xmlhttpRequest({method: 'GET', url, timeout: 15000,
          onload: r => r.status >= 200 && r.status < 300 ? finish(null, r.responseText || '') : finish(failure('HTTP_' + r.status, 'web_login')),
          onerror: () => finish(failure('NETWORK_ERROR', 'web_login')),
          ontimeout: () => finish(failure('REQUEST_TIMEOUT', 'web_login')),
          onabort: () => finish(failure('REQUEST_CANCELLED', 'web_login'))});
        if (settled) { try { handle?.abort?.(); } catch (_) {} }
      } catch (_) { finish(failure('NETWORK_ERROR', 'web_login')); }
    });
  }
  async function webURL(provider, requestId = 0) {
    assert(WEB_PROVIDERS.has(provider), 'PROVIDER_UNAVAILABLE', 'web_login');
    retireWebAuthorization(false);
    microError = null;
    const authorization = {generation: ++attemptGeneration, provider, stage: 'web_login',
      requestId: Number.isSafeInteger(Number(requestId)) && Number(requestId) > 0 ? Number(requestId) : 0,
      requests: new Set(), cancelled: false, expiryTimer: null};
    webAuthorization = authorization;
    webDeadline = Date.now() + 10 * 60 * 1000;
    authorization.expiryTimer = setTimeout(() => {
      if (webAuthorization !== authorization) return;
      webAuthorization = null; authorization.cancelled = true;
      for (const cancel of [...authorization.requests]) cancel();
      webStates.clear(); webDeadline = 0;
      microError = {code: 'WEB_RESULT_INVALID', stage: 'web_login', provider}; notifyWebSession();
    }, 10 * 60 * 1000);
    authorization.expiryTimer?.unref?.();
    notifyWebSession();
    try {
      const result = await buildWebURL(provider, authorization);
      activeWebAuthorization(authorization);
      authorization.stage = 'web_authorized'; notifyWebSession();
      return result;
    } catch (error) {
      if (webAuthorization === authorization && !authorization.cancelled) {
        const code = /^[A-Z][A-Z_0-9-]{0,79}$/.test(error?.message || '') ? error.message : 'WEB_URL_FAILED';
        microError = {code, stage: error?.stage || 'web_login', provider};
        authorization.stage = microError.stage; notifyWebSession();
      }
      throw error;
    }
  }
  async function buildWebURL(provider, authorization) {
    activeWebAuthorization(authorization);
    // QQ：openmobile 授权页本身是手机页（会唤起手机 QQ）；取它内嵌的 ptlogin 登录页，关掉强制二维码＝账号密码登录。h5sig 不覆盖 force_qr（实测）
    if (provider === 'qq') {
      const state = random(); webStates.set('qq', state);
      const html = await webFetchText(queryURL('https://openmobile.qq.com/oauth2.0/m_authorize', {client_id: QQ_APP, scope: 'get_simple_userinfo',
        response_type: 'token', redirect_uri: 'auth://tauth.qq.com/', display: 'mobile', style: 'qr', pf: 'openmobile_android', isadd: '1',
        cancel_display: '1', switch: '1', compat_v: '1', state}), QQ_HOSTS, authorization);
      activeWebAuthorization(authorization);
      const match = /var\s+src\s*=\s*"([^"\n]+)"/.exec(html); assert(match, 'QQ_AUTH_PAGE_CHANGED', 'web_login');
      const u = parseURL(decodeJS(match[1]), QQ_HOSTS, 'web_login');
      assert(u.hostname === 'xui.ptlogin2.qq.com' && u.pathname === '/cgi-bin/xlogin' && u.searchParams.get('pt_3rd_aid') === QQ_APP &&
        u.searchParams.get('state') === state, 'QQ_APPLICATION_MISMATCH', 'web_login');
      u.searchParams.set('force_qr', '0');
      return u.href;
    }
    // 华为：扫码路径同一个 OAuth 授权页（PKCE＋nonce），网页上密码／短信／扫码都在；校验值留着换令牌用
    if (provider === 'huawei') {
      const state = random(), verifier = random() + random(), nonce = random();
      webStates.set('huawei', {state, verifier, nonce});
      const challenge = huaweiBase64URL(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier)));
      activeWebAuthorization(authorization);
      return queryURL(HUAWEI_AUTH + '/oauth2/v3/authorize', {access_type: 'offline', response_type: 'code', client_id: HUAWEI_APP,
        ui_locales: 'zh-CN', redirect_uri: HUAWEI_CALLBACK, state, scope: 'openid profile', nonce, include_granted_scopes: 'true',
        code_challenge_method: 'S256', code_challenge: challenge});
    }
    // 荣耀：网页 OAuth 授权页（扫码路径走 App 接口，不经此页）。回调 hms://redirect_url 实测被接受（zzz:// 被拒），code 能否直接用于游戏登录待真机
    if (provider === 'honor') {
      const state = random(); webStates.set('honor', state);
      return queryURL(HONOR_AUTH + '/oauth2/v3/authorize', {response_type: 'code', client_id: HONOR_APP, redirect_uri: HONOR_WEB_CALLBACK,
        state, scope: 'openid profile', access_type: 'offline', ui_locales: 'zh-CN'});
    }
    if (provider === 'steam') {
      const state = random(); webStates.set('steam', state);
      return queryURL('https://steamcommunity.com/oauth/login', {mobileminimal: '1', response_type: 'token', client_id: STEAM_APP, state, l: 'schinese'});
    }
    // 小米：扫码路径同一个 OAuth 授权页，_locale=zh_CN 即国内界面
    if (provider === 'xiaomi') {
      const state = random(); webStates.set('xiaomi', state);
      return queryURL('https://account.xiaomi.com/oauth2/authorize', {client_id: XIAOMI_OAUTH_APP, response_type: 'code', scope: '1 3',
        redirect_uri: XIAOMI_CALLBACK, state, _locale: 'zh_CN'});
    }
    // OPPO 账号页按访问者 IP 分国内版／国际版（globalConfig.js 的 globalIsExp），同一地址；id-cn 没有网页登录页
    if (provider === 'oppo') return queryURL('https://id.heytap.com/identity/web/v1/authn/auth-and-callback',
      {bizAppKey: OPPO_BIZ, callback: OPPO_CALLBACK, language: 'zh-CN', toRegisterPage: 'false'});
    // The official joint app reads gamePackage from vvc_pn or packageName.
    // A fresh InPrivate authorization has no SDK cookies, so pass the public
    // game package explicitly; otherwise its union request has no game binding.
    return queryURL('https://joint.vivo.com.cn/game-subaccount-login/', {from: 'login', packageName: VIVO_PACKAGE});
  }
  function applyWebResult(a, provider, web) {
    const stage = provider + '_web';
    assert(WEB_PROVIDERS.has(provider) && web && typeof web === 'object', 'WEB_RESULT_INVALID', stage);
    lifecycle('login.web', {provider});
    if (provider === 'steam') {
      const u = parseURL(String(web.href || ''), new Set(['10th-ly-login.sanguosha.com']), stage);
      assert(u.pathname === '/steam/oauth/callback.html', 'WEB_RESULT_INVALID', stage);
      const p = uniqueParams(u.hash.slice(1), stage);
      assert(p.state && p.state === takeWebState('steam'), 'STEAM_STATE_MISMATCH', stage);
      const {access_token} = fields(p, ['access_token'], stage);
      const seconds = Number(p.expires_in) || 0;
      assert(seconds >= 0 && seconds < 1e10, 'STEAM_TOKEN_SCHEMA_CHANGED', stage);
      a.steam = {access_token, steamID: /^\d{17}$/.test(p.steamid || '') ? p.steamid : '', expires: seconds ? Date.now() + seconds * 1000 : 0,
        retainedUntil: Date.now() + 86400000, web: true};
    } else if (provider === 'xiaomi' || provider === 'qq' || provider === 'honor') {
      const state = takeWebState(provider);
      a.state = state; const href = String(web.href || '');
      if (provider === 'xiaomi') a.xiaomiCode = xiaomiCallback(a, href);
      else if (provider === 'honor') {
        let u; try { u = new URL(href); } catch (_) { throw failure('WEB_RESULT_INVALID', stage); }
        assert(u.protocol === 'hms:' && u.host === 'redirect_url' && u.pathname === '' && !u.username && !u.password && !u.hash, 'WEB_RESULT_INVALID', stage);
        const p = uniqueParams(u.search.slice(1), stage); assert(p.state === state && !p.error, 'HONOR_STATE_MISMATCH', stage);
        a.honor = {webCode: fields(p, ['code'], stage).code};
      } else if (isProxy(href)) a.redirect = href; /* QQ 中转页：交给 redeem 取回调 */
      else a.qq = callback(a, href); /* QQ auth://tauth.qq.com/ 回调：带 openid、access_token，对 state */
    } else if (provider === 'huawei') {
      const w = takeWebState('huawei');
      a.state = w.state; a.huawei = {verifier: w.verifier, nonce: w.nonce, webCallback: String(web.href || '')};
    } else if (provider === 'oppo') {
      const code = String(web.code || '');
      assert(/^[A-Za-z0-9+/=_.~-]{8,4096}$/.test(code), 'WEB_RESULT_INVALID', stage);
      a.oppoCode = code;
    } else {
      const uid = String(web.subOpenId || ''), session = String(web.openToken || '');
      assert(/^[A-Za-z0-9+/=_.~-]{1,2048}$/.test(uid) && /^[A-Za-z0-9+/=_.~-]{8,4096}$/.test(session), 'WEB_RESULT_INVALID', stage);
      a.vivo = {uid, session, username: ''};
    }
  }
  async function start(provider = 'qq', web = null, fresh = false, webAuthorizationOwner = null) {
    assert(Object.hasOwn(CHANNEL_PROVIDERS, provider), 'PROVIDER_UNAVAILABLE', 'setup');
    if (busy) return;
    if (webAuthorizationOwner) {
      activeWebAuthorization(webAuthorizationOwner);
      assert(webAuthorizationOwner.provider === provider, 'WEB_RESULT_INVALID', provider + '_web');
      clearTimeout(webAuthorizationOwner.expiryTimer); webAuthorizationOwner.expiryTimer = null;
      webAuthorizationOwner.stage = 'web_callback';
    } else retireWebAuthorization(false);
    if (!fresh && !web && !attempt && remembered()?.provider === provider) { await resume(); return; }
    if (middle && (attempt?.provider || 'qq') === provider && attempt?.grant && Date.now() < attempt.grantExpires) {
      middle.node.scrollIntoView({block: 'center'}); return;
    }
    busy = true; setProvidersBusy(true); ui.output.textContent = '';
    lifecycle('login.start', {provider});
    let mine = null; // 这次 start 跑的尝试；被取消或被新尝试顶替后，它残留的异步链抛出的错不是当前的错
    try {
      if (web || !attempt || (attempt.provider || 'qq') !== provider || Date.now() >= attempt.expires || attempt.renewalFailed) {
        if (attempt?.renewalFailed && attempt.provider === provider) forget(attempt, 'RENEWAL_FAILED_RESCAN');
        restoreMiddle(); clearAttempt(); await acquireLock();
        assert(!disposed, 'PAGE_CLOSED', 'setup');
        attempt = {generation: ++attemptGeneration, state: random(), provider, device: random(), expires: Date.now() + (provider === 'xiaomi' ? 300000 : 180000),
          stage: 'setup', cookies: new Cookies(), requests: new Set()};
        // Once the callback starts a real channel attempt, its generation owns
        // the UI projection instead of the temporary web-sheet generation.
        if (webAuthorizationOwner) retireWebAuthorization(true);
        if (web) applyWebResult(attempt, provider, web);
        else if (provider === 'steam') restoreSteamCheckpoint(attempt);
      }
      if (!releaseLock) await acquireLock();
      const a = attempt; mine = a;
      active(a);
      // Preserve completed exchange stages on an interrupted run. A used game
      // grant is never replayed, nor is an expired grant relabelled as fresh.
      if (a.grant && Date.now() >= a.grantExpires) {
        restoreMiddle(); delete a.grant; delete a.session;
      }
      if (!a.grant) restoreMiddle();
      await exchange(a); await showMiddle(a);
    } catch (error) {
      // 取消、过期清理、换方式都会先 clearAttempt，旧链随后在 active() 里抛 ATTEMPT_EXPIRED；
      // 那不是当前尝试的失败，不能记成错误（原来取消扫码后约 1.7 秒会冒出一个「尝试过期」）。真过期由 expiryTimer 自己报。
      if (mine && attempt !== mine) return;
      invalidateOnError(attempt, error);
      hideQR(attempt); errorUI(error);
      if (webAuthorizationOwner && webAuthorization === webAuthorizationOwner && !webAuthorizationOwner.cancelled) {
        microError = {code: error?.message || 'LOGIN_FLOW_FAILED', stage: error?.stage || 'setup', provider};
      }
      if (!attempt?.redirect && !attempt?.qq && !attempt?.wxCode && !attempt?.wegame && !attempt?.bili && !attempt?.biliChallenge &&
        !attempt?.steamChallenge && !attempt?.steamWeb && !attempt?.steam && !attempt?.oppoQid && !attempt?.oppoConfirmed &&
        !attempt?.oppoCode && !attempt?.oppoAccount && !attempt?.oppo && !attempt?.xiaomiChallenge &&
        !attempt?.xiaomiLocation && !attempt?.xiaomiCode && !attempt?.xiaomiOAuth && !attempt?.xiaomi &&
        !attempt?.vivoQR && !attempt?.vivoConfirmed && !attempt?.vivo && !attempt?.huawei && !attempt?.honor) clearAttempt();
    } finally { unlock(); busy = false; setProvidersBusy(false); }
  }
  function webFinish(provider, result, requestId = 0) {
    const authorization = webAuthorization;
    activeWebAuthorization(authorization);
    assert(authorization.provider === provider &&
      (!requestId || !authorization.requestId || authorization.requestId === Number(requestId)),
      'WEB_RESULT_INVALID', provider + '_web');
    microError = null;
    return start(provider, result, false, authorization);
  }
  function loginStatusText(currentAttempt, currentError, qrVisible, humanError) {
    if (currentError) return humanError(currentError.code);
    if (!currentAttempt) return '';
    if (currentAttempt.stage === 'ready') return '扫码成功，正在进入游戏';
    if (currentAttempt.provider === 'steam' && currentAttempt.stage === 'steam_qr_retry')
      return `Steam 连接暂时不可用，正在重试（${Math.max(1, Math.min(3, Number(currentAttempt.qrRetryNumber) || 1))}/3）…`;
    if (qrVisible) return '请用手机扫码';
    return '正在获取二维码…';
  }
  function mount() {
    if (document.getElementById('jnd-wegame-login')) {
      console.error('[统一登录器]', {error: 'OLD_SCRIPT_ACTIVE', version: VERSION}); return;
    }
    const host = document.createElement('div'); host.id = 'jnd-wegame-login';
    host.style.cssText = 'position:fixed;right:24px;top:120px;z-index:2147483646';
    const root = host.attachShadow({mode: 'closed'});
    const style = document.createElement('style');
    style.textContent = ':host{font:14px system-ui;color:#202124}button{font:inherit;cursor:pointer;border:1px solid #bbb;border-radius:8px;background:#fff;color:#202124;padding:10px 16px}button:disabled{opacity:.45;cursor:default}#handle{background:#263445;color:white;border:0;touch-action:none;user-select:none}#menu{position:absolute;right:0;top:48px;width:280px;max-width:calc(100vw - 32px);background:white;padding:14px;border:1px solid #ddd;border-radius:12px;box-shadow:0 6px 24px #0003}#menu[hidden],img[hidden]{display:none}.option{display:block;width:100%;margin:6px 0}img{display:block;max-width:100%;margin:auto}output{display:block;white-space:pre-wrap;overflow-wrap:anywhere;margin-top:10px}';
    const handle = document.createElement('button'); handle.id = 'handle'; handle.textContent = '统一登录器'; handle.setAttribute('aria-expanded', 'false');
    const menu = document.createElement('div'); menu.id = 'menu'; menu.hidden = true;
    const qq = document.createElement('button'); qq.className = 'option'; qq.textContent = '以 QQ 登录 WeGame';
    const wx = document.createElement('button'); wx.className = 'option'; wx.textContent = '以微信登录 WeGame';
    const bilibili = document.createElement('button'); bilibili.className = 'option'; bilibili.textContent = 'bilibili 扫码登录';
    const steam = document.createElement('button'); steam.className = 'option'; steam.textContent = 'Steam 登录';
    const oppo = document.createElement('button'); oppo.className = 'option'; oppo.textContent = 'OPPO 扫码登录';
    const xiaomi = document.createElement('button'); xiaomi.className = 'option'; xiaomi.textContent = '小米扫码登录';
    const vivo = document.createElement('button'); vivo.className = 'option'; vivo.textContent = 'vivo 扫码登录';
    const huawei = document.createElement('button'); huawei.className = 'option'; huawei.textContent = '华为扫码登录';
    const honor = document.createElement('button'); honor.className = 'option'; honor.textContent = '荣耀扫码登录';
    const screen = document.createElement('img'); screen.hidden = true; screen.alt = 'QQ';
    const oppoLink = document.createElement('a'); oppoLink.hidden = true; oppoLink.target = '_blank'; oppoLink.rel = 'noreferrer';
    oppoLink.style.cssText = 'display:block;white-space:pre-wrap;overflow-wrap:anywhere;margin-top:8px;font-size:12px';
    const output = document.createElement('output'); output.setAttribute('aria-live', 'polite');
    menu.append(qq, wx, bilibili, steam, oppo, xiaomi, vivo, huawei, honor, screen, oppoLink, output); root.append(style, handle, menu); document.body.append(host);
    ui = {host, handle, menu, qq, wx, bilibili, steam, oppo, xiaomi, vivo, huawei, honor, screen, oppoLink, output};
    let down = null, moved = false;
    handle.addEventListener('pointerdown', e => {
      if (e.button !== 0) return;
      const r = host.getBoundingClientRect(); down = {x: e.clientX, y: e.clientY, left: r.left, top: r.top};
      moved = false; handle.setPointerCapture(e.pointerId);
    });
    handle.addEventListener('pointermove', e => {
      if (!down) return;
      const dx = e.clientX - down.x, dy = e.clientY - down.y;
      if (Math.hypot(dx, dy) > 5) moved = true;
      if (!moved) return;
      host.style.right = 'auto'; host.style.left = Math.max(0, Math.min(innerWidth - host.offsetWidth, down.left + dx)) + 'px';
      host.style.top = Math.max(0, Math.min(innerHeight - handle.offsetHeight, down.top + dy)) + 'px';
      menu.style.right = parseFloat(host.style.left) < 310 ? 'auto' : '0';
      menu.style.left = parseFloat(host.style.left) < 310 ? '0' : 'auto';
    });
    handle.addEventListener('pointerup', () => { down = null; });
    handle.addEventListener('pointercancel', () => { down = null; moved = true; });
    handle.addEventListener('click', () => {
      if (moved) { moved = false; return; }
      menu.hidden = !menu.hidden; handle.setAttribute('aria-expanded', String(!menu.hidden));
    });
    qq.addEventListener('click', () => start('qq'));
    wx.addEventListener('click', () => start('wx'));
    bilibili.addEventListener('click', () => start('bilibili'));
    steam.addEventListener('click', () => start('steam'));
    oppo.addEventListener('click', () => start('oppo'));
    xiaomi.addEventListener('click', () => start('xiaomi'));
    vivo.addEventListener('click', () => start('vivo'));
    huawei.addEventListener('click', () => start('huawei'));
    honor.addEventListener('click', () => start('honor'));
    const expiryTimer = setInterval(() => {
      if (attempt && Date.now() >= attempt.expires) { errorUI(failure('ATTEMPT_EXPIRED', attempt.stage)); forget(attempt, 'ATTEMPT_EXPIRED'); restoreMiddle(); clearAttempt(); }
    }, 1000);
    window.addEventListener('pagehide', () => {
      disposed = true; clearInterval(expiryTimer); retireWebAuthorization(false); clearAttempt();
    }, {once: true});
    const oldHandoff = GM_getValue(HANDOFF_KEY, null);
    if (oldHandoff && oldHandoff.expires <= Date.now()) GM_deleteValue(HANDOFF_KEY);
    // 微端桥（仅壳内）：隐藏浮动按钮，把二维码与状态投影给壳，由壳的原生弹窗呈现；
    // 流程本身不变，壳只调用 start／cancel。blob 二维码转成 data URL 才能跨窗口显示。
    // 投影是归一化的：所有渠道都是同一形状 {qr: data URL 或空, text: 玩家可读的一句话, error: {code, stage} 或 null}；
    // 浮动面板里的 JSON 诊断只留在面板和 console，不进壳。
    if (page.__JND_HOST?.kind === 'micro') {
      host.style.display = 'none';
      const listeners = new Set(), sessionListeners = new Set();
      let qrData = '', qrSource = '', qrOwner = null;
      const ERROR_TEXT = {
        LOGIN_CANCELLED: '已取消', OTHER_TAB_ACTIVE: '另一个窗口正在登录，请先完成或关闭它',
        QR_EXPIRED: '二维码已过期，请重新发起', REQUEST_TIMEOUT: '连接超时，请重试', NETWORK_ERROR: '网络连接失败，请重试',
        OPPO_TE_UNAVAILABLE: '登录环境校验失败，请重试',
        OPPO_IDENTIFY_TIMEOUT: '安全验证超时，请重试', OPPO_IDENTIFY_CLOSED: '已取消安全验证',
        ACCOUNT_MISMATCH: '扫码账号与当前账号不一致', WEB_LOCKS_UNAVAILABLE: '当前环境不支持扫码登录',
      };
      const humanError = code => {
        if (ERROR_TEXT[code]) return ERROR_TEXT[code];
        if (/_QR_EXPIRED$/.test(code)) return ERROR_TEXT.QR_EXPIRED;
        if (/_REJECTED/.test(code)) return '对方拒绝了本次登录，请重试';
        if (/_TIMEOUT$/.test(code)) return ERROR_TEXT.REQUEST_TIMEOUT;
        if (/^ERR_|NETWORK/.test(code)) return ERROR_TEXT.NETWORK_ERROR;
        return '登录未完成，请重试';
      };
      const humanText = () => loginStatusText(attempt, microError, !ui.screen.hidden && !!qrData, humanError);
      const snapshot = () => ({schemaVersion: 1, generation: attempt?.generation || attemptGeneration,
        canCancel: !!attempt, canRetry: !busy && !!microError,
        busy, provider: attempt?.provider || null, stage: attempt?.stage || '',
        qr: ui.screen.hidden || qrOwner !== attempt ? '' : qrData, text: humanText(), error: microError ? {...microError} : null});
      const notify = () => {
        const s = snapshot(); for (const l of [...listeners]) { try { l(s); } catch (_) {} }
        const safe = sessionSnapshot(humanText()); for (const l of [...sessionListeners]) { try { l(safe); } catch (_) {} }
      };
      const refreshQr = async () => {
        const src = ui.screen.hidden ? '' : ui.screen.getAttribute('src') || '';
        const owner = attempt;
        if (src === qrSource && qrOwner === owner) { notify(); return; }
        qrSource = src; qrOwner = owner; qrData = '';
        let data = '';
        if (src) {
          try {
            // QR images are local blob:/data: URLs; a canvas copy avoids fetch, which the release gate forbids.
            data = await new Promise(resolve => {
              const img = new Image();
              img.onload = () => {
                try {
                  const c = document.createElement('canvas'); c.width = img.naturalWidth; c.height = img.naturalHeight;
                  c.getContext('2d').drawImage(img, 0, 0); resolve(c.toDataURL('image/png'));
                } catch (_) { resolve(''); }
              };
              img.onerror = () => resolve('');
              img.src = src;
            });
          } catch (_) { data = ''; }
        }
        // 异步图片只允许提交给原任务，旧转换不能覆盖新二维码。
        if (qrSource !== src || qrOwner !== owner || attempt !== owner
          || (ui.screen.hidden ? '' : ui.screen.getAttribute('src') || '') !== src) return;
        qrData = data;
        notify();
      };
      const observer = new MutationObserver(records => {
        if (records.some(r => r.target === screen)) void refreshQr(); else notify();
      });
      observer.observe(screen, {attributes: true, attributeFilter: ['src', 'hidden']});
      observer.observe(output, {childList: true, characterData: true, subtree: true});
      page.__JND_UNIFIED_LOGIN = Object.freeze({
        version: VERSION,
        // In-page widgets (OPPO captcha / identify) live under the shell's QR card
        // and must be able to force a projection update on their own.
        notify,
        providers: CHANNEL_PROVIDER_IDS,
        providerDescriptors: CHANNEL_PROVIDERS,
        start(provider) {
          // A user QR request always starts a fresh authorization transaction.
          // Automatic restoration stays in resume(), separate from QR retries.
          retireWebAuthorization(false); microError = null; restoreMiddle(); clearAttempt();
          const p = start(provider, null, true); notify(); return Promise.resolve(p).finally(notify);
        },
        async resume(provider) {
          microError = null;
          assert(remembered()?.provider === provider, 'SAVED_SESSION_EXPIRED', 'restore');
          await resume(true); notify();
        },
        webProviders: Object.freeze([...WEB_PROVIDERS]),
        webURL,
        webFinish(provider, result, requestId) {
          const p = webFinish(provider, result, requestId); notify();
          return Promise.resolve(p).finally(notify);
        },
        cancelWeb: cancelWebAuthorization,
        cancel() { retireWebAuthorization(false); microError = null; restoreMiddle(); clearAttempt(); ui.output.textContent = ''; notify(); },
        get: snapshot,
        getSession: () => sessionSnapshot(humanText()),
        subscribeSession(listener) {
          sessionListeners.add(listener); try { listener(sessionSnapshot(humanText())); } catch (_) {}
          return () => sessionListeners.delete(listener);
        },
        subscribe(listener) { listeners.add(listener); try { listener(snapshot()); } catch (_) {} return () => listeners.delete(listener); },
      });
    }
    let reenter = false;
    try {
      reenter = isWeGameTab() && sessionStorage.getItem(TAB_RESTORE_KEY) === 'pending';
      if (reenter) sessionStorage.setItem(TAB_RESTORE_KEY, 'used');
    } catch (_) {}
    void resume(reenter);
    window.addEventListener('pageshow', event => {
      // A bfcache restore has no live closure or credential handoff remaining.
      if (event.persisted && disposed) location.reload();
    });
  }
  if (document.body) mount(); else document.addEventListener('DOMContentLoaded', mount, {once: true});
})();
