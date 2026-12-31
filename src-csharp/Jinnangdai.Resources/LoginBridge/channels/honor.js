  function honorURL(raw, stage = 'honor_auth') {
    const u = parseURL(raw, HONOR_HOSTS, stage);
    const paths = u.origin === HONOR_AUTH ? ['/oauth2/v3/silent_token'] :
      u.origin === HONOR_ACCOUNT ? ['/AccountServer/IDM/loginByQrCode'] :
      u.origin === HONOR_GAME ? ['/game/union/sdk/v1/aggregate/login'] :
      ['/DimensionalCode/getqrInfo', '/DimensionalCode/async', '/qrcode/login.jsp'];
    assert(paths.includes(u.pathname) && !u.hash, 'ENDPOINT_DENIED', stage); return u;
  }
  async function honorRequest(a, stage, url, body, jsonBody = false, extra = {}) {
    const u = honorURL(url, stage);
    return isolatedRequest(a, u.href, false, {stage, body, json: jsonBody, raw: extra.raw, timeout: 35000,
      headers: {...(jsonBody ? {'apkVer': '20014301', 'Area-Id': 'CN', 'sdk-version': '2.0.14.301'} : {}),
        ...extra.headers}});
  }
  async function honorJSON(a, stage, url, body, jsonBody = false, extra = {}) {
    const r = await honorRequest(a, stage, url, body, jsonBody, extra);
    assert(r.status === 200, 'OFFICIAL_REDIRECT_REQUIRED', stage);
    let value; try { value = JSON.parse(r.responseText); } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(value && typeof value === 'object' && !Array.isArray(value), 'RESPONSE_SCHEMA_CHANGED', stage);
    return value;
  }
  function honorXML(values) {
    return Object.entries(values).map(([key, value]) => {
      assert(/^[a-zA-Z][a-zA-Z0-9]*$/.test(key), 'HONOR_XML_INVALID', 'honor_account');
      const text = String(value).replace(/[&<>"']/g, c => ({'&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;'}[c]));
      return `<${key}>${text}</${key}>`;
    }).join('');
  }
  function honorLoginResult(xml, owner) {
    // Only the official result envelope and scalar credential fields are read.
    // Reject declarations/entities and duplicate fields instead of interpreting XML.
    assert(typeof xml === 'string' && !/<!/.test(xml), 'HONOR_XML_INVALID', 'honor_account');
    const root = /^\s*(?:<\?xml[^?]*\?>\s*)?<result\s+resultCode="(\d+)">([\s\S]*)<\/result>\s*$/.exec(xml);
    assert(root, 'HONOR_XML_INVALID', 'honor_account');
    assert(root[1] === '0', 'HONOR_ACCOUNT_' + root[1], 'honor_account');
    const body = /^\s*<LoginByQrCodeRsp>([\s\S]*)<\/LoginByQrCodeRsp>\s*$/.exec(root[2]);
    assert(body, 'HONOR_XML_INVALID', 'honor_account');
    const value = key => {
      const matches = [...body[1].matchAll(new RegExp('<' + key + '>([^<]*)</' + key + '>', 'g'))];
      assert(matches.length === 1 && matches[0][1], 'HONOR_XML_FIELD_INVALID', 'honor_account');
      return huaweiText(matches[0][1]);
    };
    assert(value('userID') === owner, 'ACCOUNT_MISMATCH', 'honor_account');
    return value('serviceToken');
  }
  async function prepareHonor(a) {
    const h = a.honor ||= {};
    h.qr = await honorJSON(a, 'honor_qr', HONOR_QR + '/DimensionalCode/getqrInfo',
      {version: '60101', appID: 'com.hihonor.id', loginChannel: '7000700', reqClientType: '701', confirmFlag: '1', lang: 'zh-CN'});
    fields(h.qr, ['content', 'qrToken'], 'honor_qr');
    const link = honorURL(h.qr.content), qp = uniqueParams(link.search.slice(1), 'honor_qr');
    assert(link.origin === HONOR_QR && link.pathname === '/qrcode/login.jsp' && qp.reqClientType === '701' &&
      qp.qrSiteID === '1' && qp.loginChannel === '7000700', 'HONOR_QR_INVALID', 'honor_qr');
    h.qr.code = fields(qp, ['qRCode'], 'honor_qr').qRCode;
    h.qr.siteID = qp.qrSiteID;
    const matrix = encodeBiliQR(h.qr.content, {ecc: 'M'}); assert(matrix, 'HONOR_QR_ENCODING_FAILED', 'honor_qr');
    const size = matrix.size + 8, rects = [];
    for (let y = 0; y < matrix.size; y++) for (let x = 0; x < matrix.size; x++) {
      if (matrix.modules[y][x]) rects.push(`<rect x="${x + 4}" y="${y + 4}" width="1" height="1"/>`);
    }
    hideQR(a); a.image = URL.createObjectURL(new Blob([
      `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size} ${size}" width="280" height="280" shape-rendering="crispEdges"><rect width="100%" height="100%" fill="white"/><g fill="black">${rects.join('')}</g></svg>`
    ], {type: 'image/svg+xml'}));
    ui.screen.alt = '荣耀扫码登录'; ui.screen.src = a.image; ui.screen.hidden = false;
    ui.oppoLink.href = h.qr.content; ui.oppoLink.textContent = h.qr.content; ui.oppoLink.hidden = false;
  }
  async function authorizeHonor(a) {
    if (a.honor?.webCode) { await honorGameLogin(a, a.honor.webCode, ''); return; } /* 网页登录：回调 code 直接走游戏登录 */
    if (!a.honor?.qr) await prepareHonor(a);
    const h = a.honor; assert(!h.confirmationUsed, 'HONOR_CONFIRMATION_CONSUMED', 'honor_auth');
    let r;
    for (;;) {
      try {
        r = await honorJSON(a, 'honor_poll', HONOR_QR + '/DimensionalCode/async', {qrToken: h.qr.qrToken});
      } catch (error) {
        if (error.message !== 'REQUEST_TIMEOUT') throw error;
        active(a); continue;
      }
      const code = String(r.resultCode); if (code === '0') break;
      assert(['103000200', '103000202'].includes(code), code === '103000201' ? 'QR_EXPIRED' : 'HONOR_QR_REJECTED', 'honor_poll');
      await sleep(2000); active(a);
    }
    h.confirmationUsed = true; hideQR(a); a.expires = Date.now() + 180000;
    fields(r, ['userID', 'code', 'userAccount'], 'honor_poll');
    assert(String(r.siteID) === h.qr.siteID && r.accountType !== undefined, 'HONOR_QR_BINDING_MISMATCH', 'honor_account');
    const owner = r.userID, device = a.device;
    const body = '<?xml version="1.0" encoding="UTF-8"?><LoginByQrCodeReq>' + honorXML({
      version: '60101', accountType: r.accountType, userAccount: r.userAccount, userID: owner,
      qrCode: h.qr.code, qrSiteID: h.qr.siteID, code: r.code, appID: 'com.hihonor.id', reqClientType: '7',
      loginChannel: '7000700', osVersion: '', plmn: '', uuid: device, languageCode: 'zh-CN', deviceSecure: '0',
      mainAcctLogin: '1', clientID: HONOR_APP, riskToken: '', loginType: '1'
    }) + '<deviceInfo>' + honorXML({deviceID: device, deviceType: '9', terminalType: 'Chrome Web',
      deviceAliasName: 'Chrome Web'}) + '</deviceInfo></LoginByQrCodeReq>';
    r = await honorRequest(a, 'honor_account', HONOR_ACCOUNT + '/AccountServer/IDM/loginByQrCode', body, false,
      {raw: true, headers: {'Content-Type': 'text/html; charset=UTF-8', Authorization: String(Date.now()),
        PKG: 'com.hihonor.id', UUID: device, 'x-apk-version': '9.0.2.351'}});
    assert(r.status === 200, 'OFFICIAL_REDIRECT_REQUIRED', 'honor_account');
    let service = honorLoginResult(r.responseText, owner);
    assert(service.length >= 20, 'HONOR_SERVICE_TOKEN_INVALID', 'honor_account');
    const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(service + ':com.yoka.sgs.x.honor'));
    service = service.slice(0, 20) + [...new Uint8Array(digest)].map(b => b.toString(16).padStart(2, '0')).join('');
    // client_id is required in the URL even when present in the form body.
    const token = await honorJSON(a, 'honor_token', queryURL(HONOR_AUTH + '/oauth2/v3/silent_token',
      {Version: '60101', cVersion: '9.0.2.351', client_id: HONOR_APP}),
      {grant_type: 'service_token', service_token: service, scope: 'openid profile', device_type: '9',
        package_name: 'com.yoka.sgs.x.honor', siteId: h.qr.siteID, device_id: device,
        client_id: HONOR_APP, need_code: 'true', app_version: '1.0.347'}, false,
      {headers: {PKG: 'com.yoka.sgs.x.honor', APPID: HONOR_APP, UUID: device, 'x-apk-version': '9.0.2.351'}});
    service = '';
    // Use the direct HTTPS token response, not unverified JWT contents.
    fields(token, ['open_id', 'code'], 'honor_token');
    await honorGameLogin(a, token.code, token.open_id);
  }
  async function honorGameLogin(a, oauthCode, openId) {
    const result = await honorJSON(a, 'honor_game', HONOR_GAME + '/game/union/sdk/v1/aggregate/login',
      {amsPackageName: 'com.hihonor.gameassistant.gameservice', appId: HONOR_APP, oauthCode,
        realNameAuthMode: 0, scene: 0, trackingStr: '', tInfo: {pName: 'com.yoka.sgs.x.honor',
          apkVer: 20014301, apkVerName: '2.0.14.301', language: 'zh-CN'}}, true);
    const login = result.loginData, data = login?.data, u = data?.unionToken;
    assert(login?.errorCode === 0, 'HONOR_GAME_REJECTED', 'honor_game');
    assert(data?.appId === HONOR_APP && (!openId || u?.openId === openId), 'ACCOUNT_MISMATCH', 'honor_game'); /* 网页登录没有扫码链上的 open_id 可对 */
    assert(data.realInfo?.hasRealName === true && data.realInfo?.isAdult === true && !data.isChildAccount,
      'NATIVE_CONFIRMATION_REQUIRED', 'honor_game');
    fields(u, ['openId', 'token'], 'honor_game');
    // Honor returns no token lifetime; 0 means the server decides at the next exchange.
    a.cookies.clear(); a.honor = {auth: {uid: u.openId, session: u.token, expires: 0}};
  }
  async function exchangeHonor(a) {
    try {
      if (!a.honor?.auth) await authorizeHonor(a);
      const auth = a.honor.auth;
      assert(!auth.expires || auth.expires > Date.now(), 'SAVED_SESSION_EXPIRED', 'honor_game');
      if (!a.session) {
        const r = success(await json(a, 'sgs_session', 'https://anysdk.dobest.cn/v1/login', {
          appid: '485', channel: '', package_id: '377', platform_id: '50027', platform_name: 'honor',
          base: {group_id: '0', device_id: a.device, version_code: '347', version_name: '1.0.347', device_mobile: '',
            device_network: '', device_os: 'android', device_os_version: '', device_pixel: '', device_type: '1', device_version_code: ''},
          ext: JSON.stringify({session_type: 'st_dummy'}),
          data: {thirdparty: 'honor', pid: '50027', gid: '485', uid: auth.uid, username: '', session: auth.session}
        }), 'sgs_session');
        assert(r.data?.thirdparty === 'honor' && String(r.data.cId) === '50027', 'HONOR_CHANNEL_MISMATCH', 'sgs_session');
        a.session = fields(r.data, ['session'], 'sgs_session').session;
      }
      if (!a.grant) {
        // Native AppPlatform THIRD_YJ_HONOUR disables the generic AnySDK real-name query;
        // UserSdkManager supplies status=1. Honor gamecenter realInfo was independently checked above.
        const r = success(await json(a, 'sgs_grant', queryURL('https://10th-sdk-login.sanguosha.com/honor/app/login',
          {ticket: a.session, is_adult: '1'})), 'sgs_grant');
        // SGS returns the Honor OpenID. AnySDK data.uid/ext.uid are separate identifiers.
        assert(r.data?.third_account_id === auth.uid, 'ACCOUNT_MISMATCH', 'sgs_grant');
        const grant = validateGrant(r.data);
        assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'sgs_grant');
        a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000; remember(a);
      }
      return a.grant;
    } catch (error) { a.renewalFailed = true; throw error; }
  }

