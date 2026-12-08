  function xiaomiChallenge(value) {
    const stage = 'xiaomi_qr';
    success(value, stage);
    const qr = parseURL(value.qr, new Set(['account.xiaomi.com']), stage);
    const link = xiaomiURL(value.loginUrl, stage);
    const poll = xiaomiURL(value.lp, stage);
    assert(qr.pathname === '/pass/qr/login' && link.pathname === '/longPolling/login' &&
      /^(?:[a-z0-9-]+\.)?account\.xiaomi\.com$/.test(link.hostname) &&
      /^(?:[a-z0-9-]+\.)?lp\.account\.xiaomi\.com$/.test(poll.hostname) &&
      poll.pathname === '/lp/s' && !qr.hash && !link.hash && !poll.hash, 'QR_TARGET_MISMATCH', stage);
    const q = uniqueParams(qr.search.slice(1), stage), l = uniqueParams(link.search.slice(1), stage);
    for (const key of ['ticket', 'dc', 'sid', 'ts']) {
      assert(typeof q[key] === 'string' && q[key].length > 0 && q[key].length <= 4096 &&
        q[key] === l[key], 'QR_TICKET_MISMATCH', stage);
    }
    assert(l.sid === 'oauth2.0', 'APPLICATION_MISMATCH', stage);
    const timeout = Number(value.timeout);
    assert(Number.isFinite(timeout) && timeout > 0 && timeout <= 300, 'QR_EXPIRY_INVALID', stage);
    const p = uniqueParams(poll.search.slice(1), stage);
    assert(p.k && p.k.length <= 4096, 'QR_TICKET_MISMATCH', stage);
    return {qr: qr.href, link: link.href, poll: poll.href, expires: Date.now() + timeout * 1000};
  }
  async function prepareXiaomi(a) {
    let url = queryURL('https://account.xiaomi.com/oauth2/authorize', {
      client_id: XIAOMI_OAUTH_APP, response_type: 'code', scope: '1 3',
      redirect_uri: XIAOMI_CALLBACK, state: a.state, _locale: 'zh_CN'
    });
    let login;
    for (let i = 0; i < 10; i++) {
      const r = await xiaomiRequest(a, url);
      if (r.status < 300) { login = new URL(url); break; }
      const next = responseHeader(r.responseHeaders, 'location');
      assert(next, 'REDIRECT_LOCATION_MISSING', 'xiaomi_qr');
      url = xiaomiURL(new URL(next, url).href).href;
    }
    assert(login && login.hostname === 'account.xiaomi.com' &&
      ['/fe/service/login', '/pass/serviceLogin'].includes(login.pathname), 'LOGIN_TARGET_MISMATCH', 'xiaomi_qr');
    const params = uniqueParams(login.search.slice(1), 'xiaomi_qr');
    assert(params.client_id === XIAOMI_OAUTH_APP && params.sid === 'oauth2.0', 'APPLICATION_MISMATCH', 'xiaomi_qr');
    // loginUrl already returns JSON. Passing _json=true is retained in the
    // ticket's confirmation flow and makes a normal browser display raw JSON.
    delete params._; delete params._json; params._dc = String(Date.now());
    const r = await xiaomiRequest(a, queryURL('https://account.xiaomi.com/longPolling/loginUrl', params));
    let value;
    try { value = JSON.parse(r.responseText.replace(/^(?:&&&START&&&|@json:)/, '')); }
    catch (_) { throw failure('INVALID_JSON', 'xiaomi_qr'); }
    const challenge = xiaomiChallenge(value);
    const image = await xiaomiRequest(a, challenge.qr, true);
    active(a); hideQR(a);
    a.expires = Math.min(a.expires, challenge.expires);
    a.xiaomiChallenge = challenge;
    a.image = URL.createObjectURL(new Blob([image.response], {type: 'image/png'}));
    ui.screen.alt = '小米扫码登录'; ui.screen.src = a.image; ui.screen.hidden = false;
    ui.oppoLink.href = challenge.link; ui.oppoLink.textContent = challenge.link; ui.oppoLink.hidden = false;
    // Keep the initiating cookie jar and poll ticket together in memory until
    // confirmation. A second tab authorizes this ticket, not its own game tab.
  }
  function xiaomiJSON(text, stage) {
    let value;
    try {
      // Preserve native Java long IDs before JSON.parse can round them.
      const raw = text.replace(/^(?:&&&START&&&|@json:)/, '')
        .replace(/(?<!\\)("(?:uuid|appAccountId)"\s*:\s*)(\d+)(?=\s*[,}])/g, '$1"$2"');
      value = JSON.parse(raw);
    } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(value && typeof value === 'object' && !Array.isArray(value), 'RESPONSE_SCHEMA_CHANGED', stage);
    return value;
  }
  function xiaomiCallback(a, raw) {
    let u;
    try { u = new URL(raw); } catch (_) { throw failure('XIAOMI_CALLBACK_INVALID', 'xiaomi_oauth'); }
    assert(u.origin + u.pathname === XIAOMI_CALLBACK && !u.username && !u.password && !u.hash,
      'XIAOMI_CALLBACK_TARGET_MISMATCH', 'xiaomi_oauth');
    const v = uniqueParams(u.search.slice(1), 'xiaomi_oauth');
    assert(v.state === a.state && !v.error, 'XIAOMI_CALLBACK_STATE_MISMATCH', 'xiaomi_oauth');
    assert(typeof v.code === 'string' && v.code.length > 0 && v.code.length <= 4096 && !/[&=\r\n]/.test(v.code),
      'XIAOMI_CODE_INVALID', 'xiaomi_oauth');
    return v.code;
  }
  async function waitForXiaomi(a) {
    if (!a.xiaomiLocation) {
      const r = await xiaomiRequest(a, a.xiaomiChallenge.poll, false,
        {stage: 'xiaomi_poll', timeout: 315000});
      const v = success(xiaomiJSON(r.responseText, 'xiaomi_poll'), 'xiaomi_poll');
      a.xiaomiLocation = xiaomiURL(fields(v, ['location'], 'xiaomi_poll').location, 'xiaomi_poll').href;
      hideQR(a); delete a.xiaomiChallenge;
      // QR confirmation is complete. Bound the following OAuth exchanges
      // separately; a used or expired QR is never silently issued again.
      a.expires = Date.now() + 180000;
    }
    let url = a.xiaomiLocation;
    for (let i = 0; i < 12; i++) {
      if (url.startsWith(XIAOMI_CALLBACK + '?')) {
        a.xiaomiCode = xiaomiCallback(a, url); delete a.xiaomiLocation; return;
      }
      const r = await xiaomiRequest(a, url, false, {stage: 'xiaomi_oauth'});
      let next = responseHeader(r.responseHeaders, 'location');
      if (!next && /^(?:&&&START&&&|@json:|\s*\{)/.test(r.responseText)) {
        const v = xiaomiJSON(r.responseText, 'xiaomi_oauth');
        assert(v.code === 0 || v.code === 302, 'XIAOMI_AUTHORIZATION_REQUIRED', 'xiaomi_oauth');
        next = v.location || v.data?.location;
      }
      assert(typeof next === 'string' && next, 'XIAOMI_AUTHORIZATION_REQUIRED', 'xiaomi_oauth');
      url = new URL(next, url).href;
      if (url.startsWith(XIAOMI_CALLBACK + '?')) xiaomiCallback(a, url);
      else xiaomiURL(url, 'xiaomi_oauth');
      a.xiaomiLocation = url;
    }
    throw failure('REDIRECT_LIMIT', 'xiaomi_oauth');
  }
  async function xiaomiCipher(value, decrypt = false) {
    // SDK AESEncryption: AES-128-ECB + PKCS#7, public shipped protocol key.
    // WebCrypto exposes CBC. Its first block with a zero IV is ECB; an extra
    // correctly encrypted padding block lets CBC decrypt one arbitrary block.
    const stage = 'xiaomi_sdk';
    const key = await crypto.subtle.importKey('raw', new TextEncoder().encode('migc_game_sdkkey'),
      'AES-CBC', false, ['encrypt', 'decrypt']);
    const iv = new Uint8Array(16);
    let bytes;
    if (decrypt) {
      assert(typeof value === 'string' && /^[A-Za-z0-9+/=\s]+$/.test(value) && value.length <= 65536,
        'XIAOMI_CIPHER_INVALID', stage);
      bytes = b64decode(value.replace(/\s/g, ''));
      assert(bytes.length > 0 && bytes.length % 16 === 0, 'XIAOMI_CIPHER_INVALID', stage);
    } else {
      const plain = new TextEncoder().encode(value);
      assert(plain.length <= 16384, 'REQUEST_TOO_LARGE', stage);
      const padding = 16 - plain.length % 16;
      bytes = new Uint8Array(plain.length + padding); bytes.set(plain); bytes.fill(padding, plain.length);
    }
    const out = new Uint8Array(bytes.length);
    for (let i = 0; i < bytes.length; i += 16) {
      const block = bytes.slice(i, i + 16);
      if (decrypt) {
        const pad = await crypto.subtle.encrypt({name: 'AES-CBC', iv: block}, key, new Uint8Array(16).fill(16));
        const pair = new Uint8Array(32); pair.set(block); pair.set(new Uint8Array(pad).slice(0, 16), 16);
        out.set(new Uint8Array(await crypto.subtle.decrypt({name: 'AES-CBC', iv}, key, pair)), i);
      } else {
        out.set(new Uint8Array(await crypto.subtle.encrypt({name: 'AES-CBC', iv}, key, block)).slice(0, 16), i);
      }
    }
    if (!decrypt) return b64encode(out);
    const padding = out[out.length - 1];
    assert(padding >= 1 && padding <= 16 && out.slice(-padding).every(v => v === padding), 'XIAOMI_CIPHER_INVALID', stage);
    return new TextDecoder('utf-8', {fatal: true}).decode(out.slice(0, -padding));
  }
  async function xiaomiSDK(a, path, plain, post = false) {
    assert(['/misdk/v2/oauth', '/migc-sdk-account/getLoginAppAccount_v2'].includes(path), 'ENDPOINT_DENIED', 'xiaomi_sdk');
    const p = await xiaomiCipher(plain); active(a);
    const base = 'https://account.migc.g.mi.com' + path;
    const r = await xiaomiRequest(a, post ? base : queryURL(base, {p}), false,
      {stage: 'xiaomi_sdk', ...(post ? {body: {p}} : {})});
    return xiaomiJSON(await xiaomiCipher(r.responseText, true), 'xiaomi_sdk');
  }
  function xiaomiGameCredentials(value) {
    assert(value.retCode === 200, 'XIAOMI_GAME_ACCOUNT_REJECTED', 'xiaomi_sdk');
    const v = fields(value, ['appAccountId', 'session'], 'xiaomi_sdk');
    assert(/^\d{1,20}$/.test(v.appAccountId) && v.session.length <= 4096,
      'XIAOMI_GAME_ACCOUNT_INVALID', 'xiaomi_sdk');
    return {uid: v.appAccountId, session: v.session,
      username: typeof value.nickName === 'string' ? value.nickName.slice(0, 128) : ''};
  }
  async function exchangeXiaomi(a) {
    if (!a.xiaomi) {
      if (!a.xiaomiOAuth) {
        if (!a.xiaomiCode) {
          if (!a.xiaomiChallenge && !a.xiaomiLocation) await prepareXiaomi(a);
          await waitForXiaomi(a);
        }
        const v = success(await xiaomiSDK(a, '/misdk/v2/oauth',
          // ViewLoginLayout.WebLoginListenerImpl sends type 4 to the SDK;
          // 40001 is the UI message / WebView bundle type, not this API enum.
          'accountType=4&code=' + a.xiaomiCode + '&isSaveSt=true&appid=2000202'), 'xiaomi_sdk');
        assert(!v.needBindMid, 'XIAOMI_ACCOUNT_BINDING_REQUIRED', 'xiaomi_sdk');
        a.xiaomiOAuth = fields(v, ['uuid', 'st'], 'xiaomi_sdk');
        assert(/^\d{1,20}$/.test(a.xiaomiOAuth.uuid) && !/[&=\r\n]/.test(a.xiaomiOAuth.st),
          'XIAOMI_ACCOUNT_INVALID', 'xiaomi_sdk');
        delete a.xiaomiCode; a.cookies.clear();
      }
      const plain = 'fuid=' + a.xiaomiOAuth.uuid + '&devAppId=' + XIAOMI_GAME_APP + '&toke=' + a.xiaomiOAuth.st +
        '&imei=&sdkVersion=SDK_MI_SP_3.3.0.6&channel=meng_1660_99_android&ua=' +
        encodeURIComponent(navigator.userAgent || 'web') + '&currentChannel=meng_1660_99_android' +
        '&imeiMd5=&firstChannel=meng_1660_99_android&oaid=&needRealNameInfo=0&needServiceToken=1&needRiskControl=1';
      a.xiaomi = xiaomiGameCredentials(await xiaomiSDK(a, '/migc-sdk-account/getLoginAppAccount_v2', plain, true));
      delete a.xiaomiOAuth;
    }
    if (!a.session) {
      // Current APK manifest / PlatformSdk: app 485, package 117, platform
      // 10038. Verified against AnySDK with the owned native session 2026-09-29.
      const r = success(await json(a, 'sgs_session', 'https://anysdk.dobest.cn/v1/login', {
        appid: '485', channel: '', package_id: '117', platform_id: '10038', platform_name: 'xiaomi',
        base: {group_id: '0', device_id: a.device, version_code: '343', version_name: '1.0.343',
          device_mobile: '', device_network: '', device_os: 'android', device_os_version: '', device_pixel: '', device_type: '1', device_version_code: ''},
        ext: JSON.stringify({session_type: 'st_dummy'}),
        data: {thirdparty: 'xiaomi', pid: '10038', gid: '485', uid: a.xiaomi.uid, username: a.xiaomi.username,
          session: a.xiaomi.session, thirdAdult: '0', thirdRealNameStatus: '0', thirdAge: '0'}
      }), 'sgs_session');
      let data = r.data;
      if (typeof data === 'string') {
        try { data = JSON.parse(data); } catch (_) { throw failure('RESPONSE_SCHEMA_CHANGED', 'sgs_session'); }
      }
      a.session = fields(data, ['session'], 'sgs_session').session;
    }
    if (!a.grant) {
      // sgs_mobile_client_channel_info.LoginXiaomi2New; channel 320052 in
      // sgs_channel_info_conf. The native-session exchange was runtime verified.
      const v = success(await json(a, 'sgs_grant', queryURL('https://10th-sdk-login.sanguosha.com/xiaomi2/app/login',
        {ticket: a.session, is_adult: '1'})), 'sgs_grant');
      const grant = validateGrant(v.data);
      assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'sgs_grant');
      a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000;
      remember(a);
    }
    return a.grant;
  }
  // Account web app.e29e7580.js and joint MaodunCipher v1, checked 2026-10-02.
  // Public RSA encryption keys, never private keys or user credentials. Both
  // envelopes completed the live QR-to-SGS exchange before this browser port.
  // Official passport app.e29e7580.js, checked 2026-10-03, SHA-256
  // 69c33e5bc8af7c394a5d67621234102551089746d9b690ab7642f88eb2d1aa60.
  // QR + joint subaccount exchange verified live; public keys are app metadata.
