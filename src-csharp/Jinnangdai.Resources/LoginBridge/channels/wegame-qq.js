  async function qqText(a, url) {
    return (await transport(a, url, {qq: true})).responseText;
  }
  function callback(a, raw) {
    const u = new URL(raw);
    assert(u.protocol === 'auth:' && u.host === 'tauth.qq.com' && u.pathname === '/' &&
      !u.username && !u.password, 'QQ_CALLBACK_TARGET_MISMATCH', 'qq_callback');
    let values = uniqueParams((u.hash || u.search).slice(1), 'qq_callback');
    if (values.response) {
      try { values = JSON.parse(values.response); } catch (_) { throw failure('QQ_CALLBACK_INVALID', 'qq_callback'); }
    }
    assert(values?.state === a.state && !values.error && String(values.ret || '0') === '0',
      'QQ_CALLBACK_STATE_MISMATCH', 'qq_callback');
    return fields(values, ['openid', 'access_token'], 'qq_callback');
  }
  async function proxy(a, raw) {
    assert(isProxy(raw), 'QQ_PROXY_INVALID', 'qq_callback');
    const u = new URL(raw);
    const values = uniqueParams([u.search.slice(1), u.hash.slice(1)].filter(Boolean).join('&'), 'qq_callback');
    assert(values.appid === QQ_APP, 'QQ_APPLICATION_MISMATCH', 'qq_callback');
    if (/^[a-f0-9]{32}$/i.test(values.openid || '') && /^[a-f0-9]{32}$/i.test(values.access_token || '')) {
      return {openid: values.openid, access_token: values.access_token};
    }
    assert(values.redirect_uri_key && values.redirect_uri_key.length <= 8192, 'QQ_PROXY_KEY_MISSING', 'qq_callback');
    const text = await qqText(a, queryURL('https://openmobile.qq.com/oauth2.0/m_get_redirect_url', {keystr: values.redirect_uri_key}));
    const match = /^\s*_Callback\((.*)\);?\s*$/s.exec(text);
    assert(match, 'QQ_PROXY_RESPONSE_CHANGED', 'qq_callback');
    let value;
    try { value = JSON.parse(match[1]); } catch (_) { throw failure('QQ_PROXY_INVALID_JSON', 'qq_callback'); }
    assert(String(value.ret) === '0' && typeof value.url === 'string', 'QQ_PROXY_REJECTED', 'qq_callback');
    return callback(a, value.url);
  }
  async function redeem(a) {
    a.stage = 'qq_callback';
    if (isProxy(a.redirect)) return proxy(a, a.redirect);
    const response = await transport(a, a.redirect, {qq: true});
    if (isProxy(response.finalUrl)) return proxy(a, response.finalUrl);
    const match = /(?:location(?:\.href)?|location\.replace)\s*(?:=|\()\s*['"](auth:\/\/tauth\.qq\.com\/[^'"\s<>]+)['"]/.exec(response.responseText);
    assert(match, 'QQ_AUTH_CALLBACK_NOT_RETURNED', 'qq_callback');
    return callback(a, decodeJS(match[1]));
  }
  async function prepare(a) {
    a.stage = 'qq_authorize';
    const auth = await qqText(a, queryURL('https://openmobile.qq.com/oauth2.0/m_authorize', {
      client_id: QQ_APP, scope: 'get_simple_userinfo', response_type: 'token', redirect_uri: 'auth://tauth.qq.com/',
      display: 'mobile', style: 'qr', pf: 'openmobile_android', isadd: '1', cancel_display: '1',
      switch: '1', compat_v: '1', state: a.state
    }));
    const match = /var\s+src\s*=\s*"([^"\n]+)"/.exec(auth);
    assert(match, 'QQ_AUTH_PAGE_CHANGED', a.stage);
    a.loginURL = decodeJS(match[1]);
    const u = parseURL(a.loginURL, QQ_HOSTS, a.stage);
    a.query = uniqueParams(u.search.slice(1), a.stage);
    assert(u.hostname === 'xui.ptlogin2.qq.com' && u.pathname === '/cgi-bin/xlogin' &&
      a.query.pt_3rd_aid === QQ_APP && a.query.state === a.state && a.query.force_qr === '1', 'QQ_APPLICATION_MISMATCH', a.stage);
    a.stage = 'qq_login_page';
    const html = await qqText(a, a.loginURL);
    assert(html.includes('id="qrimg"'), 'QQ_QR_CAPABILITY_UNAVAILABLE', a.stage);
    a.version = /ptui_version\s*=\s*encodeURIComponent\("([0-9]+)"\)/.exec(html)?.[1] || '';
    a.stage = 'qq_qr';
    const image = await transport(a, queryURL('https://ssl.ptlogin2.qq.com/ptqrshow', {
      s: '8', e: '0', appid: a.query.appid, type: '0', t: Math.random().toString(),
      u1: a.query.s_url, daid: a.query.daid, pt_3rd_aid: QQ_APP
    }), {qq: true, binary: true, limit: 262144});
    const bytes = new Uint8Array(image.response);
    assert(bytes.length >= 33 && [137,80,78,71,13,10,26,10].every((v,i) => bytes[i] === v) &&
      String.fromCharCode(...bytes.slice(12,16)) === 'IHDR', 'QQ_QR_IMAGE_INVALID', a.stage);
    const size = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    assert([size.getUint32(16), size.getUint32(20)].every(v => v >= 32 && v <= 2048), 'QQ_QR_IMAGE_INVALID', a.stage);
    a.qrsig = a.cookies.qrsig(); // Fail before asking for a scan if browser hides it.
    a.image = URL.createObjectURL(new Blob([bytes], {type: 'image/png'}));
    ui.screen.alt = 'QQ'; ui.screen.src = a.image; ui.screen.hidden = false;
    a.stage = 'waiting_scan';
  }
  async function waitForQQ(a) {
    prefetchEntryArtwork(a);
    while (!a.redirect) {
      active(a);
      a.stage = 'qq_poll';
      const text = await qqText(a, queryURL('https://ssl.ptlogin2.qq.com/ptqrlogin', {
        u1: a.query.s_url, from_ui: '1', type: '1', ptlang: '2052', ptqrtoken: String(hash33(a.qrsig)),
        daid: a.query.daid, aid: a.query.appid, pt_3rd_aid: QQ_APP,
        pt_openlogin_data: new URL(a.loginURL).search.slice(1) + '&pt_flex=1', device: '2', ptopt: '1',
        pt_uistyle: a.query.style, jsver: a.version, r: Math.random().toString()
      }));
      const match = /^\s*ptuiCB\((.*)\);?\s*$/s.exec(text);
      assert(match, 'QQ_POLL_RESPONSE_CHANGED', a.stage);
      const args = [...match[1].matchAll(/'((?:\\.|[^'\\])*)'/g)].map(m => decodeJS(m[1]));
      assert(args.length >= 5 && /^\d+$/.test(args[0]), 'QQ_POLL_SCHEMA_CHANGED', a.stage);
      const code = Number(args[0]);
      if (code === 0) { a.redirect = args[2]; a.expires = Date.now() + 600000; return; }
      assert(code === 66 || code === 67, code === 65 ? 'QQ_QR_EXPIRED' : 'QQ_REJECTED_' + code, a.stage);
      a.stage = code === 67 ? 'waiting_confirmation' : 'waiting_scan';
      await sleep(code === 67 ? 1000 : 3100);
    }
  }
  // Tencent app QR page verified 2026-09-21 with the APK's AppID/package.
  // Official padauth.js SHA-256: 291a1a27006e98f4290635efa323679d5bd229e03b2e2246ee979de5c80fddbc.
  // QR issuance/polling verified; complete browser authorization needs runtime QA.
