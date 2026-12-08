  function xiaomiURL(raw, stage = 'xiaomi_qr') {
    let u;
    try { u = new URL(raw); } catch (_) { throw failure('ENDPOINT_DENIED', stage); }
    // Regional account / long-poll hosts are selected by the official service.
    // Accept that namespace without hard-coding Singapore or an IP location.
    assert(/^(?:(?:[a-z0-9-]+\.)?(?:lp\.)?)?account\.xiaomi\.com$/.test(u.hostname) ||
      u.hostname === 'account.migc.g.mi.com', 'ENDPOINT_DENIED', stage);
    return parseURL(raw, new Set([u.hostname]), stage);
  }
  function xiaomiRequest(a, raw, image = false, options = {}) {
    return isolatedRequest(a, xiaomiURL(raw, options.stage || 'xiaomi_qr').href, image, options);
  }
