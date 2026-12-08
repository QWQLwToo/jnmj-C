  function biliSigned(input, key, timestamp = Math.floor(Date.now() / 1000)) {
    assert(typeof key === 'string' && key.length > 0 && key.length <= 512,
      'BILI_APPLICATION_CONFIG_MISSING', 'bili_config');
    const data = {...input, timestamp: String(timestamp)};
    assert(!Object.hasOwn(data, 'sign'), 'BILI_DUPLICATE_SIGNATURE', 'bili_sign');
    data.sign = md5(Object.keys(data).sort().map(k => String(data[k])).join('') + key);
    return data;
  }
  async function biliPost(a, stage, path, input) {
    a.stage = stage;
    const response = await transport(a, 'https://wpg-api.biligame.com' + path,
      {form: true, body: biliSigned(input, BILI_CONFIG.appKey), limit: 131072});
    let r;
    try { r = JSON.parse(response.responseText); } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(r && typeof r === 'object' && !Array.isArray(r) && Number.isInteger(r.code),
      'BILI_RESPONSE_SCHEMA_CHANGED', stage);
    return r;
  }
  function biliQRURL(r) {
    const data = fields(r, ['ticket', 'redirect_url', 'game_base_id'], 'bili_qr');
    const u = parseURL(data.redirect_url, new Set(['game.bilibili.com']), 'bili_qr');
    assert(u.pathname === '/sdk/scanH5/' && !u.search && !u.hash && data.game_base_id === '110547' &&
      data.ticket.length <= 1024, 'BILI_QR_TARGET_MISMATCH', 'bili_qr');
    u.search = new URLSearchParams({ticket: data.ticket, fromNative: '1', id: data.game_base_id});
    return u.href;
  }
  async function prepareBili(a) {
    assert(BILI_CONFIG.appKey && BILI_CONFIG.macId, 'BILI_APPLICATION_CONFIG_MISSING', 'bili_config');
    if (!a.biliChallenge) {
      a.biliChallenge = success(await biliPost(a, 'bili_generate', '/api/pcg/qrcode/login/generate',
        {game_id: BILI_CONFIG.gameId}), 'bili_generate');
    }
    const text = biliQRURL(a.biliChallenge);
    const matrix = encodeBiliQR(text, {ecc: 'M'});
    assert(matrix, 'BILI_QR_ENCODING_FAILED', 'bili_qr');
    const size = matrix.size + 8, paths = [];
    for (let y = 0; y < matrix.size; y++) for (let x = 0; x < matrix.size; x++) {
      if (matrix.modules[y][x]) paths.push('M' + (x + 4) + ',' + (y + 4) + 'h1v1h-1z');
    }
    const svg = '<svg xmlns="http://www.w3.org/2000/svg" width="' + size * 5 + '" height="' + size * 5 +
      '" viewBox="0 0 ' + size + ' ' + size + '" shape-rendering="crispEdges"><path fill="white" d="M0 0h' + size +
      'v' + size + 'H0z"/><path fill="black" d="' + paths.join('') + '"/></svg>';
    a.image = URL.createObjectURL(new Blob([svg], {type: 'image/svg+xml'}));
    ui.screen.alt = 'bilibili 扫码登录'; ui.screen.src = a.image; ui.screen.hidden = false;
    a.stage = 'waiting_scan';
  }
  async function waitForBili(a) {
    prefetchEntryArtwork(a);
    while (!a.bili) {
      active(a);
      let r;
      try {
        r = await biliPost(a, 'bili_poll', '/api/pcg/qrcode/login/status/poll', {
          game_id: BILI_CONFIG.gameId, is_gov_ver: '1', mac_id: BILI_CONFIG.macId,
          merchant_id: BILI_CONFIG.merchantId, ticket: a.biliChallenge.ticket, zone_id: BILI_CONFIG.zoneId
        });
      } catch (error) {
        if (!['NETWORK_ERROR', 'REQUEST_TIMEOUT', 'HTTP_502', 'HTTP_503', 'HTTP_504'].includes(error.message)) throw error;
        active(a); await sleep(2000); continue;
      }
      if (r.code === 0) {
        assert(Number(r.user_limit_status || 0) === 0, 'BILI_ACCOUNT_RESTRICTED', 'bili_auth');
        a.bili = validateBiliAuth(r);
        a.expires = Date.now() + 600000;
        hideQR(a); delete a.biliChallenge; return;
      }
      assert(r.code === 122022 || r.code === 122024,
        r.code === 122023 ? 'BILI_QR_EXPIRED' : 'OFFICIAL_REJECTED_' + r.code, 'bili_poll');
      a.stage = r.code === 122024 ? 'waiting_confirmation' : 'waiting_scan';
      await sleep(r.code === 122024 ? 1000 : 2000);
    }
  }
  async function exchangeBili(a) {
    if (!a.bili) {
      if (!a.image) await prepareBili(a);
      await waitForBili(a);
    }
    assert(a.bili.expires * 1000 > Date.now(), 'SAVED_SESSION_EXPIRED', 'bili_auth');
    if (!a.grant) {
      const r = success(await json(a, 'bili_grant', queryURL('https://10th-ly-login.sanguosha.com/bilibili/login',
        {access_key: a.bili.access_key})), 'bili_grant');
      assert(String(r.data?.channel_id) === '120133', 'BILI_CHANNEL_MISMATCH', 'bili_grant');
      const grant = validateBiliGrant(r.data);
      assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'bili_grant');
      a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000;
      remember(a);
    }
    return a.grant;
  }
  // ---- OPPO (HeyTap account web QR) ----
