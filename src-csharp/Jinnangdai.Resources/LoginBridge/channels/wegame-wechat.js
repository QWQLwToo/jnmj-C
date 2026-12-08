  function wxCallback(a, raw) {
    let u;
    try { u = new URL(raw); } catch (_) { throw failure('WX_CALLBACK_INVALID', 'wx_callback'); }
    assert(u.protocol === WX_APP + ':' && u.hostname === 'oauth' && !u.username && !u.password &&
      !u.port && !u.hash && (u.pathname === '' || u.pathname === '/'), 'WX_APPLICATION_MISMATCH', 'wx_callback');
    const p = uniqueParams(u.search.slice(1), 'wx_callback');
    assert(p.state === a.state, 'WX_STATE_MISMATCH', 'wx_callback');
    assert(typeof p.code === 'string' && /^[A-Za-z0-9_-]{8,256}$/.test(p.code), 'WX_CODE_MISSING', 'wx_callback');
    return p.code;
  }
  function wxPollResult(text) {
    // Strict assignment parser: no eval, remote script execution or arbitrary redirects.
    const p = Object.create(null);
    const assignment = /\s*window\.(wx_errcode|wx_redirecturl|wx_nickname)\s*=\s*(\d+|'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*")\s*;\s*/y;
    let offset = 0;
    while (offset < text.length) {
      if (!text.slice(offset).trim()) break;
      assignment.lastIndex = offset;
      const m = assignment.exec(text);
      assert(m && !Object.hasOwn(p, m[1]), 'WX_POLL_RESPONSE_CHANGED', 'wx_poll');
      p[m[1]] = m[1] === 'wx_errcode' ? Number(m[2]) : decodeJS(m[2].slice(1, -1));
      offset = assignment.lastIndex;
    }
    assert(Number.isInteger(p.wx_errcode), 'WX_POLL_RESPONSE_CHANGED', 'wx_poll');
    return p;
  }
  async function prepareWX(a) {
    a.stage = 'wx_authorize';
    const r = await transport(a, queryURL('https://open.weixin.qq.com/connect/app/qrconnect', {
      appid: WX_APP, bundleid: 'com.tencent.yoka.newsgs', scope: 'snsapi_userinfo', state: a.state
    }), {wx: true});
    const html = r.responseText;
    const uuid = /\buuid:\s*"([A-Za-z0-9_-]{8,128})"/.exec(html)?.[1];
    assert(uuid && /\bappid:\s*"wxba26a260a325b6f8"/.test(html) &&
      html.includes('https://open.weixin.qq.com/connect/qrcode/' + uuid), 'WX_QR_CAPABILITY_UNAVAILABLE', a.stage);
    a.stage = 'wx_qr';
    const image = await transport(a, 'https://open.weixin.qq.com/connect/qrcode/' + uuid,
      {wx: true, binary: true, limit: 262144});
    const bytes = new Uint8Array(image.response);
    // Unlike QQ's PNG, the observed official WeChat endpoint returns JPEG.
    const png = bytes.length >= 33 && [137,80,78,71,13,10,26,10].every((v,i) => bytes[i] === v) &&
      String.fromCharCode(...bytes.slice(12,16)) === 'IHDR';
    const jpeg = bytes.length >= 16 && bytes[0] === 255 && bytes[1] === 216 && bytes[2] === 255 &&
      bytes[bytes.length - 2] === 255 && bytes[bytes.length - 1] === 217;
    assert(png || jpeg, 'WX_QR_IMAGE_INVALID', a.stage);
    a.wxUUID = uuid;
    a.image = URL.createObjectURL(new Blob([bytes], {type: png ? 'image/png' : 'image/jpeg'}));
    ui.screen.alt = '以微信登录 WeGame'; ui.screen.src = a.image; ui.screen.hidden = false;
    a.stage = 'waiting_scan';
  }
  async function waitForWX(a) {
    prefetchEntryArtwork(a);
    while (!a.wxCode) {
      active(a); a.stage = 'wx_poll';
      let r;
      try {
        r = await transport(a, queryURL('https://long.open.weixin.qq.com/connect/l/qrconnect', {
          uuid: a.wxUUID, f: 'url', _: String(Date.now())
        }), {wx: true, timeout: 65000, limit: 32768});
      } catch (error) {
        if (!['REQUEST_TIMEOUT', 'NETWORK_ERROR'].includes(error.message)) throw error;
        active(a); await sleep(2000); continue;
      }
      const p = wxPollResult(r.responseText), code = p.wx_errcode;
      if (code === 405) {
        a.wxCode = wxCallback(a, p.wx_redirecturl);
        a.expires = Date.now() + 600000; hideQR(a); return;
      }
      assert(code === 404 || code === 408, code === 402 ? 'WX_QR_EXPIRED' : 'WX_REJECTED_' + code, a.stage);
      a.stage = code === 404 ? 'waiting_confirmation' : 'waiting_scan';
      await sleep(code === 404 ? 1000 : 2000);
    }
  }
