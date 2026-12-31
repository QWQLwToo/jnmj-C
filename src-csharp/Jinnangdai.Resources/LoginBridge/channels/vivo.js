  const vivoCipher = (() => {
    const WEB_MODULUS = "805db57ee970019b3797aaeef0cd9f2cf0cef58e3ed33385d036e5cfb9ce9ab19818322970fc1e80d60bbe942b705ab66237c2cd517e9f5c5dfa4f21898c5dc20829f68881f5408de0c2ebfaa3995ed58ac412434003a7df0fadbb44b01b02ac38d23e0831ad179979c9f8c0ba74d8c0b76e7376aa6633e6a365176c6746aab19bc4f4b9958dff919ca471efa2fadc4eeef61f25ebc763283979a3867e98cdf3febae8beb49aff97a6a776ef673755c6e36d85b96490a58e16671d1f9c3de0329fa3f97a771bd1a7d0868cb3d0b9c046244fe750bd36fe1abc6fd16c6803da8e1ab1b6845c9eb33e00f1444e1edf8124846338e97726989790480e782d2278dd";
    const UNION_MODULUS = "9bb31499728ff7e06b31a2e46cc48d8f2499a36b7aca03c6179f8208135ea0ade4e424b571d4bebbe2a14a9c4fca57e8e1a4b7b498aa990b45e9f4f83ebcdc13e7676629e6c5c861de3de36a2de08a63053c9abace3ece76d92cd38517ba9dba1d8ccb29b896020541ae6f419a6d2bc72516dc583051822db04028770ed704494236a652268e496d55bc274ac9e9acfe901840df9b15804bdfb15b8553d451abe76f8153d53560102cc40a2ab924bb7064af70f13751e3b9b5177b057208b3246cd2e9ee41a4bb408bd77868c9b4d0b13320905d4cc656af0748e725bcaafe6c0d593891f138e929a45cb0feee475eadf7b70a60bdaed7fba6117592d1dbbbb9";
    const utf8 = text => new TextEncoder().encode(text);
    const text = bytes => new TextDecoder('utf-8', {fatal:true}).decode(bytes);
    const hex = bytes => Array.from(bytes, value => value.toString(16).padStart(2,'0')).join('');
    const unhex = value => {
      if (!/^(?:[a-f\d]{2})+$/i.test(value)) throw failure('VIVO_CIPHER_INVALID', 'vivo_crypto');
      return Uint8Array.from(value.match(/../g), byte => parseInt(byte,16));
    };
    const concat = (...parts) => {
      const out = new Uint8Array(parts.reduce((n,part)=>n+part.length,0));
      let pos=0;for(const part of parts){out.set(part,pos);pos+=part.length;}return out;
    };
    const randomKey = () => utf8(hex(crypto.getRandomValues(new Uint8Array(8))));
    function rsa(plain, modulus) {
      const size=modulus.length/2;
      if(plain.length>size-11) throw failure('VIVO_CIPHER_INVALID', 'vivo_crypto');
      const block=new Uint8Array(size);block[1]=2;
      const padding=crypto.getRandomValues(new Uint8Array(size-plain.length-3));
      for(let i=0;i<padding.length;i++)while(padding[i]===0)padding[i]=crypto.getRandomValues(new Uint8Array(1))[0];
      block.set(padding,2);block.set(plain,size-plain.length);
      const n=BigInt('0x'+modulus);let value=BigInt('0x'+hex(block)),exponent=65537n,result=1n;
      while(exponent){if(exponent&1n)result=result*value%n;value=value*value%n;exponent>>=1n;}
      return unhex(result.toString(16).padStart(size*2,'0'));
    }
    async function aes(key,iv,plain,decrypt=false) {
      const imported=await crypto.subtle.importKey('raw',key,'AES-CBC',false,[decrypt?'decrypt':'encrypt']);
      return new Uint8Array(await crypto.subtle[decrypt?'decrypt':'encrypt']({name:'AES-CBC',iv},imported,plain));
    }
    async function webEnvelope(fields) {
      const key=randomKey(),iv=utf8('16-Bytes--String');
      const plain=Object.entries(fields).map(([name,value])=>encodeURIComponent(name)+'='+encodeURIComponent(String(value))).join('&');
      const body={encData:hex(await aes(key,iv,utf8(plain))),encKey:btoa(String.fromCharCode(...rsa(key,WEB_MODULUS))),encVer:'1_1_2'};
      return {body,decode:async raw=>JSON.parse(raw.startsWith('enc:')?text(await aes(key,iv,unhex(raw.slice(4)),true)):raw)};
    }
    function crc32(bytes){let value=-1;for(const byte of bytes){value^=byte;for(let bit=0;bit<8;bit++)value=value>>>1^((value&1)?0xedb88320:0);}return(value^-1)>>>0;}
    function u16(value){return new Uint8Array([value>>>8,value&255]);}
    function u32(value){return new Uint8Array([value>>>24,value>>>16&255,value>>>8&255,value&255]);}
    function unionCipher(){
      const key=randomKey(),iv=randomKey();
      // Official MaodunCipher v1 request: protocol 0x20, magic 0xcb, key v1,
      // RSA PKCS#1 v1.5, plugin namespace, AES-CBC, CRC32 of the envelope header.
      const wrapped=rsa(key,UNION_MODULUS);
      const body=concat(u16(32),u16(203),u16(1),new Uint8Array([65,18]),utf8('com.vivo.sdkplugin'),iv,u16(wrapped.length),wrapped);
      const header=concat(u16(body.length+10),new Uint8Array(4),u32(crc32(body)),body);
      return {
        async encrypt(plain){const result=concat(header,await aes(key,iv,utf8(plain)));return btoa(String.fromCharCode(...result)).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');},
        async decrypt(raw){
          if(typeof raw!=='string'||raw.length>524288||!/^[A-Za-z\d_+\/-]+={0,2}$/.test(raw))throw failure('VIVO_CIPHER_INVALID', 'vivo_crypto');
          const data=Uint8Array.from(atob(raw.replace(/-/g,'+').replace(/_/g,'/')),c=>c.charCodeAt(0));
          if(data.length<54)throw failure('VIVO_CIPHER_INVALID', 'vivo_crypto');
          const view=new DataView(data.buffer),headerLength=view.getUint16(0),lengthOffset=data[17]+34;
          if(lengthOffset+2>data.length)throw failure('VIVO_CIPHER_INVALID', 'vivo_crypto');
          const payloadOffset=lengthOffset+2+view.getUint16(lengthOffset);
          if(view.getUint16(12)!==203||headerLength!==payloadOffset||payloadOffset>=data.length||(data.length-payloadOffset)%16)throw failure('VIVO_CIPHER_INVALID', 'vivo_crypto');
          return text(await aes(key,iv,data.slice(payloadOffset),true));
        }
      };
    }
    return {webEnvelope, unionCipher};
  })();
  function vivoURL(raw, stage) {
    const u = parseURL(raw, VIVO_HOSTS, stage);
    const paths = u.hostname === 'passport.vivo.com.cn' ?
      ['/pass/QRCode/login/generateQRCode', '/pass/QRCode/login/checkQRCodeState',
        '/pass/QRCode/login/checkUserConfirm', '/v3/web/login/authorize'] :
      ['/game-subaccount-login/', '/h5/union/get', '/h5/union/use', '/h5/account/realName'];
    assert(paths.includes(u.pathname) && !u.hash, 'ENDPOINT_DENIED', stage);
    return u;
  }
  async function vivoRequest(a, stage, raw, body) {
    const r = await isolatedRequest(a, vivoURL(raw, stage).href, false, {stage, body});
    active(a); return r;
  }
  async function vivoWeb(a, name, values) {
    const stage = 'vivo_qr', timeStamp = Date.now();
    const envelope = await vivoCipher.webEnvelope({...values, countryCode: 'CN', deviceType: 'pc', timeStamp,
      nounce: md5(String(timeStamp) + Math.floor(Math.random() * 1000)), locale: 'zh_CN', authcookie: 1, e: 3, msminv: '26060500'});
    active(a);
    const r = await vivoRequest(a, stage, 'https://passport.vivo.com.cn/pass/QRCode/login/' + name, envelope.body);
    assert(r.status === 200, 'OFFICIAL_REDIRECT_REQUIRED', stage);
    let value;
    try { value = await envelope.decode(r.responseText); }
    catch (_) { throw failure('VIVO_CIPHER_INVALID', stage); }
    active(a);
    assert(value && Number.isInteger(value.code), 'RESPONSE_SCHEMA_CHANGED', stage);
    return value;
  }
  async function prepareVivo(a) {
    let scanCodeNum = a.vivoQR;
    if (!scanCodeNum) {
      const r = success(await vivoWeb(a, 'generateQRCode', {QRCodeScene: 'pcLogin'}), 'vivo_qr');
      scanCodeNum = fields(r.data, ['scanCodeNum'], 'vivo_qr').scanCodeNum;
    }
    assert(/^VIVO_ACCOUNT:[A-Za-z\d+/_-]+={0,2}$/.test(scanCodeNum) && scanCodeNum.length <= 2048,
      'VIVO_QR_INVALID', 'vivo_qr');
    const matrix = encodeBiliQR(scanCodeNum, {ecc: 'M'});
    assert(matrix, 'VIVO_QR_ENCODING_FAILED', 'vivo_qr');
    const size = matrix.size + 8, rects = [];
    for (let y = 0; y < matrix.size; y++) for (let x = 0; x < matrix.size; x++) {
      if (matrix.modules[y][x]) rects.push(`<rect x="${x + 4}" y="${y + 4}" width="1" height="1"/>`);
    }
    hideQR(a); a.vivoQR = scanCodeNum;
    a.image = URL.createObjectURL(new Blob([
      `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size} ${size}" width="280" height="280" shape-rendering="crispEdges"><rect width="100%" height="100%" fill="white"/><g fill="black">${rects.join('')}</g></svg>`
    ], {type: 'image/svg+xml'}));
    ui.screen.alt = 'vivo 扫码登录'; ui.screen.src = a.image; ui.screen.hidden = false;
  }
  async function waitForVivo(a) {
    while (!a.vivoConfirmed) {
      active(a);
      const r = await vivoWeb(a, a.vivoScanned ? 'checkUserConfirm' : 'checkQRCodeState',
        {scanCodeNum: a.vivoQR, ...(a.vivoScanned ? {rememberMe: false, clientId: '67'} : {})});
      if (r.code === 15015 || r.code === 15021) { await sleep(2000); continue; }
      if (r.code === 15016 || r.code === 15022) {
        delete a.vivoQR; delete a.vivoScanned; a.cookies.clear(); hideQR(a);
        throw failure(r.code === 15016 ? 'QR_EXPIRED' : 'LOGIN_CANCELLED', 'vivo_qr');
      }
      success(r, 'vivo_qr');
      const {openid} = fields(r.data, ['openid'], 'vivo_qr');
      if (!a.vivoScanned) a.vivoScanned = openid;
      else {
        assert(openid === a.vivoScanned, 'ACCOUNT_MISMATCH', 'vivo_qr');
        const authCookie = a.cookies.forURL('https://passport.vivo.com.cn/').some(c =>
          c.name === 'vivo_account_cookie_iqoo_authtoken' && !!c.value);
        console.info('[统一登录器]', JSON.stringify({stage: 'vivo_cookie_capability', available: authCookie,
          source: 'GM_xmlhttpRequest.responseHeaders', reason: authCookie ? 'AUTH_COOKIE_CAPTURED' : 'AUTH_COOKIE_NOT_EXPOSED'}));
        a.vivoConfirmed = true; a.vivoIdentity = openid;
        delete a.vivoQR; delete a.vivoScanned; hideQR(a);
      }
    }
  }
  async function authorizeVivo(a) {
    const target = 'https://joint.vivo.com.cn/game-subaccount-login/?from=login';
    let url = 'https://passport.vivo.com.cn/v3/web/login/authorize?' +
      new URLSearchParams({client_id: '67', redirect_uri: target});
    for (let hop = 0; hop < 6; hop++) {
      const u = vivoURL(url, 'vivo_authorize');
      const authorization = u.hostname === 'passport.vivo.com.cn' && u.pathname === '/v3/web/login/authorize';
      assert(authorization ? u.searchParams.getAll('client_id').length === 1 &&
        u.searchParams.get('client_id') === '67' && u.searchParams.getAll('redirect_uri').length === 1 &&
        u.searchParams.get('redirect_uri') === target :
        u.hostname === 'joint.vivo.com.cn' && u.pathname === '/game-subaccount-login/' &&
        u.searchParams.getAll('from').length === 1 && u.searchParams.get('from') === 'login' &&
        [...u.searchParams.keys()].every(key => key === 'from' || key === 'openid') &&
        (!u.searchParams.has('openid') || (u.searchParams.getAll('openid').length === 1 &&
          u.searchParams.get('openid') === a.vivoIdentity)),
      'ENDPOINT_DENIED', 'vivo_authorize');
      const r = await vivoRequest(a, 'vivo_authorize', url);
      if (r.status >= 300) {
        const next = responseHeader(r.responseHeaders, 'location');
        assert(next, 'REDIRECT_TRANSPORT_UNAVAILABLE', 'vivo_authorize');
        const destination = new URL(next, url);
        console.info('[统一登录器]', JSON.stringify({stage: 'vivo_authorize_route', status: r.status,
          host: VIVO_HOSTS.has(destination.hostname) ? destination.hostname : 'FOREIGN_HOST',
          path: ['/', '/v3/web/login/authorize', '/game-subaccount-login/'].includes(destination.pathname) ? destination.pathname : 'OTHER_PATH',
          hashPresent: !!destination.hash, accountParameterPresent: destination.searchParams.has('openid')}));
        url = vivoURL(destination.href, 'vivo_authorize').href;
      } else {
        assert(r.status === 200 && u.hostname === 'joint.vivo.com.cn', 'VIVO_AUTHORIZATION_REQUIRED', 'vivo_authorize');
        a.vivoAuthorized = true; return;
      }
    }
    throw failure('REDIRECT_LIMIT', 'vivo_authorize');
  }
  async function vivoUnion(a, path, values, post = false, encrypted = true) {
    const cipher = vivoCipher.unionCipher();
    const params = encrypted ? {jvq_param: await cipher.encrypt(new URLSearchParams(values).toString())} : values;
    const url = 'https://joint.vivo.com.cn' + path;
    const r = await vivoRequest(a, 'vivo_account', post ? url : url + '?' + new URLSearchParams(params), post ? params : undefined);
    assert(r.status === 200, 'VIVO_AUTHORIZATION_REQUIRED', 'vivo_account');
    let value;
    try { value = JSON.parse(r.responseText); }
    catch (_) {
      try { value = JSON.parse(await cipher.decrypt(r.responseText)); }
      catch (_) { throw failure('VIVO_CIPHER_INVALID', 'vivo_account'); }
    }
    active(a); return success(value, 'vivo_account');
  }
  function vivoAccountChoice(value, realName) {
    const stage = 'vivo_account';
    assert(realName.data?.accountRealName === true, 'VIVO_REAL_NAME_REQUIRED', stage);
    assert(!value.extraData?.minor && !value.extraData?.forceNative, 'VIVO_NATIVE_CONFIRMATION_REQUIRED', stage);
    const accounts = value.data?.subAccounts;
    // 多账号诊断（作者 10-21 vivo 玩家反馈）：只记个数、标记与字段名，不记任何账号标识
    console.info('[统一登录器]', JSON.stringify({version: VERSION, stage: 'vivo_account_shape', realName: realName.data?.accountRealName === true,
      minor: Boolean(value.extraData?.minor), forceNative: Boolean(value.extraData?.forceNative), subAccounts: Array.isArray(accounts) ? accounts.length : null,
      lastLogin: Array.isArray(accounts) ? accounts.map(x => x?.lastLogin === true) : null, frozen: Array.isArray(accounts) ? accounts.map(x => Boolean(x?.frozenFlag)) : null,
      fields: Array.isArray(accounts) && accounts[0] ? Object.keys(accounts[0]).sort() : null, dataKeys: Object.keys(value.data || {}).sort(), extraKeys: Object.keys(value.extraData || {}).sort()}));
    assert(Array.isArray(accounts), 'RESPONSE_SCHEMA_CHANGED', stage);
    const previous = accounts.filter(account => account?.lastLogin === true);
    assert(previous.length === 1, 'VIVO_ACCOUNT_SELECTION_REQUIRED', stage);
    assert(!previous[0].frozenFlag, 'VIVO_ACCOUNT_UNAVAILABLE', stage);
    return fields(previous[0], ['subOpenId'], stage).subOpenId;
  }
  async function exchangeVivo(a) {
    if (!a.vivo) {
      if (!a.vivoConfirmed) {
        if (!a.vivoQR || !a.image) await prepareVivo(a);
        await waitForVivo(a);
      }
      if (!a.vivoAuthorized) await authorizeVivo(a);
      const values = {gamePackage: VIVO_PACKAGE};
      const account = await vivoUnion(a, '/h5/union/get', values);
      const realName = await vivoUnion(a, '/h5/account/realName', values, false, false);
      const uid = vivoAccountChoice(account, realName);
      const used = await vivoUnion(a, '/h5/union/use', {...values, subOpenId: uid,
        ...(account.extraInfo ? {extraInfo: account.extraInfo} : {})}, true);
      assert(!used.extraData?.minor && !used.extraData?.forceNative && !used.noticeData?.content && used.vipRecall !== 1,
        'VIVO_NATIVE_CONFIRMATION_REQUIRED', 'vivo_account');
      assert(typeof used.data === 'string' && used.data.length > 0 && used.data.length <= 4096,
        'RESPONSE_SCHEMA_CHANGED', 'vivo_account');
      a.vivo = {uid, session: used.data, username: String(account.data.nickName || '')};
      a.cookies.clear(); delete a.vivoConfirmed; delete a.vivoAuthorized; delete a.vivoIdentity;
    }
    if (!a.session) {
      const r = success(await json(a, 'sgs_session', 'https://anysdk.dobest.cn/v1/login', {
        appid: '485', channel: '', package_id: '128', platform_id: '10031', platform_name: 'vivo',
        base: {group_id: '0', device_id: a.device, version_code: '343', version_name: '1.0.343',
          device_mobile: '', device_network: '', device_os: 'android', device_os_version: '', device_pixel: '', device_type: '1', device_version_code: ''},
        ext: JSON.stringify({session_type: 'st_dummy'}),
        data: {thirdparty: 'vivo', pid: '10031', gid: '485', uid: a.vivo.uid, username: a.vivo.username,
          session: a.vivo.session, thirdAdult: '0', thirdRealNameStatus: '1', thirdAge: '0'}
      }), 'sgs_session');
      let data = r.data;
      if (typeof data === 'string') {
        try { data = JSON.parse(data); } catch (_) { throw failure('RESPONSE_SCHEMA_CHANGED', 'sgs_session'); }
      }
      a.session = fields(data, ['session'], 'sgs_session').session;
    }
    if (!a.grant) {
      const r = success(await json(a, 'sgs_grant', queryURL('https://10th-sdk-login.sanguosha.com/vivo/app/login',
        {ticket: a.session, is_adult: '1'})), 'sgs_grant');
      const grant = validateGrant(r.data);
      assert(!a.account || a.account === grant.account, 'ACCOUNT_MISMATCH', 'sgs_grant');
      a.account = grant.account; a.grant = grant; a.grantExpires = Date.now() + 90000;
      remember(a);
    }
    return a.grant;
  }

  // Huawei Account web SDK, 2026-10-03: webLogin/portal/index-entry-legacy.js
  // SHA-256 23a45a3e786ef0e30f3d7d6fbf1959b0de94bd72ca4bcf0e77734f59ded4d250.
  // QR -> CAS -> AppAuth PKCE -> AnySDK -> SGS verified with the owned account.
  // Chrome/Tampermonkey QR confirmation and main-site hall entry verified on 2026-10-03.
