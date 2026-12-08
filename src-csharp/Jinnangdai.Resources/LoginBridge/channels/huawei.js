  function huaweiURL(raw, stage = 'huawei_auth') {
    const u = parseURL(raw, HUAWEI_HOSTS, stage);
    const paths = u.hostname === 'id1.cloud.huawei.com' ? ['/DimensionalCode/getqrInfo', '/DimensionalCode/async',
      '/qrcode/login.jsp', '/CAS/remoteLogin', '/CAS/portal/loginAuth.html',
      '/CAS/IDM_W/ajaxHandler/jsRemoteLogin', '/CAS/IDM_W/ajaxHandler/codeRemoteLogin'] :
      ['/oauth2/v3/authorize', '/oauth2/v3/loginCallback', '/oauth2/ajax/getLoginWay', '/oauth2/ajax/login',
        '/oauth2/ajax/authorizeConfirm', '/oauth2/v3/token', '/oauth2/v3/certs'];
    assert(paths.includes(u.pathname) && !u.hash, 'ENDPOINT_DENIED', stage); return u;
  }
  function huaweiText(value) {
    // Decode the official config's HTML entities without creating DOM content.
    assert(typeof value === 'string' && value.length <= 131072, 'HUAWEI_CONFIG_INVALID', 'huawei_auth');
    return value.replace(/&(?:#(x[\da-f]+|\d+)|amp|quot|apos|lt|gt);/gi, (whole, n) => {
      if (n) { const cp = /^x/i.test(n) ? parseInt(n.slice(1), 16) : Number(n);
        return cp > 0 && cp <= 0x10ffff ? String.fromCodePoint(cp) : whole; }
      return {'&amp;': '&', '&quot;': '"', '&apos;': "'", '&lt;': '<', '&gt;': '>'}[whole.toLowerCase()];
    });
  }
  async function huaweiRequest(a, stage, url, body, fromLoginAuth = false) {
    const u = huaweiURL(url, stage);
    const r = await isolatedRequest(a, u.href, false, {stage, body, timeout: 35000,
      headers: {Origin: HUAWEI_AUTH, Referer: HUAWEI_AUTH + '/oauth2/v3/authorize',
        interfaceVersion: 'v3', fromLoginAuth: String(fromLoginAuth)}});
    assert(r.status === 200, 'OFFICIAL_REDIRECT_REQUIRED', stage);
    let v; try { v = JSON.parse(r.responseText); } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(v && typeof v === 'object' && !Array.isArray(v), 'RESPONSE_SCHEMA_CHANGED', stage);
    active(a); return v;
  }
  function huaweiCallbackParams(a, raw) {
    const u = huaweiURL(raw), p = uniqueParams(u.search.slice(1), 'huawei_auth');
    assert(u.hostname !== 'id1.cloud.huawei.com' && u.pathname === '/oauth2/v3/loginCallback' &&
      p.client_id === HUAWEI_APP && p.redirect_uri === HUAWEI_CALLBACK && p.state === a.state &&
      p.nonce === a.huawei.nonce && p.response_type === 'code' && p.code_challenge_method === 'S256' &&
      p.code_challenge === a.huawei.params.code_challenge && p.scope === 'openid profile',
    'HUAWEI_CALLBACK_BINDING_MISMATCH', 'huawei_auth');
    return p;
  }
  function huaweiCASBody(h, codeLogin = false) {
    const b = {pageToken: h.si.pageToken, pageTokenKey: h.si.pageTokenKey};
    const keys = ['loginUrl', 'clientID', 'reqClientType', 'loginChannel', 'lang', 'service', 'localStorageID', 'state', 'terminalType'];
    if (!codeLogin) keys.push('themeName', 'countryCode', 'scope', 'quickAuth');
    for (const k of keys) if (h.cfg[k] !== undefined) b[k] = h.cfg[k];
    if (!codeLogin) Object.assign(b, {jsSiteID: h.cfg.currentSiteID, notAuthTypeRemoteLogin: 'true'});
    return {...b, languageCode: h.cfg.lang};
  }
  async function huaweiCAS(a, name, body) {
    const h = a.huawei;
    assert(['jsRemoteLogin', 'codeRemoteLogin'].includes(name), 'ENDPOINT_DENIED', 'huawei_cas');
    const r = await huaweiRequest(a, 'huawei_cas', queryURL(h.cfg.localHttpsAjaxPath + '/ajaxHandler/' + name,
      {cVersion: h.cfg.cookieVersion, reflushCode: String(Math.random())}), body);
    if (r.localStorageID) h.cfg.localStorageID = huaweiText(r.localStorageID);
    return r;
  }
  const huaweiBase64URL = bytes => b64encode(new Uint8Array(bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  async function prepareHuawei(a) {
    const h = a.huawei ||= {verifier: random() + random(), nonce: random()};
    if (!h.qr) {
      h.params = {access_type: 'offline', response_type: 'code', client_id: HUAWEI_APP, ui_locales: 'zh-CN',
        redirect_uri: HUAWEI_CALLBACK, state: a.state, scope: 'openid profile', nonce: h.nonce,
        include_granted_scopes: 'true', code_challenge_method: 'S256',
        code_challenge: huaweiBase64URL(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(h.verifier)))};
      const r = await huaweiRequest(a, 'huawei_setup', HUAWEI_AUTH + '/oauth2/ajax/getLoginWay', h.params);
      assert(r.isSuccess === 'true' && r.loginInteractInfo?.loginType === 'CAS_JS_SDK', 'HUAWEI_AUTH_UNAVAILABLE', 'huawei_setup');
      h.si = r.loginInteractInfo.cas?.casJsSdkInfo;
      h.cVersion = r.loginInteractInfo.cas?.casJsSdkAdditionInfo?.cVersion;
      fields(h.si, ['pageToken', 'pageTokenKey', 'hwidConfig'], 'huawei_setup');
      let cfg; try { cfg = JSON.parse(decodeURIComponent(h.si.hwidConfig)); }
      catch (_) { throw failure('HUAWEI_CONFIG_INVALID', 'huawei_setup'); }
      h.cfg = Object.fromEntries(Object.entries(cfg).map(([k, v]) => [k, typeof v === 'string' ? huaweiText(v) : v]));
      fields(h.cfg, ['localStorageID', 'cookieVersion', 'service', 'getqrContent', 'asyncURL'], 'huawei_setup');
      assert(h.cfg.clientID === HUAWEI_APP && h.cfg.localHttpsAjaxPath === 'https://id1.cloud.huawei.com/CAS/IDM_W',
        'HUAWEI_APP_MISMATCH', 'huawei_setup');
      huaweiCallbackParams(a, h.cfg.service);
      const init = await huaweiCAS(a, 'jsRemoteLogin', huaweiCASBody(h));
      assert(String(init.errorCode) === '10006003', 'HUAWEI_FRESH_SESSION_REQUIRED', 'huawei_setup');
      const q = huaweiURL(h.cfg.getqrContent), poll = huaweiURL(h.cfg.asyncURL);
      assert(q.hostname === 'id1.cloud.huawei.com' && q.pathname === '/DimensionalCode/getqrInfo' &&
        poll.hostname === q.hostname && poll.pathname === '/DimensionalCode/async', 'ENDPOINT_DENIED', 'huawei_qr');
      const qr = await huaweiRequest(a, 'huawei_qr', q.origin + q.pathname, uniqueParams(q.search.slice(1), 'huawei_qr'));
      fields(qr, ['content', 'qrToken'], 'huawei_qr');
      const link = huaweiURL(qr.content, 'huawei_qr'), qp = uniqueParams(link.search.slice(1), 'huawei_qr');
      assert(link.hostname === 'id1.cloud.huawei.com' && link.pathname === '/qrcode/login.jsp' &&
        typeof qp.qRCode === 'string' && qp.qRCode.length > 0 && qp.qRCode.length <= 2048,
      'HUAWEI_QR_INVALID', 'huawei_qr');
      h.qr = {...qr, code: /[?&]qRCode=([^&]*)/.exec(qr.content)?.[1]};
    }
    const matrix = encodeBiliQR(h.qr.content, {ecc: 'M'});
    assert(matrix, 'HUAWEI_QR_ENCODING_FAILED', 'huawei_qr');
    const size = matrix.size + 8, rects = [];
    for (let y = 0; y < matrix.size; y++) for (let x = 0; x < matrix.size; x++) {
      if (matrix.modules[y][x]) rects.push(`<rect x="${x + 4}" y="${y + 4}" width="1" height="1"/>`);
    }
    hideQR(a);
    a.image = URL.createObjectURL(new Blob([
      `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size} ${size}" width="280" height="280" shape-rendering="crispEdges"><rect width="100%" height="100%" fill="white"/><g fill="black">${rects.join('')}</g></svg>`
    ], {type: 'image/svg+xml'}));
    ui.screen.alt = '华为扫码登录'; ui.screen.src = a.image; ui.screen.hidden = false;
    ui.oppoLink.href = h.qr.content; ui.oppoLink.textContent = h.qr.content; ui.oppoLink.hidden = false;
  }
  function huaweiCode(a, raw) {
    let u; try { u = new URL(raw); } catch (_) { throw failure('HUAWEI_CALLBACK_INVALID', 'huawei_auth'); }
    assert(u.protocol === 'com.huawei.apps.' + HUAWEI_APP + ':' && !u.host && u.pathname === '/oauth2redirect' &&
      !u.hash && !u.username && !u.password, 'HUAWEI_CALLBACK_INVALID', 'huawei_auth');
    const p = uniqueParams(u.search.slice(1), 'huawei_auth');
    assert(p.state === a.state && !p.error, 'HUAWEI_STATE_MISMATCH', 'huawei_auth');
    return fields(p, ['code'], 'huawei_auth').code;
  }
  async function huaweiIdentity(a, tokens, jwks) {
    const stage = 'huawei_token', h = a.huawei;
    fields(tokens, ['access_token', 'id_token'], stage);
    const parts = tokens.id_token.split('.');
    assert(parts.length === 3 && tokens.id_token.length <= 16384 && parts.every(p => /^[A-Za-z\d_-]+$/.test(p)), 'HUAWEI_JWT_INVALID', stage);
    const bytes = p => b64decode(p.replace(/-/g, '+').replace(/_/g, '/') + '='.repeat((4 - p.length % 4) % 4));
    let header, claims;
    try { header = JSON.parse(new TextDecoder().decode(bytes(parts[0]))); claims = JSON.parse(new TextDecoder().decode(bytes(parts[1]))); }
    catch (_) { throw failure('HUAWEI_JWT_INVALID', stage); }
    assert(header.alg === 'RS256' && typeof header.kid === 'string' && Array.isArray(jwks?.keys), 'HUAWEI_JWT_INVALID', stage);
    const keys = jwks.keys.filter(k => k.kid === header.kid && k.kty === 'RSA' && (!k.alg || k.alg === 'RS256') && (!k.use || k.use === 'sig'));
    assert(keys.length === 1, 'HUAWEI_SIGNING_KEY_UNAVAILABLE', stage);
    let verified = false;
    try {
      const key = await crypto.subtle.importKey('jwk', keys[0], {name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256'}, false, ['verify']);
      verified = await crypto.subtle.verify('RSASSA-PKCS1-v1_5', key, bytes(parts[2]), new TextEncoder().encode(parts[0] + '.' + parts[1]));
    } catch (_) {}
    active(a); assert(verified, 'HUAWEI_SIGNATURE_INVALID', stage);
    const aud = Array.isArray(claims.aud) ? claims.aud : [claims.aud], now = Date.now() / 1000;
    assert(claims.iss === 'https://accounts.huawei.com' && aud.length === 1 && aud[0] === HUAWEI_APP &&
      (!claims.azp || claims.azp === HUAWEI_APP) && claims.nonce === h.nonce &&
      Number.isFinite(claims.exp) && claims.exp > now && Number.isFinite(claims.iat) && claims.iat <= now + 60,
    'HUAWEI_TOKEN_BINDING_MISMATCH', stage);
    const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(tokens.access_token)));
    active(a); assert(claims.at_hash === huaweiBase64URL(digest.slice(0, 16)), 'HUAWEI_ACCESS_TOKEN_MISMATCH', stage);
    assert(typeof claims.openid === 'string' && claims.openid.length > 0 && claims.openid.length <= 768 &&
      Number.isFinite(Number(tokens.expires_in)) && Number(tokens.expires_in) > 0 && Number(tokens.expires_in) <= 86400,
    'HUAWEI_TOKEN_INVALID', stage);
    return {uid: claims.openid, session: tokens.access_token, username: String(claims.nickname || claims.display_name || '').slice(0, 128),
      expires: Math.min(claims.exp * 1000, Date.now() + tokens.expires_in * 1000)};
  }
  async function authorizeHuawei(a) {
    if (a.huawei?.webCallback) { await huaweiTokens(a, huaweiCode(a, a.huawei.webCallback)); return; } /* 网页登录：回调里的 code 直接换令牌 */
    if (!a.huawei?.qr) await prepareHuawei(a);
    const h = a.huawei;
    assert(!h.confirmationUsed, 'HUAWEI_CONFIRMATION_CONSUMED', 'huawei_auth');
    let result;
    for (;;) {
      try {
        result = await huaweiRequest(a, 'huawei_poll', h.cfg.asyncURL, {qrToken: h.qr.qrToken});
      } catch (error) {
        // A long-poll that times out before the user scans is expected, not a
        // failure; re-issue it until the attempt itself expires (active()).
        if (error.message !== 'REQUEST_TIMEOUT') throw error;
        active(a); continue;
      }
      const code = String(result.resultCode);
      if (code === '0') break;
      assert(['103000200', '103000202'].includes(code), code === '103000201' ? 'QR_EXPIRED' : 'HUAWEI_QR_REJECTED', 'huawei_poll');
      await sleep(2000); active(a);
    }
    h.confirmationUsed = true; hideQR(a); a.expires = Date.now() + 180000;
    fields(result, ['userID', 'code', 'userAccount'], 'huawei_poll');
    const body = {...huaweiCASBody(h, true), appID: 'com.huawei.hwidweb', qrCode: h.qr.code};
    for (const key of ['userID', 'siteID', 'accountType', 'code', 'userAccount', 'opType']) if (result[key] !== undefined) body[key] = result[key];
    let r = await huaweiCAS(a, 'codeRemoteLogin', body);
    assert(String(r.isSuccess) === '1', 'HUAWEI_CAS_REJECTED', 'huawei_cas');
    let cb = huaweiText(fields(r, ['callbackURL'], 'huawei_cas').callbackURL), u = huaweiURL(cb);
    if (u.hostname === 'id1.cloud.huawei.com' && u.pathname === '/CAS/remoteLogin') {
      r = await huaweiCAS(a, 'jsRemoteLogin', huaweiCASBody(h));
      assert(String(r.isSuccess) === '1', 'HUAWEI_CAS_REJECTED', 'huawei_cas');
      cb = huaweiText(fields(r, ['callbackURL'], 'huawei_cas').callbackURL);
    }
    const params = huaweiCallbackParams(a, cb);
    r = await huaweiRequest(a, 'huawei_authorize', HUAWEI_AUTH + '/oauth2/ajax/login', params, true);
    assert(r.isSuccess === 'true', 'HUAWEI_AUTHORIZATION_REQUIRED', 'huawei_authorize');
    if (!r.code) {
      const sig = r.signatureInfo, scopes = r.scopeInfo;
      assert(sig && scopes && sig.client_id === HUAWEI_APP && sig.redirect_uri === HUAWEI_CALLBACK && sig.state === a.state &&
        Object.keys(scopes).length > 0 && Object.keys(scopes).every(k => ['openid', 'profile'].includes(k)),
      'HUAWEI_SCOPE_CONFIRMATION_REQUIRED', 'huawei_authorize');
      r = await huaweiRequest(a, 'huawei_authorize', HUAWEI_AUTH + '/oauth2/ajax/authorizeConfirm',
        {...sig, ...(h.cVersion ? {cVersion: h.cVersion} : {}), authorize_scope: Object.keys(scopes).join(' '), pageToken: h.si.pageToken});
    }
    await huaweiTokens(a, huaweiCode(a, r.code));
  }
  async function huaweiTokens(a, code) {
    const tokens = await huaweiRequest(a, 'huawei_token', HUAWEI_AUTH + '/oauth2/v3/token',
      {grant_type: 'authorization_code', client_id: HUAWEI_APP, code, redirect_uri: HUAWEI_CALLBACK, code_verifier: a.huawei.verifier});
    const keys = await huaweiRequest(a, 'huawei_keys', 'https://oauth-login.cloud.huawei.com/oauth2/v3/certs');
    const auth = await huaweiIdentity(a, tokens, keys);
    a.cookies.clear(); a.huawei = {auth};
  }
  async function exchangeHuawei(a) {
    try {
      if (!a.huawei?.auth) await authorizeHuawei(a);
      const h = a.huawei;
      assert(h.auth.expires > Date.now(), 'SAVED_SESSION_EXPIRED', 'huawei_token');
      if (!a.session) {
        // APK 1.0.347 SHA-256 5fee34555cdd23e19bf70d713a69a22db195e533cca03475996d1d4f771f79b5.
        // PlatformExecutor=newhuawei/332; TD_CONFIG_ID=376; TD_GROUP_ID absent.
        const r = success(await json(a, 'sgs_session', 'https://anysdk.dobest.cn/v1/login', {
          appid: '485', channel: '', package_id: '376', platform_id: '332', platform_name: 'newhuawei',
          base: {group_id: '0', device_id: a.device, version_code: '347', version_name: '1.0.347', device_mobile: '',
            device_network: '', device_os: 'android', device_os_version: '', device_pixel: '', device_type: '1', device_version_code: ''},
          ext: JSON.stringify({session_type: 'st_dummy'}), data: {thirdparty: 'newhuawei', pid: '332', gid: '485',
            uid: h.auth.uid, username: h.auth.username, session: h.auth.session, thirdAdult: '0', thirdRealNameStatus: '0', thirdAge: '0'}
        }), 'sgs_session');
        assert(r.data?.thirdparty === 'newhuawei' && String(r.data.cId) === '332', 'HUAWEI_CHANNEL_MISMATCH', 'sgs_session');
        const uid = fields(r.ext, ['uid'], 'sgs_session').uid;
        assert(!h.gameUID || h.gameUID === uid, 'ACCOUNT_MISMATCH', 'sgs_session');
        h.gameUID = uid; a.session = fields(r.data, ['session'], 'sgs_session').session;
      }
      if (!a.grant) {
        // Current hall.AppPlatform + UserSdkManager supply status=1 for Huawei.
        const r = success(await json(a, 'sgs_grant', queryURL('https://10th-sdk-login.sanguosha.com/huawei/app/login',
          {ticket: a.session, is_adult: '1'})), 'sgs_grant');
        assert(String(r.data?.third_account_id) === h.gameUID, 'ACCOUNT_MISMATCH', 'sgs_grant');
        const grant = validateGrant(r.data);
        assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'sgs_grant');
        a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000; remember(a);
      }
      return a.grant;
    } catch (error) { a.renewalFailed = true; throw error; }
  }

  // Honor APK 1.0.347 SHA-256 9e8fce16352fffea4eba8ecff9bcc1400030c66431e489dfb8d5b8b8adcabe2a.
  // Account APK ef1/ze1/nk2, UPHttpRequest and st4 define this HTTPS flow:
  // QR client 701 -> loginByQrCode -> package-scoped service_token -> gamecenter.
  // 验收通过（2026-10-03，作者确认）。Chrome 154 / Tampermonkey 5.5.0: every exchange ran in GM requests;
  // channel 320463 entered the Web game tutorial. The emulator only confirmed QR.
