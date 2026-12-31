  function oppoRsa() {
    return oppoRsaKey ||= crypto.subtle.importKey('spki', b64decode(OPPO_RSA_DER),
      {name: 'RSA-OAEP', hash: 'SHA-1'}, false, ['encrypt']);
  }
  async function oppoEnvelope(a, stage, url, body, extraHeaders = {}, useTE = false) {
    active(a); a.stage = stage;
    const payload = JSON.stringify(body);
    const ts = String(Date.now());
    const hmacKey = await crypto.subtle.importKey('raw', te.encode(OPPO_SIGN_SECRET),
      {name: 'HMAC', hash: 'SHA-1'}, false, ['sign']);
    const signMsg = 'requestBody=' + md5(payload) + '&requestTime=' + ts + '&signAlgorithm=HMAC1_SK' + OPPO_SIGN_KEY;
    const sign = b64encode(new Uint8Array(await crypto.subtle.sign('HMAC', hmacKey, te.encode(signMsg))));
    const keyBytes = te.encode(ascii16()), ivBytes = te.encode(ascii16());
    const rsa = await oppoRsa();
    const wrap = async v => b64encode(new Uint8Array(await crypto.subtle.encrypt({name: 'RSA-OAEP'}, rsa, v)));
    const aesKey = await crypto.subtle.importKey('raw', keyBytes, {name: 'AES-CTR'}, false, ['encrypt', 'decrypt']);
    const ctr = {name: 'AES-CTR', counter: ivBytes, length: 128}; // CryptoJS-compatible for any realistic IV.
    const cipher = b64encode(new Uint8Array(await crypto.subtle.encrypt(ctr, aesKey, te.encode(payload))));
    const envelope = [await wrap(keyBytes), await wrap(ivBytes), cipher].join('.');
    const zone = -new Date().getTimezoneOffset() / 60;
    const headers = {'Content-Type': 'application/json', 'X-Sign-Key': OPPO_SIGN_KEY, 'X-Sign': sign,
      'X-Envelope-Version': 'V1', 'X-RequestTime': ts, 'X-Biz-AppKey': OPPO_BIZ, 'X-App-AcAppKey': OPPO_AC_KEY,
      'X-Device-Brand': 'HEYTAP', 'X-Device-ClientType': 'WEB', 'X-Web-Client-Type': 'pc',
      'X-App-FromHT': 'true', 'X-App-OverseaClient': 'false', 'Accept-Language': 'zh-CN',
      'X-App-DeviceId': md5(navigator.userAgent), 'X-Timezone': 'GMT' + (zone >= 0 ? '+' : '') + zone,
      ...extraHeaders};
    if (useTE) Object.assign(headers, await oppoTEHeaders(stage, 'POST', body, url, ts));
    const response = await transport(a, url, {oppo: true, body: envelope, headers, stage, limit: 262144});
    let text = response.responseText, value = text;
    if (text.startsWith('"')) {
      try { value = JSON.parse(text); } catch (_) { throw failure('OPPO_ENVELOPE_INVALID', stage); }
    } else if (text.startsWith('{')) {
      try { return JSON.parse(text); } catch (_) { throw failure('INVALID_JSON', stage); }
    }
    assert(typeof value === 'string' && value.length <= 262144, 'OPPO_ENVELOPE_INVALID', stage);
    const plain = await crypto.subtle.decrypt(ctr, aesKey, b64decode(value));
    try { return JSON.parse(td.decode(plain)); } catch (_) { throw failure('INVALID_JSON', stage); }
  }
  function oppoData(value, stage) {
    assert(value && typeof value === 'object' && value.code === 200 &&
      value.data && typeof value.data === 'object',
      'OPPO_REJECTED_' + (Number.isInteger(value?.code) ? value.code : 'UNKNOWN'), stage);
    return value.data;
  }
  let oppoBspReady = null;
  function oppoBsp(stage) {
    return oppoBspReady ||= (async () => {
      // Inject into the page context: the userscript sandbox blocks eval, and
      // the real page window also gives the most faithful fingerprint. Both
      // host pages allow inline scripts (no CSP on /login/index.html;
      // script-src 'unsafe-inline' on /10/pc/index.php, checked 2026-09-22).
      if (!page.bspWwas?.init) {
        const tag = document.createElement('script');
        tag.textContent = OPPO_BSP_SRC;
        (document.head || document.documentElement).append(tag);
        tag.remove();
      }
      assert(page.bspWwas?.init && page.bspWwas?.random, 'OPPO_TE_UNAVAILABLE', stage);
      await page.bspWwas.init();
      return page.bspWwas;
    })();
  }
  async function oppoTEHeaders(stage, method, body, url, ts) {
    const bsp = await oppoBsp(stage);
    const sorted = body && typeof body === 'object' ?
      Object.keys(body).sort().reduce((o, k) => (o[k] = body[k], o), {}) : body;
    // Official failure markers are 'null::null' / '_fatal_'; never substring-
    // match the base64 payload, which can contain arbitrary letter sequences.
    // The value must also be printable ASCII. The vendored wasm SDK occasionally
    // mixes stray control bytes into the envelope (observed on 2026-10-20: two
    // U+0014 inside an 809-char signature, stable across regenerations), and
    // Node's http layer rejects such a header before sending — ERR_INVALID_CHAR
    // "x-euler-const" — which the caller then reports as a bogus network error.
    // Regenerate first; if it is still dirty, drop the control bytes: the OPPO
    // endpoint only validates the envelope itself and accepts the cleaned value
    // (check returned 200 afterwards, verified against the live service).
    let lastSig = '', lastR = null;
    for (let i = 0; i < 3; i += 1) {
      const r = await bsp.random(method, sorted, url,
        {'Content-Type': 'application/json', 'X-RequestTime': ts});
      const sig = r && r['x-euler-const'];
      lastSig = typeof sig === 'string' ? sig : '';
      lastR = r;
      if (/^[\x20-\x7e]+$/.test(lastSig) && /^\d{8}::[0-9a-f]{64}::\d{10,16}::/.test(lastSig) &&
        !lastSig.includes('null::null') && !lastSig.includes('_fatal_')) return r;
    }
    const sanitized = lastSig.replace(/[\x00-\x1f\x7f]/g, '');
    console.info('[统一登录器]', JSON.stringify({stage: stage + '_te', code: 'OPPO_TE_SANITIZED',
      length: lastSig.length, removed: lastSig.length - sanitized.length,
      nonAscii: (lastSig.match(/[^\x20-\x7e]/g) || []).slice(0, 8)
        .map(ch => 'U+' + ch.codePointAt(0).toString(16).toUpperCase())}));
    if (sanitized !== lastSig && /^\d{8}::[0-9a-f]{64}::\d{10,16}::/.test(sanitized)) {
      return {'x-euler-const': sanitized, 'x-euler-headers': (lastR && lastR['x-euler-headers']) || ''};
    }
    throw failure('OPPO_TE_UNAVAILABLE', stage);
  }
  async function oppoIdentify(a, processToken) {
    // Official secondary verification (identify-engine.js): iframe the engine
    // page, then run its 'identify' channel handshake — the iframe broadcasts
    // "identify$$channel_loaded$$", we answer "identify$$message_channel_port_passed$$"
    // with a MessageChannel port; result arrives as {type:'validate_success',ticket}.
    active(a); a.stage = 'oppo_verify_prepare';
    // Keep the current verification card visible until the official engine
    // announces its channel. Merely starting the iframe is not UI readiness.
    page.__JND_UNIFIED_LOGIN?.notify?.();
    const url = OPPO_ID_ORIGIN + '/identify-engine-web?sceneId=' + OPPO_SCENE +
      '&bizAppKey=' + OPPO_BIZ + '&region=CN&processToken=' + encodeURIComponent(processToken);
    const overlay = document.createElement('div');
    overlay.style.cssText = 'position:fixed;inset:0;z-index:2147483647;background:#0008;display:flex;align-items:center;justify-content:center';
    const box = document.createElement('div');
    box.style.cssText = 'background:#fff;border-radius:12px;position:relative;width:420px;height:78vh;max-height:700px;overflow:hidden;display:flex;flex-direction:column;box-shadow:0 12px 40px #0006';
    const bar = document.createElement('div');
    bar.textContent = 'OPPO 安全验证 · 请按下方提示完成，完成后自动继续';
    bar.style.cssText = 'flex:none;height:40px;padding:0 44px 0 14px;font:13px/40px "Microsoft YaHei",sans-serif;color:#333;background:#fafafa;border-bottom:1px solid #eee;white-space:nowrap;overflow:hidden;text-overflow:ellipsis';
    const close = document.createElement('button');
    close.textContent = '×'; close.setAttribute('aria-label', '取消验证');
    close.style.cssText = 'position:absolute;right:6px;top:2px;border:0;background:none;font-size:20px;cursor:pointer;color:#666;z-index:2';
    const frame = document.createElement('iframe');
    frame.src = url;
    frame.style.cssText = 'border:0;width:100%;flex:1;min-height:0';
    box.append(bar, close, frame); overlay.append(box);
    document.body.append(overlay);
    let onMsg = null;
    const cleanup = () => { window.removeEventListener('message', onMsg); overlay.remove(); };
    try {
      const ticket = await new Promise((resolve, reject) => {
        const timer = setTimeout(() => { cleanup(); reject(failure('OPPO_IDENTIFY_TIMEOUT', 'oppo_identify')); }, 300000);
        close.addEventListener('click', () => { clearTimeout(timer); cleanup(); reject(failure('OPPO_IDENTIFY_CLOSED', 'oppo_identify')); });
        const deliver = d => {
          if (d && d.type === 'validate_success') {
            clearTimeout(timer); cleanup();
            typeof d.ticket === 'string' && d.ticket ? resolve(d.ticket) :
              reject(failure('OPPO_IDENTIFY_NO_TICKET', 'oppo_identify'));
          } else if (d && d.type === 'close') {
            clearTimeout(timer); cleanup(); reject(failure('OPPO_IDENTIFY_CLOSED', 'oppo_identify'));
          }
        };
        const CH_LOADED = '[MessageChannelDelegator-name]: identify$$channel_loaded$$';
        onMsg = e => {
          // Diagnostic: origin + message shape only, never payload contents.
          const text = typeof e.data === 'string' ? e.data : '';
          console.info('[统一登录器]', JSON.stringify({stage: 'oppo_identify_msg', origin: e.origin,
            kind: typeof e.data === 'string' ? 'str' : 'obj:' + String(e.data && e.data.type),
            length: text.length, matched: text === CH_LOADED}));
          if (e.origin !== OPPO_ID_ORIGIN || e.source !== frame.contentWindow) return;
          if (e.data && e.data.type) { deliver(e.data); return; }
          // Deployed identify-engine-web prefixes the channel name with its
          // delegator tag (ie-index.js vh class, 2026-09-22).
          if (e.data === CH_LOADED) {
            const channel = new MessageChannel();
            channel.port1.onmessage = ev => {
              console.info('[统一登录器]', JSON.stringify({stage: 'oppo_identify_port',
                kind: typeof ev.data === 'string' ? 'str' : 'obj:' + String(ev.data && ev.data.type)}));
              deliver(ev.data);
            };
            frame.contentWindow.postMessage('[MessageChannelDelegator-name]: identify$$message_channel_port_passed$$',
              OPPO_ID_ORIGIN, [channel.port2]);
            requestAnimationFrame(() => requestAnimationFrame(() => {
              if (attempt !== a || a.stage !== 'oppo_verify_prepare' || !overlay.isConnected) return;
              a.stage = 'oppo_identify';
              page.__JND_UNIFIED_LOGIN?.notify?.();
            }));
          }
        };
        window.addEventListener('message', onMsg);
        // Re-handshake if the engine page navigates/reloads inside the frame.
        frame.addEventListener('load', () => { /* fresh page will broadcast again; listener already in place */ });
      });
      return ticket;
    } finally {
      cleanup();
      // Hand the shell's QR card back; 'oppo_verify_done' deliberately does not
      // match /captcha|identify/ so the projection stops yielding.
      a.stage = 'oppo_verify_done';
      page.__JND_UNIFIED_LOGIN?.notify?.();
    }
  }
  async function oppoCaptcha(a) {
    // Server demanded human verification (check code 101001). Show the
    // official slide widget and return captchaCode in the official wrapped
    // form: JSON {success, provider:'DINGXIANG', result: JSON{ret,ticket}}.
    active(a); a.stage = 'oppo_verify_prepare';
    page.__JND_UNIFIED_LOGIN?.notify?.();
    if (!page._dx?.Captcha) {
      await new Promise((resolve, reject) => {
        const tag = document.createElement('script');
        tag.src = OPPO_CAPTCHA_SDK; tag.crossOrigin = 'anonymous';
        tag.onload = resolve;
        tag.onerror = () => reject(failure('OPPO_CAPTCHA_SDK_UNAVAILABLE', 'oppo_captcha'));
        (document.head || document.documentElement).append(tag);
      });
    }
    assert(page._dx?.Captcha, 'OPPO_CAPTCHA_SDK_UNAVAILABLE', 'oppo_captcha');
    const overlay = document.createElement('div');
    overlay.style.cssText = 'position:fixed;inset:0;z-index:2147483647;background:#0008;display:flex;align-items:center;justify-content:center';
    const box = document.createElement('div');
    box.style.cssText = 'background:#fff;border-radius:12px;padding:20px;position:relative;width:320px;min-height:220px;box-sizing:border-box';
    const close = document.createElement('button');
    close.textContent = '×'; close.setAttribute('aria-label', '取消验证');
    close.style.cssText = 'position:absolute;right:6px;top:2px;border:0;background:none;font-size:20px;cursor:pointer;color:#666;z-index:2';
    const container = document.createElement('div');
    container.style.cssText = 'width:280px;margin:0 auto';
    box.append(close, container); overlay.append(box);
    document.body.append(overlay);
    try {
      const ticket = await new Promise((resolve, reject) => {
        const timer = setTimeout(() => reject(failure('OPPO_CAPTCHA_TIMEOUT', 'oppo_captcha')), 120000);
        const done = fn => v => { clearTimeout(timer); fn(v); };
        close.addEventListener('click', () => done(reject)(failure('OPPO_CAPTCHA_CANCELLED', 'oppo_captcha')));
        // Full official option set (uitb-dialog ve constructor): the libs
        // overrides keep sub-resource loads on the official captcha domain.
        const captcha = page._dx.Captcha(container, {appId: OPPO_CAPTCHA_APP, language: 'zh_CN', width: 280,
          isSaaS: false, apiServer: OPPO_CAPTCHA_ORIGIN,
          constIDServer: OPPO_CAPTCHA_ORIGIN + '/udid/c1',
          constID_js: OPPO_CAPTCHA_ORIGIN + '/dx-captcha/libs/const-id.js',
          ua_js: OPPO_CAPTCHA_ORIGIN + '/dx-captcha/libs/greenseer.js',
          publicPath: OPPO_CAPTCHA_ORIGIN + '/dx-captcha/',
          style: 'embed', constID_options: {iframeUrl: false}, de: null,
          voiceLanguage: 'cn', showVoice: false,
          success: done(resolve), fail() {/* 滑块内部允许重试,等待 success */}});
        if (captcha && typeof captcha.on === 'function') {
          captcha.on('loadFail', () => done(reject)(failure('OPPO_CAPTCHA_LOADFAIL', 'oppo_captcha')));
          captcha.on('ready', () => {
            console.info('[统一登录器]', JSON.stringify({stage: 'oppo_captcha', event: 'ready'}));
            requestAnimationFrame(() => requestAnimationFrame(() => {
              if (attempt !== a || a.stage !== 'oppo_verify_prepare' || !overlay.isConnected) return;
              a.stage = 'oppo_captcha';
              page.__JND_UNIFIED_LOGIN?.notify?.();
            }));
          });
        }
      });
      assert(ticket !== undefined && String(ticket).length <= 4096, 'OPPO_CAPTCHA_SCHEMA_CHANGED', 'oppo_captcha');
      return JSON.stringify({success: true, provider: 'DINGXIANG',
        result: JSON.stringify({ret: 0, ticket})});
    } finally {
      overlay.remove();
      a.stage = 'oppo_verify_done';
      page.__JND_UNIFIED_LOGIN?.notify?.();
    }
  }
  function oppoConfirmURL(qid) {
    return 'https://muc.heytap.com/account-auth/qrcode-login/index.html?isTranslucentBar=false' +
      '&interruptbackkey=false&nativeType=account://platform.usercenter.com/accountScanLogin' +
      '&intercept=true&src=usercenter-web&qid=' + qid;
  }
  async function prepareOppo(a) {
    const data = oppoData(await oppoEnvelope(a, 'oppo_qr', OPPO_ORIGIN + '/identity/v1/authn/scan-code/generate-qrcode',
      {appId: 'usercenter-web'}), 'oppo_qr');
    const {qid, qrcodeUrl} = fields(data, ['qid', 'qrcodeUrl'], 'oppo_qr');
    const image = await transport(a, qrcodeUrl, {oppo: true, binary: true, limit: 262144, stage: 'oppo_qr'});
    const bytes = new Uint8Array(image.response);
    // Official QR endpoint returns JPEG (checked 2026-09-21).
    assert(bytes.length >= 16 && bytes[0] === 255 && bytes[1] === 216 && bytes[2] === 255 &&
      bytes[bytes.length - 2] === 255 && bytes[bytes.length - 1] === 217, 'OPPO_QR_IMAGE_INVALID', 'oppo_qr');
    a.oppoQid = qid;
    a.image = URL.createObjectURL(new Blob([bytes], {type: 'image/jpeg'}));
    ui.screen.alt = 'OPPO 扫码登录'; ui.screen.src = a.image; ui.screen.hidden = false;
    ui.oppoLink.textContent = ui.oppoLink.href = oppoConfirmURL(qid);
    ui.oppoLink.hidden = false;
    a.stage = 'waiting_scan';
  }
  async function waitForOppo(a) {
    while (!a.oppoConfirmed) {
      active(a); a.stage = 'oppo_poll';
      const data = oppoData(await oppoEnvelope(a, 'oppo_poll', OPPO_ORIGIN + '/identity/v1/authn/scan-code/check-qrcode',
        {qid: a.oppoQid}), 'oppo_poll');
      const status = data.qrCodeStatus;
      if (status === 'CONFIRMED') {
        // Confirmation done. Captcha (2 min) and identify (5 min) only start now,
        // so the 180 s attempt budget from start() would expire mid-verification
        // and the expiry watcher would clear the attempt under the open widget.
        a.oppoConfirmed = true; a.expires = Date.now() + 600000; hideQR(a); return;
      }
      assert(status === 'INITIAL' || status === 'SCANNED',
        status === 'CANCELED_LOGIN' || status === 'CANCELED_AUTHORIZE' ? 'OPPO_QR_CANCELED' : 'OPPO_QR_STATUS_' + status, 'oppo_poll');
      a.stage = status === 'SCANNED' ? 'waiting_confirmation' : 'waiting_scan';
      await sleep(3000);
    }
  }
  async function exchangeOppo(a) {
    if (!a.oppo && !a.oppoAccount && !a.oppoCode && !a.oppoConfirmed) {
      if (!a.oppoQid) await prepareOppo(a);
      await waitForOppo(a);
    }
    if (a.oppoConfirmed && !a.oppoCode) {
      // Web-side chain, official scan-login page flow (index-8a1f3023.js): the
      // confirmed qid is the accountId. Official clients always send the BSP
      // risk header on check (useSignHeaderInterceptor); vendored bspWwas
      // computes it with this browser's genuine fingerprint.
      let checkValue = await oppoEnvelope(a, 'oppo_check', OPPO_ORIGIN + '/identity/v1/authn/check',
        {accountId: a.oppoQid, sceneId: OPPO_SCENE, fromRegisterPage: false, deviceToken: '{}'},
        {'X-Validation-Method': 'scan'}, true);
      if (checkValue?.code === 101001) {
        // Official retry: solve the human-verification widget, then resubmit
        // check with captchaCode/captchaAppId (use-validate-a4d83ab4.js).
        const captchaCode = await oppoCaptcha(a);
        checkValue = await oppoEnvelope(a, 'oppo_check', OPPO_ORIGIN + '/identity/v1/authn/check',
          {accountId: a.oppoQid, sceneId: OPPO_SCENE, fromRegisterPage: false, deviceToken: '{}',
            captchaCode, captchaAppId: OPPO_CAPTCHA_APP},
          {'X-Validation-Method': 'scan'}, true);
      }
      const check = oppoData(checkValue, 'oppo_check');
      const {processToken} = fields(check, ['processToken'], 'oppo_check');
      const validate = oppoData(await oppoEnvelope(a, 'oppo_validate', OPPO_ORIGIN + '/identity/v1/authn/validate',
        {processToken, validateParam: {}}, {'X-Validation-Method': 'scan'}), 'oppo_validate');
      // Secondary verification: engine iframe when the server asks; otherwise
      // validate carries the ticket directly.
      let ticket = typeof validate.ticket === 'string' && validate.ticket ? validate.ticket : '';
      if (!ticket) {
        assert(validate.verificationUrl, 'OPPO_VALIDATE_SCHEMA_CHANGED', 'oppo_validate');
        ticket = await oppoIdentify(a, processToken);
      }
      const judge = oppoData(await oppoEnvelope(a, 'oppo_judge', OPPO_ORIGIN + '/completion/v1/redirect-judge',
        {processToken, ticket, reRegister: false}), 'oppo_judge');
      assert(!judge.completionUrl, 'OPPO_COMPLETION_REQUIRED', 'oppo_judge');
      const login = oppoData(await oppoEnvelope(a, 'oppo_login', OPPO_ORIGIN + '/identity/web/v1/authn/login',
        {processToken, ticket, callback: OPPO_CALLBACK, codeChallenge: ''}), 'oppo_login');
      console.info('[统一登录器]', JSON.stringify({stage: 'oppo_login_schema', fields: Object.keys(login)}));
      let code = '';
      for (const value of Object.values(login)) {
        const match = typeof value === 'string' && /[?&]code=([^&]+)/.exec(value);
        if (match) { code = match[1]; break; }
      }
      if (!code && typeof login.code === 'string') code = login.code;
      assert(code && code.length <= 4096, 'OPPO_LOGIN_SCHEMA_CHANGED', 'oppo_login');
      a.oppoCode = code; a.oppoConfirmed = false; delete a.oppoQid;
    }
    if (a.oppoCode && !a.oppoAccount && !a.oppo) {
      a.oppoAccount = await exchangeOppoToken(a);
      delete a.oppoCode;
    }
    if (!a.oppo) {
      a.oppo = await exchangeOppoGameAccount(a);
      delete a.oppoAccount;
    }
    if (!a.grant) {
      const grant = await exchangeOppoGrant(a);
      assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'sgs_grant');
      a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000;
      remember(a);
    }
    return a.grant;
  }
  function oppoSDKHeaders(url, timestamp = Date.now()) {
    const t = String(timestamp);
    const javaEncode = v => [...String(v)].map(ch => /[A-Za-z0-9.*_-]/.test(ch) ? ch :
      ch === ' ' ? '+' : '%' + ch.charCodeAt(0).toString(16).toUpperCase().padStart(2, '0')).join('');
    const ua = javaEncode('OPPO/PGFM10/33/android/V13.1.0/6100206/1001/0');
    const ocs = javaEncode('OPPO/PGFM10/33/android/V13.1.0/6100206/1001/0/ColorOS/0');
    const id = '11#';
    const parsed = new URL(url);
    const path = parsed.pathname, query = decodeURIComponent(parsed.search.slice(1));
    let material = OPPO_SDK_OAK + OPPO_SDK_SALT + ocs + t + id + path + query;
    material += String(material.length) + OPPO_SDK_LONGSALT;
    return {'Content-Type': 'application/json; charset=UTF-8', 'Accept': 'application/json',
      'User-Agent': ua, 't': t, 'id': id, 'ocs': ocs, 'oak': OPPO_SDK_OAK, 'pid': '1001',
      'sdkversion': '6100206', 'sign': md5(material)};
  }
  async function exchangeOppoToken(a) {
    // WebLoginCode2TokenRequest (official SDK service bb class): POST JSON
    // OutLoginReq to isdk.heytapmobi.com/gamesdk/outUser/findTokenByCode.
    // The gateway verifies an MD5 sign header over
    // oak+salt+ocs+t+id+path+query+length+longSalt (c/c.d, 2026-09-22);
    // device fields are fixed browser-side values, consistent with the sign.
    a.stage = 'oppo_token';
    const body = {code: a.oppoCode, launchId: '', requestId: random(), androidId: '',
      appPackage: 'com.sgs10th.nearme.gamecenter', appVersion: '1.0.344', brand: 'OPPO',
      deviceModel: 'PGFM10', deviceName: '', hardwareType: 'web', osVersion: '33', sdkVersion: '6100206'};
    const path = '/gamesdk/v2/outUser/findTokenByCode';
    const headers = oppoSDKHeaders('https://isdk.heytapmobi.com' + path);
    const response = await transport(a, 'https://isdk.heytapmobi.com' + path,
      {oppo: true, body, stage: 'oppo_token', limit: 262144, headers});
    let value;
    try { value = JSON.parse(response.responseText); } catch (_) { throw failure('INVALID_JSON', 'oppo_token'); }
    assert(value && typeof value === 'object', 'RESPONSE_SCHEMA_CHANGED', 'oppo_token');
    const data = value.data && typeof value.data === 'object' ? value.data : value;
    console.info('[统一登录器]', JSON.stringify({stage: 'oppo_token_schema', code: value.code,
      // Value shapes only (lengths), never contents — hunting for an ssoid carrier.
      shapes: Object.fromEntries(Object.entries(data).map(([k, v]) => [k, typeof v === 'string' ? v.length : typeof v]))}));
    const token = typeof data.token === 'string' && data.token || typeof data.primaryToken === 'string' && data.primaryToken;
    assert(token && token.length <= 4096, 'OPPO_REJECTED_' +
      (String(value.code).replace(/[^A-Za-z0-9_-]/g, '').toUpperCase().slice(0, 40) || 'UNKNOWN'), 'oppo_token');
    return {accountToken: token};
  }
  function oppoGameCredentials(value) {
    const stage = 'oppo_game_account';
    assert(value && String(value.code) === '200', 'OPPO_GAME_ACCOUNT_REJECTED', stage);
    console.info('[统一登录器]', JSON.stringify({version: VERSION, stage: 'oppo_game_account_shape', gameAccounts: Array.isArray(value?.gameAccounts) ? value.gameAccounts.length : null,
      fields: Array.isArray(value?.gameAccounts) && value.gameAccounts[0] ? Object.keys(value.gameAccounts[0]).sort() : null}));
    assert(Array.isArray(value.gameAccounts) && value.gameAccounts.length === 1,
      'OPPO_GAME_ACCOUNT_SELECTION_REQUIRED', stage);
    const game = value.gameAccounts[0];
    assert(game && game.pkgName === 'com.sgs10th.nearme.gamecenter', 'OPPO_GAME_PACKAGE_MISMATCH', stage);
    const parent = fields(value.userDto, ['userId'], stage).userId;
    assert(game.userId === parent, 'OPPO_GAME_ACCOUNT_OWNER_MISMATCH', stage);
    // Only the single, owned account path is supported. Preserve explicit
    // server confirmation requirements; do not select a shared account.
    assert(game.accountSharingTag === 0 && !game.accountSharingId && !value.accountSharingId &&
      game.needFaceScan === false && game.needLoginPop === false &&
      !game.accountIsProtected && !game.tradeLimit,
      'OPPO_GAME_ACCOUNT_CONFIRMATION_REQUIRED', stage);
    const ssoid = fields(game, ['id'], stage).id;
    const token = fields(value, ['ticket'], stage).ticket;
    assert(ssoid.length <= 4096 && token.length <= 4096, 'OPPO_GAME_ACCOUNT_SCHEMA_CHANGED', stage);
    return {credentialType: 'game-ticket', token, ssoid,
      accountName: typeof game.accountName === 'string' ? game.accountName.slice(0, 128) : ''};
  }
  async function exchangeOppoGameAccount(a) {
    a.stage = 'oppo_game_account';
    const token = fields(a.oppoAccount, ['accountToken'], a.stage).accountToken;
    assert(token.length <= 4096, 'OPPO_ACCOUNT_TOKEN_INVALID', a.stage);
    // URI.getQuery() in the SDK signs decoded percent escapes, retaining '+'.
    const url = 'https://isdk.heytapmobi.com/gamesdk/v2/user/login?adId=&pkgName=' +
      'com.sgs10th.nearme.gamecenter&token=' + encodeURIComponent(token);
    const response = await transport(a, url, {oppo: true, stage: a.stage,
      limit: 262144, headers: oppoSDKHeaders(url)});
    let value;
    try { value = JSON.parse(response.responseText); } catch (_) { throw failure('INVALID_JSON', a.stage); }
    const credentials = oppoGameCredentials(value);
    console.info('[统一登录器]', {stage: a.stage, code: 200, accountCount: 1});
    return credentials;
  }
  async function exchangeOppoGrant(a) {
    // Same anysdk v1/login contract as the verified WeGame route, with the OPPO
    // native APK's own constants (manifest 1.0.344: appid 485, package_id 78,
    // group 205; ThirdLoginMessage pid 10030). Grant endpoint name follows the
    // wegame/bilibili pattern and is marked for runtime verification.
    assert(a.oppo?.credentialType === 'game-ticket' && a.oppo.token && a.oppo.ssoid,
      'OPPO_TOKEN_SCHEMA_CHANGED', 'sgs_session');
    const data = {thirdparty: 'oppo', pid: '10030', gid: '485', uid: a.oppo.ssoid,
      username: a.oppo.accountName || '', session: a.oppo.token,
      thirdAdult: '0', thirdRealNameStatus: '0', thirdAge: '0'};
    const r = success(await json(a, 'sgs_session', 'https://anysdk.dobest.cn/v1/login', {
      appid: CONFIG.TD_SDK_APP_ID, channel: '', package_id: '78', platform_id: '10030', platform_name: 'oppo',
      base: {group_id: '205', device_id: a.device, version_code: '344', version_name: '1.0.344',
        device_mobile: '', device_network: '', device_os: 'android', device_os_version: '', device_pixel: '', device_type: '1', device_version_code: ''},
      ext: JSON.stringify({session_type: 'st_dummy'}), data
    }), 'sgs_session');
    let payload = r.data;
    if (typeof payload === 'string') {
      try { payload = JSON.parse(payload); } catch (_) { throw failure('RESPONSE_SCHEMA_CHANGED', 'sgs_session'); }
    }
    a.session = fields(payload, ['session'], 'sgs_session').session;
    a.stage = 'sgs_grant';
    const g = success(await json(a, 'sgs_grant', queryURL('https://10th-sdk-login.sanguosha.com/oppo/app/login', {
      ticket: a.session, is_adult: '1' // Official SDK default for the verified WeGame route; OPPO path pending runtime QA.
    })), 'sgs_grant');
    console.info('[统一登录器]', JSON.stringify({stage: 'oppo_grant_schema', fields: Object.keys(g.data || {}), channel: g.data?.channel_id}));
    return validateGrant(g.data);
  }

