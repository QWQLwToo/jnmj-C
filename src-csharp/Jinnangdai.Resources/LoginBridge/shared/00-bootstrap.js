// ==UserScript==
// @name         统一登录器
// @namespace    jinnangdai.wegame.standalone
// @version      1.0.11
// @match        https://web.sanguosha.com/login/index.html*
// @match        https://web.sanguosha.com/10/pc/index.php*
// @match        https://web.sanguosha.com/10/pc/bilibiliWD_index.php*
// @match        https://web.sanguosha.com/login/x/index*
// @run-at       document-start
// @noframes
// @grant        GM_xmlhttpRequest
// @grant        unsafeWindow
// @grant        GM_getValue
// @grant        GM_setValue
// @grant        GM_deleteValue
// @connect      openmobile.qq.com
// @connect      xui.ptlogin2.qq.com
// @connect      ssl.ptlogin2.qq.com
// @connect      ptlogin2.qq.com
// @connect      graph.qq.com
// @connect      open.weixin.qq.com
// @connect      long.open.weixin.qq.com
// @connect      imgcache.qq.com
// @connect      m.wegame.com.cn
// @connect      anysdk.dobest.cn
// @connect      10th-sdk-login.sanguosha.com
// @connect      web-login-api.sanguosha.com
// @connect      wpg-api.biligame.com
// @connect      10th-ly-login.sanguosha.com
// @connect      api.steampowered.com
// @connect      login.steampowered.com
// @connect      steamcommunity.com
// @connect      id-cn.heytap.com
// @connect      id.heytap.com
// @connect      client-uc.heytapmobi.com
// @connect      isdk.heytapmobi.com
// @connect      account.xiaomi.com
// @connect      sgp.account.xiaomi.com
// @connect      sgp.lp.account.xiaomi.com
// @connect      account.migc.g.mi.com
// @connect      passport.vivo.com.cn
// @connect      joint.vivo.com.cn
// @connect      oauth-login-drcn.platform.dbankcloud.com
// @connect      oauth-login1.cloud.huawei.com
// @connect      oauth-login.cloud.huawei.com
// @connect      id1.cloud.huawei.com
// @connect      hnoauth-login.cloud.hihonor.com
// @connect      hnid-drcn.platform.hihonorcloud.com
// @connect      hnid-drcn.cloud.hihonor.com
// @connect      hnid.cloud.hihonor.com
// @connect      gamecenter-api-drcn.hispace.hihonorcloud.com
// ==/UserScript==

/*
 * QQ protocol: SGS WeGame Android 1.0.314, SHA-256
 * bd4b385fb37ae2fa85191df755ad75a5e037a722f0ce74a4fc2f6672f8d3675b.
 * Configuration below is application metadata shipped in that official client,
 * not a user's password or session. No emulator, daemon, remote script or eval.
 * Browser transport is GM XHR (not fetch): response cookies and finalUrl matter.
 * OPPO channel: BSP risk signature runs from a vendored official copy
 * (bspWwas.js, 2026-09-21); the DingXiang human-verification widget is loaded
 * live from the official captcha domain only when the server demands it
 * (author-approved exception, 2026-09-22 — a frozen fork would go stale).
 * Remembered channel authorization uses this script's private GM storage, one
 * account; token lifetime and renewal follow the official SDK response.
 * Logout deletes it. QQ cookies are memory-only.
 * Lifecycle audit log (unified.lifecycle.v1, bounded) records what was saved,
 * restored, entered and forgotten, with timestamps; never token values.
 * Each refresh validates it with the official services; game grants are one-use.
 * The Python implementation completed real game login; this port needs its own
 * Tampermonkey / Windows end-to-end validation, not just protocol unit tests.
 */
(() => {
  'use strict';
  const VERSION = '1.0.11';
  const ORIGIN = 'https://web.sanguosha.com';
  const SESSION_KEY = 'wegame.qq.session.v1';
  const HANDOFF_KEY = 'wegame.qq.handoff.v1';
  const TAB_KEY = 'wegame.qq.tab.v1';
  const TAB_RESTORE_KEY = 'wegame.qq.tab.restore';
  const STEAM_PENDING_KEY = 'unified.steam.pending.v1';
  const STEAM_APP = '6730F3F4';
  const STEAM_HOSTS = new Set(['api.steampowered.com', 'login.steampowered.com', 'steamcommunity.com']);
  const XIAOMI_OAUTH_APP = '2882303761517516898';
  const XIAOMI_GAME_APP = '2882303761520011303';
  const XIAOMI_CALLBACK = 'http://game.xiaomi.com/oauthcallback/mioauth';
  const XIAOMI_CHANNEL = 320052;
  const HONOR_CHANNEL = 320463;
  const HONOR_APP = '104459689';
  const HONOR_AUTH = 'https://hnoauth-login.cloud.hihonor.com';
  const HONOR_QR = 'https://hnid-drcn.cloud.hihonor.com';
  const HONOR_ACCOUNT = 'https://hnid-drcn.platform.hihonorcloud.com';
  const HONOR_GAME = 'https://gamecenter-api-drcn.hispace.hihonorcloud.com';
  const HONOR_HOSTS = new Set(['hnoauth-login.cloud.hihonor.com', 'hnid-drcn.cloud.hihonor.com',
    'hnid-drcn.platform.hihonorcloud.com', 'gamecenter-api-drcn.hispace.hihonorcloud.com']);
  const HUAWEI_CHANNEL = 320459;
  const HUAWEI_APP = '111830943';
  const HUAWEI_AUTH = 'https://oauth-login-drcn.platform.dbankcloud.com';
  const HUAWEI_CALLBACK = 'com.huawei.apps.111830943:/oauth2redirect';
  const HUAWEI_HOSTS = new Set(['oauth-login-drcn.platform.dbankcloud.com', 'oauth-login1.cloud.huawei.com',
    'oauth-login.cloud.huawei.com', 'id1.cloud.huawei.com']);
  const VIVO_CHANNEL = 320056;
  const VIVO_PACKAGE = 'com.yoka.sgstenth.vivo';
  const VIVO_HOSTS = new Set(['passport.vivo.com.cn', 'joint.vivo.com.cn']);
  const PREFIX = 'jnd-wg-qq-';
  const CONFIG = {"wga_appid":"40000027","wga_app_key":"d41d8cd98f00b204e9800998ecf8427e","TD_SDK_APP_ID":"485","TD_CONFIG_ID":"60","any_platform_id":"326","any_platform_name":"wegame"};
  const QQ_APP = '101790992';
  const WX_APP = 'wxba26a260a325b6f8';
  const WX_HOSTS = new Set(['open.weixin.qq.com', 'long.open.weixin.qq.com']);
  const WX_UA = 'Mozilla/5.0 (iPad; CPU OS 15_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 MicroMessenger/8.0.0';
  // Windows SDK 5.0.0.0, SHA-256 f5d4c5d9ab9109734470799cf7e6b8a7847e7200b0c49226abb866c1c2dfdd19.
  // Source: user's verified PC login record, 2026-09-21. App metadata and
  // observed SDK device value supplied by the user; no user access_key here.
  // Other device-value generation rules still need independent verification.
  const BILI_CONFIG = {gameId: '9869', merchantId: '239', zoneId: '9037', appKey: 'e8e2ffe549284ccc808119b321303eb9', macId: '088FC346611D'};
  // HeyTap account web QR login. Public client configuration from the official
  // wrapper-8d4d9d2b.js (uc-res-gl.heytap.com), SHA-256
  // edafccdd6726064bdd06f9ef07bd45c3072b8b632b47df5a66441488122bb92a (2026-09-21).
  // These are shipped application constants, not user credentials.
  const OPPO_HOSTS = new Set(['id-cn.heytap.com', 'id.heytap.com', 'client-uc.heytapmobi.com', 'isdk.heytapmobi.com']);
  const OPPO_ORIGIN = 'https://id-cn.heytap.com';
  const OPPO_SIGN_KEY = '4iAEb620alQ8s8c8ss8o0K8sS';
  const OPPO_SIGN_SECRET = '80620774fE983aab1E8C564e3f213b62';
  const OPPO_RSA_DER = 'MIGfMA0GCSqGSIb3DQEBAQUAA4GNADCBiQKBgQDpgSW5VkZ6/xvh+wMXezrOokNdiupuvuMj4RVJy44byWDupl4H37z907A26RVdFzMeyLUQB4rsDIaXdxCODlljWW+/K96uF5MsDtOFUBw7VlOclIjcYTv/YDQEul8JoXoOuy1Yf3b5sbTpTuVTcl97tAuLJ8PoGe2K7N3B1eUQqQIDAQAB';
  const OPPO_BIZ = '2CcnddQwhZJV3qjNMCzL4S'; // Official game-union H5 bizAppKey; CN suitability is runtime-verified.
  const OPPO_AC_KEY = 'CuGsbe6HdAe6vDBHFew2Di';
  const OPPO_SCENE = '7ZnczV5V9PmYBpMCKTiL'; // Official web login sceneId (prod).
  const OPPO_CALLBACK = 'https://game-login.heytap.com/game-union-h5/h5/client-login/index.html?h5-next=1&actId=90000016&bizType=ie#/login';
  // Official DingXiang slide captcha (uitb-dialog-b893b3a4.js, 2026-09-22):
  // web account captchaAppId, SDK loaded live from the official domain. The
  // author approved this remote load: a vendored copy of an active risk
  // widget would go stale and could itself be flagged.
  const OPPO_CAPTCHA_APP = '4060aaa7cc8011b8664cb83cf655c3c0';
  const OPPO_CAPTCHA_ORIGIN = 'https://captcha-sec.heytapmobi.com';
  const OPPO_CAPTCHA_SDK = OPPO_CAPTCHA_ORIGIN + '/dx-captcha/index.js';
  // Identify-engine page lives on the global domain even for CN accounts
  // (id-cn returns "path location is not configured", checked 2026-09-22).
  const OPPO_ID_ORIGIN = 'https://id.heytap.com';
  // gamesdk gateway signing (framework/network/c/c.d, disasm 2026-09-22):
  // sign = md5(oak + salt + ocs + t + id + path + query + length + longSalt),
  // MD5 lowercase hex (unioncommon util c.b). The long string is a hardcoded
  // client-side salt, not a private key in use.
  const OPPO_SDK_OAK = 'a78b923440df20ce';
  const OPPO_SDK_SALT = 'a31cfccd172003e00f5ac59c95387a3b';
  const OPPO_SDK_LONGSALT = "STORENEWMIICeAIBADANBgkqhkiG9w0BAQEFAASCAmIwggJeAgEAAoGBANYFY/UJGSzhIhpx6YM5KJ9yRHc7YeURxzb9tDvJvMfENHlnP3DtVkOIjERbpsSd76fjtZnMWY60TpGLGyrNkvuV40L15JQhHAo9yURpPQoI0eg3SLFmTEI/MUiPRCwfwYf2deqKKlsmMSysYYHX9JiGzQuWiYZaawxprSuiqDGvAgMBAAECgYEAtQ0QV00gGABISljNMy5aeDBBTSBWG2OjxJhxLRbndZM81OsMFysgC7dq+bUS6ke1YrDWgsoFhRxxTtx/2gDYciGp/c/h0Td5pGw7T9W6zo2xWI5oh1WyTnn0Xj17O9CmOk4fFDpJ6bapL+fyDy7gkEUChJ9+p66WSAlsfUhJ2TECQQD5sFWMGE2IiEuz4fIPaDrNSTHeFQQr/ZpZ7VzB2tcG7GyZRx5YORbZmX1jR7l3H4F98MgqCGs88w6FKnCpxDK3AkEA225CphAcfyiH0ShlZxEXBgIYt3V8nQuc/g2KJtiV6eeFkxmOMHbVTPGkARvt5VoPYEjwPTg43oqTDJVtlWagyQJBAOvEeJLno9aHNExvznyD4/pR4hec6qqLNgMyIYMfHCl6d3UodVvC1HO1/nMPl+4GvuRnxuoBtxj/PTe7AlUbYPMCQQDOkf4sVv58tqslO+I6JNyHy3F5RCELtuMUR6rG5x46FLqqwGQbO8ORq+m5IZHTV/Uhr4h6GXNwDQRh1EpVW0gBAkAp/v3tPI1riz6UuG0I6uf5er26yl5evPyPrjrD299L4Qy/1EIunayC7JYcSGlR01+EDYYgwUkec+QgrRC/NstV";
  // Official BSP risk-sign SDK, vendored verbatim (id.heytap.com/assets/js/bspWwas.js,
  // fetched 2026-09-21). Runs locally per request; nothing remote is loaded.
  const OPPO_BSP_SRC = "function a0_0x34d6(){var _0x2c681e=['font','GeneratorFunction','decode','arrayBuffer','vertexPosArray','path','outer','Invalid\\x20attempt\\x20to\\x20destructure\\x20non-iterable\\x20instance.\\x0aIn\\x20order\\x20to\\x20be\\x20iterable,\\x20non-array\\x20objects\\x20must\\x20have\\x20a\\x20[Symbol.iterator]()\\x20method.','little','displayName','toArray','hex','androidGlobalParamCheck','awrap','includes','try\\x20statement\\x20without\\x20catch\\x20or\\x20finally','break','lsId','AsyncIterator','Module.instantiateWasm\\x20callback\\x20failed\\x20with\\x20error:\\x20','locateFile','languages','stringify','assign','abs','Hash','MAX_VIEWPORT_DIMS','innerHeight','cwrap','connect','boolean','HEAPU8','ALPHA_BITS','globalCompositeOperation','onRuntimeInitialized','catch','DEPTH_TEST','next','threshold','ccall','indexOf','rgb(0,255,255)','hasOwnProperty','oncomplete','outerWidth','utils','UNMASKED_RENDERER_WEBGL','_pad','OfflineAudioContext','uniform2f','asm','getShaderPrecisionFormat','stackSave','padStart','falling\\x20back\\x20to\\x20ArrayBuffer\\x20instantiation','GET','inline','HIGH','async','BLUE_BITS','clearColor','outSize','stop','message','bspMr','userAgent','colorDepth','\u521d\u59cb\u5316\u5931\u8d25','_delta8','_cbf','_delta32','clientX','random_notSupported','ratio','touches','update','_invoke','shift','Content-Type','@@toStringTag','asyncIterator','_u_','FRAGMENT_SHADER','createProgram','resolve','subarray','ch32','lrt','stackAlloc','Assertion\\x20failed','Cannot\\x20call\\x20a\\x20class\\x20as\\x20a\\x20function','HEAP16','FRAGMENT','outerHeight','set','sha384','type','isGeneratorFunction','string','currentScript','host','_init','configs','error_','collect_callback_error_','getOwnPropertySymbols','createShader','HEAP8','availWidth','key','toLowerCase','executing','#069','height','precision','ripemd160','reduction','init_error_notSupported','yes','_update','linkProgram','webgl\\x20','blockSize','both\\x20async\\x20and\\x20sync\\x20fetching\\x20of\\x20the\\x20wasm\\x20failed','bufferData','getPrototypeOf','width','function','shr64_lo','platform','sum32_5','substring','rgb(255,255,0)','maxTouchPoints','warn','throw','maj32','match','setValueAtTime','HEAPF32','cpkfai','createDynamicsCompressor','display','toDataURL','Arguments','VERSION','itemSize','super_','Assertion\\x20failed:\\x20','sort','fillStyle','catchLoc','currentTime','description','sha1','toHex32','knee','url_parse_error,url_is','vertexAttribPointer','debugTest','mimeTypes','wasm_not_ready','get_bf','arc','object','appName','numItems','disconnect','Cwm\\x20fjordbank\\x20glyphs\\x20vext\\x20quiz,\\x20\ud83d\ude03','HEAPF64','normal','webdriver','return','sum64_5_hi','iii','https://dummy.com','sum32','endian','getTime','replace','1030_random_error_','alphabetic','slice','rval','precision\\x20','thisProgram','canvas','createOscillator','cbcb','unshift','cookieEnabled','same-origin','root','pathname','wrap','values','preInit','addEventListener','illegal\\x20catch\\x20attempt','getContext','ontouchstart','endsWith','canvasId','apply','prototype','undefined','suspendedStart','Set','attachShader','000','printErr','enable','invoke_init','arguments','msMaxTouchPoints','000000','random','multiply','jsdom','inherits','_sent','GREEN_BITS','bspWwas','RENDERER','FLOAT','ALIASED_LINE_WIDTH_RANGE','__await','WebGLRenderingContext','ARRAY_BUFFER','attack','uycvb','_SHADER','floor','src','TouchEvent','fillText','sum32_4','___wasm_call_ctors','myRun_error_','data:image/png;base64,','equal','...more','s0_256','tryEntries','kdni','timeZone','drawArrays','join','now','not_init','_collect_callback','precision\\x20mediump\\x20float;varying\\x20vec2\\x20varyinTexCoordinate;void\\x20main()\\x20{gl_FragColor=vec4(varyinTexCoordinate,0,1);}','buffer','call','quit','inner','isArray','queryParams','defineProperties','join32','instantiateStreaming','value','antialias','name','filter','vertexPosAttrib','shaderSource','init_timeout','toStringTag','WEBGL_debug_renderer_info','completed','wasmBinary','TRIANGLE_STRIP','monitorRunDependencies','getParameter','pending','_init_code','pop','g1_256','round','cbf_error_','tryLoc','DEPTH_BITS','sha224','MAX_TEXTURE_MAX_ANISOTROPY_EXT','[object\\x20Generator]','finallyLoc','ripemd','shr64_hi','arg','INITIAL_MEMORY','symbol','webkitOfflineAudioContext','split','reduce','rgb(255,0,255)','isTrusted','vendor','delegate','_prepareBlock','length','digest','mark','frequency','ALIASED_POINT_SIZE_RANGE','destination','create','isInitRuntime','unknown','getChannelData','constructor','toUpperCase','errorMsg','offsetUniform','LEQUAL','MAX_CUBE_MAP_TEXTURE_SIZE','bind','attribute\\x20vec2\\x20attrVertex;varying\\x20vec2\\x20varyinTexCoordinate;uniform\\x20vec2\\x20uniformOffset;void\\x20main(){varyinTexCoordinate=attrVertex+uniformOffset;gl_Position=vec4(attrVertex,0,1);}','concat','method','completion','sha256','then','LOW','ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/=','utf8','The\\x20iterator\\x20does\\x20not\\x20provide\\x20a\\x20\\x27throw\\x27\\x20method','compileShader','navigationStart','sent','start','\\x20!=\\x20','setItem','application/x-www-form-urlencoded','null','enumerable','module_fatal_','push','hmac','data:application/octet-stream;base64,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','sha','forEach','UNMASKED_VENDOR_WEBGL','rotr64_lo','info','rangeMax','pct','startRendering','preRun','closePath','charAt','_digest','MAX_RENDERBUFFER_SIZE','test','wdt','init','init_fatal_','nodejsTest','amd','sum64_lo','hmacStrength','13004137','split32','MEDIUM','STENCIL_BITS','number','Object','setStatus','useProgram','exports','Generator\\x20is\\x20already\\x20running','fromCharCode','postRun','Aborted(','sum64_5_lo','get','touchCheck','keys','dispatchException','abrupt','blob:','timeOrigin','afterLoc','Generator','stack','getContextAttributes','init_error_','resolvedOptions','rect','rangeMin','createElement','startsWith','sum32_3','toString','DateTimeFormat','every','__run_env_collect','prev','fill','RED_BITS','__proto__','onAbort','innerWidth','instance','collect_callback','_dx_tmp','instantiate','MAX_VERTEX_UNIFORM_VECTORS','getItem','print','charCodeAt','Module_undefined','complete','pendingTotal','getExtension','clear','BlockHash','done','search','clientY','getSupportedExtensions','getOwnPropertyDescriptor','instantiateWasm','unknown_env','@@iterator','common','setPrototypeOf','padLength','hlct','nextLoc','11pt\\x20Arial','cbcb_error_','module_fatal','big','screen','iterator','sum64_4_hi','::null::null::','HEAP32','defineProperty','MAX_TEXTURE_SIZE','Module','getOwnPropertyDescriptors','VERTEX_SHADER','MAX_COMBINED_TEXTURE_IMAGE_UNITS','_m_','continue','HEAPU32','timeStamp','getUniformLocation','sum64','touchstart','random_fatal_','_rdm_graph','end','ft_1','beginPath','empty','MAX_VERTEX_TEXTURE_IMAGE_UNITS','textBaseline','from','rotl32','suffixes','createBuffer','18pt\\x20Arial','fillRect','rhvcg','stackRestore','body_parse_error,','wasm\\x20streaming\\x20compile\\x20failed:\\x20'];a0_0x34d6=function(){return _0x2c681e;};return a0_0x34d6();}function a0_0x3813(_0x2135cb,_0x34d68f){var _0x381327=a0_0x34d6();return a0_0x3813=function(_0x51daf3,_0x2806e6){_0x51daf3=_0x51daf3-0x1eb;var _0x5aa233=_0x381327[_0x51daf3];return _0x5aa233;},a0_0x3813(_0x2135cb,_0x34d68f);}!function(_0x50717c,_0x56485d){var _0xcd0f03=a0_0x3813;_0xcd0f03(0x28f)==typeof exports&&_0xcd0f03(0x2b8)!=typeof module?module[_0xcd0f03(0x35c)]=_0x56485d():_0xcd0f03(0x26a)==typeof define&&define[_0xcd0f03(0x351)]?define(_0x56485d):(_0x50717c=_0xcd0f03(0x2b8)!=typeof globalThis?globalThis:_0x50717c||self)[_0xcd0f03(0x2c9)]=_0x56485d();}(this,function(){'use strict';var _0x4ffc81=a0_0x3813;try{function _0x41640f(_0x382ce5,_0x6117f4){var _0x3e943d=a0_0x3813,_0x4e18e7=Object['keys'](_0x382ce5);if(Object[_0x3e943d(0x254)]){var _0x4bd663=Object[_0x3e943d(0x254)](_0x382ce5);_0x6117f4&&(_0x4bd663=_0x4bd663[_0x3e943d(0x2f3)](function(_0x19cd70){var _0x3092d6=_0x3e943d;return Object[_0x3092d6(0x390)](_0x382ce5,_0x19cd70)['enumerable'];})),_0x4e18e7[_0x3e943d(0x33c)]['apply'](_0x4e18e7,_0x4bd663);}return _0x4e18e7;}function _0x34cfc2(_0x57306a){var _0x52dd22=a0_0x3813;for(var _0x849d92=0x1;_0x849d92<arguments[_0x52dd22(0x317)];_0x849d92++){var _0x45d71f=null!=arguments[_0x849d92]?arguments[_0x849d92]:{};_0x849d92%0x2?_0x41640f(Object(_0x45d71f),!0x0)['forEach'](function(_0x1f9fd8){_0x273462(_0x57306a,_0x1f9fd8,_0x45d71f[_0x1f9fd8]);}):Object[_0x52dd22(0x3a5)]?Object[_0x52dd22(0x2ed)](_0x57306a,Object['getOwnPropertyDescriptors'](_0x45d71f)):_0x41640f(Object(_0x45d71f))[_0x52dd22(0x340)](function(_0x4f13d2){var _0x1d3f31=_0x52dd22;Object['defineProperty'](_0x57306a,_0x4f13d2,Object[_0x1d3f31(0x390)](_0x45d71f,_0x4f13d2));});}return _0x57306a;}function _0xc2bb1b(){var _0x5abbfd=a0_0x3813;_0xc2bb1b=function(){return _0x24d13d;};var _0x24d13d={},_0xf462fb=Object[_0x5abbfd(0x2b7)],_0x400039=_0xf462fb[_0x5abbfd(0x215)],_0x5b71e8=Object[_0x5abbfd(0x3a2)]||function(_0x2bdeeb,_0x1227a9,_0x15f9f4){var _0x20b38e=_0x5abbfd;_0x2bdeeb[_0x1227a9]=_0x15f9f4[_0x20b38e(0x2f0)];},_0x48dd1d=_0x5abbfd(0x26a)==typeof Symbol?Symbol:{},_0x5b5a77=_0x48dd1d[_0x5abbfd(0x39e)]||_0x5abbfd(0x393),_0x56c9cc=_0x48dd1d[_0x5abbfd(0x23b)]||'@@asyncIterator',_0x242345=_0x48dd1d[_0x5abbfd(0x2f7)]||_0x5abbfd(0x23a);function _0x109aed(_0x54b222,_0x232381,_0x1d1f45){var _0x176cce=_0x5abbfd;return Object[_0x176cce(0x3a2)](_0x54b222,_0x232381,{'value':_0x1d1f45,'enumerable':!0x0,'configurable':!0x0,'writable':!0x0}),_0x54b222[_0x232381];}try{_0x109aed({},'');}catch(_0x273e18){_0x109aed=function(_0x4cc728,_0x298964,_0x4da818){return _0x4cc728[_0x298964]=_0x4da818;};}function _0x4ad9c4(_0x25da84,_0x22c120,_0x5cf762,_0x156029){var _0x32b9cd=_0x5abbfd,_0x2af561=_0x22c120&&_0x22c120[_0x32b9cd(0x2b7)]instanceof _0x56c53a?_0x22c120:_0x56c53a,_0x6bcd92=Object[_0x32b9cd(0x31d)](_0x2af561['prototype']),_0x4d9879=new _0x246eaf(_0x156029||[]);return _0x5b71e8(_0x6bcd92,_0x32b9cd(0x237),{'value':_0x2d9e24(_0x25da84,_0x5cf762,_0x4d9879)}),_0x6bcd92;}function _0xfde0ff(_0x1b2cf9,_0x54ecca,_0x3516fd){var _0x19e766=_0x5abbfd;try{return{'type':_0x19e766(0x295),'arg':_0x1b2cf9[_0x19e766(0x2e8)](_0x54ecca,_0x3516fd)};}catch(_0x4a3e83){return{'type':_0x19e766(0x272),'arg':_0x4a3e83};}}_0x24d13d[_0x5abbfd(0x2ad)]=_0x4ad9c4;var _0x48a603={};function _0x56c53a(){}function _0x55a54f(){}function _0x1cdc17(){}var _0x2e991f={};_0x109aed(_0x2e991f,_0x5b5a77,function(){return this;});var _0x886b5a=Object[_0x5abbfd(0x268)],_0x58c6d7=_0x886b5a&&_0x886b5a(_0x886b5a(_0x3b8c5e([])));_0x58c6d7&&_0x58c6d7!==_0xf462fb&&_0x400039[_0x5abbfd(0x2e8)](_0x58c6d7,_0x5b5a77)&&(_0x2e991f=_0x58c6d7);var _0x5785b9=_0x1cdc17[_0x5abbfd(0x2b7)]=_0x56c53a[_0x5abbfd(0x2b7)]=Object[_0x5abbfd(0x31d)](_0x2e991f);function _0x21a61c(_0x18c982){var _0x3895c0=_0x5abbfd;[_0x3895c0(0x210),'throw',_0x3895c0(0x297)]['forEach'](function(_0x298f7e){_0x109aed(_0x18c982,_0x298f7e,function(_0x2e1a3f){var _0xc950cb=a0_0x3813;return this[_0xc950cb(0x237)](_0x298f7e,_0x2e1a3f);});});}function _0x5c6b7b(_0x599f92,_0x5b4dbe){var _0x150807=_0x5abbfd;function _0x494cb0(_0x5f7cf1,_0x5e52f8,_0x3becbc,_0x4dc38a){var _0x2a7e52=a0_0x3813,_0x260bd0=_0xfde0ff(_0x599f92[_0x5f7cf1],_0x599f92,_0x5e52f8);if('throw'!==_0x260bd0[_0x2a7e52(0x24b)]){var _0x1bd2e2=_0x260bd0[_0x2a7e52(0x30c)],_0x1de602=_0x1bd2e2['value'];return _0x1de602&&'object'==typeof _0x1de602&&_0x400039[_0x2a7e52(0x2e8)](_0x1de602,'__await')?_0x5b4dbe['resolve'](_0x1de602[_0x2a7e52(0x2cd)])['then'](function(_0x328781){var _0x5c1c16=_0x2a7e52;_0x494cb0(_0x5c1c16(0x210),_0x328781,_0x3becbc,_0x4dc38a);},function(_0xe76f3d){_0x494cb0('throw',_0xe76f3d,_0x3becbc,_0x4dc38a);}):_0x5b4dbe[_0x2a7e52(0x23f)](_0x1de602)['then'](function(_0x276c59){_0x1bd2e2['value']=_0x276c59,_0x3becbc(_0x1bd2e2);},function(_0x31ce43){var _0x5d1713=_0x2a7e52;return _0x494cb0(_0x5d1713(0x272),_0x31ce43,_0x3becbc,_0x4dc38a);});}_0x4dc38a(_0x260bd0[_0x2a7e52(0x30c)]);}var _0x3b9e73;_0x5b71e8(this,_0x150807(0x237),{'value':function(_0x3dffe6,_0x58e3bc){function _0xace8ee(){return new _0x5b4dbe(function(_0x2d82b9,_0x248c02){_0x494cb0(_0x3dffe6,_0x58e3bc,_0x2d82b9,_0x248c02);});}return _0x3b9e73=_0x3b9e73?_0x3b9e73['then'](_0xace8ee,_0xace8ee):_0xace8ee();}});}function _0x2d9e24(_0x4b1d1d,_0x241504,_0x282e5d){var _0xe1ed83='suspendedStart';return function(_0x3cfd1b,_0x301d74){var _0x1f9a32=a0_0x3813;if(_0x1f9a32(0x25a)===_0xe1ed83)throw new Error(_0x1f9a32(0x35d));if('completed'===_0xe1ed83){if('throw'===_0x3cfd1b)throw _0x301d74;return _0x433729();}for(_0x282e5d['method']=_0x3cfd1b,_0x282e5d[_0x1f9a32(0x30c)]=_0x301d74;;){var _0x21724b=_0x282e5d[_0x1f9a32(0x315)];if(_0x21724b){var _0xaf6d6a=_0xf78c29(_0x21724b,_0x282e5d);if(_0xaf6d6a){if(_0xaf6d6a===_0x48a603)continue;return _0xaf6d6a;}}if(_0x1f9a32(0x210)===_0x282e5d[_0x1f9a32(0x32a)])_0x282e5d[_0x1f9a32(0x334)]=_0x282e5d[_0x1f9a32(0x2c7)]=_0x282e5d[_0x1f9a32(0x30c)];else{if(_0x1f9a32(0x272)===_0x282e5d[_0x1f9a32(0x32a)]){if(_0x1f9a32(0x2b9)===_0xe1ed83)throw _0xe1ed83=_0x1f9a32(0x2f9),_0x282e5d[_0x1f9a32(0x30c)];_0x282e5d[_0x1f9a32(0x365)](_0x282e5d['arg']);}else _0x1f9a32(0x297)===_0x282e5d[_0x1f9a32(0x32a)]&&_0x282e5d[_0x1f9a32(0x366)](_0x1f9a32(0x297),_0x282e5d[_0x1f9a32(0x30c)]);}_0xe1ed83=_0x1f9a32(0x25a);var _0x8453be=_0xfde0ff(_0x4b1d1d,_0x241504,_0x282e5d);if(_0x1f9a32(0x295)===_0x8453be[_0x1f9a32(0x24b)]){if(_0xe1ed83=_0x282e5d[_0x1f9a32(0x38c)]?_0x1f9a32(0x2f9):'suspendedYield',_0x8453be[_0x1f9a32(0x30c)]===_0x48a603)continue;return{'value':_0x8453be['arg'],'done':_0x282e5d[_0x1f9a32(0x38c)]};}_0x1f9a32(0x272)===_0x8453be[_0x1f9a32(0x24b)]&&(_0xe1ed83='completed',_0x282e5d[_0x1f9a32(0x32a)]=_0x1f9a32(0x272),_0x282e5d[_0x1f9a32(0x30c)]=_0x8453be[_0x1f9a32(0x30c)]);}};}function _0xf78c29(_0x55381c,_0x3e045e){var _0xb71ca4=_0x5abbfd,_0x240d46=_0x55381c[_0xb71ca4(0x39e)][_0x3e045e['method']];if(void 0x0===_0x240d46){if(_0x3e045e['delegate']=null,_0xb71ca4(0x272)===_0x3e045e[_0xb71ca4(0x32a)]){if(_0x55381c[_0xb71ca4(0x39e)]['return']&&(_0x3e045e['method']=_0xb71ca4(0x297),_0x3e045e['arg']=void 0x0,_0xf78c29(_0x55381c,_0x3e045e),_0xb71ca4(0x272)===_0x3e045e[_0xb71ca4(0x32a)]))return _0x48a603;_0x3e045e[_0xb71ca4(0x32a)]=_0xb71ca4(0x272),_0x3e045e[_0xb71ca4(0x30c)]=new TypeError(_0xb71ca4(0x331));}return _0x48a603;}var _0x123d4e=_0xfde0ff(_0x240d46,_0x55381c[_0xb71ca4(0x39e)],_0x3e045e[_0xb71ca4(0x30c)]);if(_0xb71ca4(0x272)===_0x123d4e[_0xb71ca4(0x24b)])return _0x3e045e[_0xb71ca4(0x32a)]=_0xb71ca4(0x272),_0x3e045e['arg']=_0x123d4e[_0xb71ca4(0x30c)],_0x3e045e['delegate']=null,_0x48a603;var _0x3e4469=_0x123d4e[_0xb71ca4(0x30c)];return _0x3e4469?_0x3e4469[_0xb71ca4(0x38c)]?(_0x3e045e[_0x55381c['resultName']]=_0x3e4469[_0xb71ca4(0x2f0)],_0x3e045e[_0xb71ca4(0x210)]=_0x55381c[_0xb71ca4(0x398)],_0xb71ca4(0x297)!==_0x3e045e[_0xb71ca4(0x32a)]&&(_0x3e045e[_0xb71ca4(0x32a)]=_0xb71ca4(0x210),_0x3e045e[_0xb71ca4(0x30c)]=void 0x0),_0x3e045e['delegate']=null,_0x48a603):_0x3e4469:(_0x3e045e[_0xb71ca4(0x32a)]=_0xb71ca4(0x272),_0x3e045e[_0xb71ca4(0x30c)]=new TypeError('iterator\\x20result\\x20is\\x20not\\x20an\\x20object'),_0x3e045e['delegate']=null,_0x48a603);}function _0x36321a(_0x4d5964){var _0x5421c1=_0x5abbfd,_0x4b38bc={'tryLoc':_0x4d5964[0x0]};0x1 in _0x4d5964&&(_0x4b38bc[_0x5421c1(0x282)]=_0x4d5964[0x1]),0x2 in _0x4d5964&&(_0x4b38bc[_0x5421c1(0x309)]=_0x4d5964[0x2],_0x4b38bc[_0x5421c1(0x369)]=_0x4d5964[0x3]),this[_0x5421c1(0x2de)][_0x5421c1(0x33c)](_0x4b38bc);}function _0x122000(_0x53544c){var _0x3cda88=_0x5abbfd,_0x222a60=_0x53544c[_0x3cda88(0x32b)]||{};_0x222a60['type']=_0x3cda88(0x295),delete _0x222a60[_0x3cda88(0x30c)],_0x53544c[_0x3cda88(0x32b)]=_0x222a60;}function _0x246eaf(_0x10751e){var _0x1a447b=_0x5abbfd;this[_0x1a447b(0x2de)]=[{'tryLoc':_0x1a447b(0x2ab)}],_0x10751e[_0x1a447b(0x340)](_0x36321a,this),this['reset'](!0x0);}function _0x3b8c5e(_0x33727c){var _0x5bff54=_0x5abbfd;if(_0x33727c){var _0x4b2722=_0x33727c[_0x5b5a77];if(_0x4b2722)return _0x4b2722[_0x5bff54(0x2e8)](_0x33727c);if(_0x5bff54(0x26a)==typeof _0x33727c[_0x5bff54(0x210)])return _0x33727c;if(!isNaN(_0x33727c[_0x5bff54(0x317)])){var _0x2a9bb4=-0x1,_0x4db7cd=function _0x323a83(){var _0x23f40b=_0x5bff54;for(;++_0x2a9bb4<_0x33727c[_0x23f40b(0x317)];)if(_0x400039[_0x23f40b(0x2e8)](_0x33727c,_0x2a9bb4))return _0x323a83['value']=_0x33727c[_0x2a9bb4],_0x323a83[_0x23f40b(0x38c)]=!0x1,_0x323a83;return _0x323a83['value']=void 0x0,_0x323a83[_0x23f40b(0x38c)]=!0x0,_0x323a83;};return _0x4db7cd[_0x5bff54(0x210)]=_0x4db7cd;}}return{'next':_0x433729};}function _0x433729(){return{'value':void 0x0,'done':!0x0};}return _0x55a54f[_0x5abbfd(0x2b7)]=_0x1cdc17,_0x5b71e8(_0x5785b9,'constructor',{'value':_0x1cdc17,'configurable':!0x0}),_0x5b71e8(_0x1cdc17,'constructor',{'value':_0x55a54f,'configurable':!0x0}),_0x55a54f['displayName']=_0x109aed(_0x1cdc17,_0x242345,_0x5abbfd(0x1ec)),_0x24d13d[_0x5abbfd(0x24c)]=function(_0x99e642){var _0x2c02c0=_0x5abbfd,_0x2d022a='function'==typeof _0x99e642&&_0x99e642[_0x2c02c0(0x321)];return!!_0x2d022a&&(_0x2d022a===_0x55a54f||'GeneratorFunction'===(_0x2d022a[_0x2c02c0(0x1f4)]||_0x2d022a[_0x2c02c0(0x2f2)]));},_0x24d13d[_0x5abbfd(0x319)]=function(_0x54c989){var _0x473743=_0x5abbfd;return Object[_0x473743(0x395)]?Object[_0x473743(0x395)](_0x54c989,_0x1cdc17):(_0x54c989[_0x473743(0x37b)]=_0x1cdc17,_0x109aed(_0x54c989,_0x242345,_0x473743(0x1ec))),_0x54c989['prototype']=Object[_0x473743(0x31d)](_0x5785b9),_0x54c989;},_0x24d13d[_0x5abbfd(0x1f8)]=function(_0x55228b){return{'__await':_0x55228b};},_0x21a61c(_0x5c6b7b[_0x5abbfd(0x2b7)]),_0x109aed(_0x5c6b7b[_0x5abbfd(0x2b7)],_0x56c9cc,function(){return this;}),_0x24d13d[_0x5abbfd(0x1fd)]=_0x5c6b7b,_0x24d13d[_0x5abbfd(0x225)]=function(_0x656c03,_0x4571e1,_0x41b1c5,_0x5e25fa,_0x475666){var _0x57443b=_0x5abbfd;void 0x0===_0x475666&&(_0x475666=Promise);var _0x191976=new _0x5c6b7b(_0x4ad9c4(_0x656c03,_0x4571e1,_0x41b1c5,_0x5e25fa),_0x475666);return _0x24d13d[_0x57443b(0x24c)](_0x4571e1)?_0x191976:_0x191976[_0x57443b(0x210)]()[_0x57443b(0x32d)](function(_0x5633e4){var _0x3043cc=_0x57443b;return _0x5633e4[_0x3043cc(0x38c)]?_0x5633e4[_0x3043cc(0x2f0)]:_0x191976[_0x3043cc(0x210)]();});},_0x21a61c(_0x5785b9),_0x109aed(_0x5785b9,_0x242345,_0x5abbfd(0x36a)),_0x109aed(_0x5785b9,_0x5b5a77,function(){return this;}),_0x109aed(_0x5785b9,'toString',function(){var _0x5e650e=_0x5abbfd;return _0x5e650e(0x308);}),_0x24d13d[_0x5abbfd(0x364)]=function(_0x1c8707){var _0x59aa9b=_0x5abbfd,_0x5c2621=Object(_0x1c8707),_0x475f8b=[];for(var _0x59106b in _0x5c2621)_0x475f8b[_0x59aa9b(0x33c)](_0x59106b);return _0x475f8b['reverse'](),function _0x5c9624(){var _0x2b8527=_0x59aa9b;for(;_0x475f8b[_0x2b8527(0x317)];){var _0x2dbab4=_0x475f8b[_0x2b8527(0x300)]();if(_0x2dbab4 in _0x5c2621)return _0x5c9624[_0x2b8527(0x2f0)]=_0x2dbab4,_0x5c9624[_0x2b8527(0x38c)]=!0x1,_0x5c9624;}return _0x5c9624['done']=!0x0,_0x5c9624;};},_0x24d13d[_0x5abbfd(0x2ae)]=_0x3b8c5e,_0x246eaf[_0x5abbfd(0x2b7)]={'constructor':_0x246eaf,'reset':function(_0x28ec1d){var _0x411d1e=_0x5abbfd;if(this[_0x411d1e(0x378)]=0x0,this[_0x411d1e(0x210)]=0x0,this[_0x411d1e(0x334)]=this[_0x411d1e(0x2c7)]=void 0x0,this[_0x411d1e(0x38c)]=!0x1,this['delegate']=null,this[_0x411d1e(0x32a)]='next',this[_0x411d1e(0x30c)]=void 0x0,this[_0x411d1e(0x2de)][_0x411d1e(0x340)](_0x122000),!_0x28ec1d){for(var _0x4b094c in this)'t'===_0x4b094c[_0x411d1e(0x349)](0x0)&&_0x400039[_0x411d1e(0x2e8)](this,_0x4b094c)&&!isNaN(+_0x4b094c['slice'](0x1))&&(this[_0x4b094c]=void 0x0);}},'stop':function(){var _0x2a54ae=_0x5abbfd;this[_0x2a54ae(0x38c)]=!0x0;var _0x397462=this[_0x2a54ae(0x2de)][0x0]['completion'];if(_0x2a54ae(0x272)===_0x397462[_0x2a54ae(0x24b)])throw _0x397462[_0x2a54ae(0x30c)];return this[_0x2a54ae(0x2a2)];},'dispatchException':function(_0x388b55){var _0x2ea0ff=_0x5abbfd;if(this[_0x2ea0ff(0x38c)])throw _0x388b55;var _0x5cf114=this;function _0xbe2853(_0x1ca681,_0x46062c){var _0x5f4bb=_0x2ea0ff;return _0x2d10ed[_0x5f4bb(0x24b)]=_0x5f4bb(0x272),_0x2d10ed[_0x5f4bb(0x30c)]=_0x388b55,_0x5cf114[_0x5f4bb(0x210)]=_0x1ca681,_0x46062c&&(_0x5cf114[_0x5f4bb(0x32a)]=_0x5f4bb(0x210),_0x5cf114[_0x5f4bb(0x30c)]=void 0x0),!!_0x46062c;}for(var _0x2109b6=this['tryEntries'][_0x2ea0ff(0x317)]-0x1;_0x2109b6>=0x0;--_0x2109b6){var _0x5eb873=this['tryEntries'][_0x2109b6],_0x2d10ed=_0x5eb873[_0x2ea0ff(0x32b)];if(_0x2ea0ff(0x2ab)===_0x5eb873[_0x2ea0ff(0x304)])return _0xbe2853(_0x2ea0ff(0x3b1));if(_0x5eb873[_0x2ea0ff(0x304)]<=this[_0x2ea0ff(0x378)]){var _0x3edccf=_0x400039[_0x2ea0ff(0x2e8)](_0x5eb873,_0x2ea0ff(0x282)),_0x5b27ba=_0x400039[_0x2ea0ff(0x2e8)](_0x5eb873,_0x2ea0ff(0x309));if(_0x3edccf&&_0x5b27ba){if(this['prev']<_0x5eb873['catchLoc'])return _0xbe2853(_0x5eb873['catchLoc'],!0x0);if(this[_0x2ea0ff(0x378)]<_0x5eb873[_0x2ea0ff(0x309)])return _0xbe2853(_0x5eb873[_0x2ea0ff(0x309)]);}else{if(_0x3edccf){if(this[_0x2ea0ff(0x378)]<_0x5eb873[_0x2ea0ff(0x282)])return _0xbe2853(_0x5eb873[_0x2ea0ff(0x282)],!0x0);}else{if(!_0x5b27ba)throw new Error(_0x2ea0ff(0x1fa));if(this[_0x2ea0ff(0x378)]<_0x5eb873[_0x2ea0ff(0x309)])return _0xbe2853(_0x5eb873[_0x2ea0ff(0x309)]);}}}}},'abrupt':function(_0x352be6,_0x49333a){var _0xd4b38b=_0x5abbfd;for(var _0x3fd299=this[_0xd4b38b(0x2de)][_0xd4b38b(0x317)]-0x1;_0x3fd299>=0x0;--_0x3fd299){var _0x12b006=this['tryEntries'][_0x3fd299];if(_0x12b006[_0xd4b38b(0x304)]<=this[_0xd4b38b(0x378)]&&_0x400039['call'](_0x12b006,_0xd4b38b(0x309))&&this[_0xd4b38b(0x378)]<_0x12b006[_0xd4b38b(0x309)]){var _0x288391=_0x12b006;break;}}_0x288391&&(_0xd4b38b(0x1fb)===_0x352be6||_0xd4b38b(0x3a9)===_0x352be6)&&_0x288391[_0xd4b38b(0x304)]<=_0x49333a&&_0x49333a<=_0x288391[_0xd4b38b(0x309)]&&(_0x288391=null);var _0x1a73c9=_0x288391?_0x288391[_0xd4b38b(0x32b)]:{};return _0x1a73c9['type']=_0x352be6,_0x1a73c9['arg']=_0x49333a,_0x288391?(this[_0xd4b38b(0x32a)]=_0xd4b38b(0x210),this[_0xd4b38b(0x210)]=_0x288391['finallyLoc'],_0x48a603):this[_0xd4b38b(0x387)](_0x1a73c9);},'complete':function(_0x1fac38,_0x2a07c8){var _0x58caa1=_0x5abbfd;if(_0x58caa1(0x272)===_0x1fac38[_0x58caa1(0x24b)])throw _0x1fac38[_0x58caa1(0x30c)];return _0x58caa1(0x1fb)===_0x1fac38[_0x58caa1(0x24b)]||_0x58caa1(0x3a9)===_0x1fac38[_0x58caa1(0x24b)]?this['next']=_0x1fac38['arg']:_0x58caa1(0x297)===_0x1fac38[_0x58caa1(0x24b)]?(this['rval']=this[_0x58caa1(0x30c)]=_0x1fac38[_0x58caa1(0x30c)],this[_0x58caa1(0x32a)]=_0x58caa1(0x297),this[_0x58caa1(0x210)]=_0x58caa1(0x3b1)):_0x58caa1(0x295)===_0x1fac38[_0x58caa1(0x24b)]&&_0x2a07c8&&(this[_0x58caa1(0x210)]=_0x2a07c8),_0x48a603;},'finish':function(_0xd04873){var _0xe0fd44=_0x5abbfd;for(var _0x460a71=this[_0xe0fd44(0x2de)][_0xe0fd44(0x317)]-0x1;_0x460a71>=0x0;--_0x460a71){var _0x5f01b3=this[_0xe0fd44(0x2de)][_0x460a71];if(_0x5f01b3[_0xe0fd44(0x309)]===_0xd04873)return this[_0xe0fd44(0x387)](_0x5f01b3[_0xe0fd44(0x32b)],_0x5f01b3[_0xe0fd44(0x369)]),_0x122000(_0x5f01b3),_0x48a603;}},'catch':function(_0x136e46){var _0x3a666f=_0x5abbfd;for(var _0xa66351=this[_0x3a666f(0x2de)][_0x3a666f(0x317)]-0x1;_0xa66351>=0x0;--_0xa66351){var _0x1dc456=this[_0x3a666f(0x2de)][_0xa66351];if(_0x1dc456[_0x3a666f(0x304)]===_0x136e46){var _0x6efe44=_0x1dc456[_0x3a666f(0x32b)];if(_0x3a666f(0x272)===_0x6efe44[_0x3a666f(0x24b)]){var _0x55632b=_0x6efe44['arg'];_0x122000(_0x1dc456);}return _0x55632b;}}throw new Error(_0x3a666f(0x2b1));},'delegateYield':function(_0x513aaa,_0x289c32,_0x4a798a){var _0x3d6243=_0x5abbfd;return this[_0x3d6243(0x315)]={'iterator':_0x3b8c5e(_0x513aaa),'resultName':_0x289c32,'nextLoc':_0x4a798a},'next'===this[_0x3d6243(0x32a)]&&(this[_0x3d6243(0x30c)]=void 0x0),_0x48a603;}},_0x24d13d;}function _0xb71d86(_0x374e5b){var _0x16ee7b=a0_0x3813;return _0xb71d86=_0x16ee7b(0x26a)==typeof Symbol&&_0x16ee7b(0x30e)==typeof Symbol['iterator']?function(_0x2efda4){return typeof _0x2efda4;}:function(_0x2cb03c){var _0x23d982=_0x16ee7b;return _0x2cb03c&&_0x23d982(0x26a)==typeof Symbol&&_0x2cb03c['constructor']===Symbol&&_0x2cb03c!==Symbol[_0x23d982(0x2b7)]?_0x23d982(0x30e):typeof _0x2cb03c;},_0xb71d86(_0x374e5b);}function _0x19be8a(_0x1a9da4,_0x164e63,_0x5bfe45,_0x21440f,_0x1672ed,_0xca9b13,_0x5384f6){var _0x10b78c=a0_0x3813;try{var _0xc981a1=_0x1a9da4[_0xca9b13](_0x5384f6),_0x192e21=_0xc981a1['value'];}catch(_0x24cffb){return void _0x5bfe45(_0x24cffb);}_0xc981a1['done']?_0x164e63(_0x192e21):Promise['resolve'](_0x192e21)[_0x10b78c(0x32d)](_0x21440f,_0x1672ed);}function _0x45b068(_0x7a7665){return function(){var _0x48e25f=this,_0x2a8e8b=arguments;return new Promise(function(_0x3db76a,_0x3a8a0b){var _0x4776e0=a0_0x3813,_0x5d5b33=_0x7a7665[_0x4776e0(0x2b6)](_0x48e25f,_0x2a8e8b);function _0x3e0831(_0x3f6410){var _0x16de4a=_0x4776e0;_0x19be8a(_0x5d5b33,_0x3db76a,_0x3a8a0b,_0x3e0831,_0x175a0a,_0x16de4a(0x210),_0x3f6410);}function _0x175a0a(_0x9618dd){var _0x4329de=_0x4776e0;_0x19be8a(_0x5d5b33,_0x3db76a,_0x3a8a0b,_0x3e0831,_0x175a0a,_0x4329de(0x272),_0x9618dd);}_0x3e0831(void 0x0);});};}function _0x3d8524(_0x3b08a2,_0x525310){var _0x5b87b9=a0_0x3813;if(!(_0x3b08a2 instanceof _0x525310))throw new TypeError(_0x5b87b9(0x245));}function _0x1622d5(_0x5170c3,_0x4e8f64){var _0x40ac6e=a0_0x3813;for(var _0x4cd906=0x0;_0x4cd906<_0x4e8f64[_0x40ac6e(0x317)];_0x4cd906++){var _0x1a5d06=_0x4e8f64[_0x4cd906];_0x1a5d06['enumerable']=_0x1a5d06[_0x40ac6e(0x33a)]||!0x1,_0x1a5d06['configurable']=!0x0,_0x40ac6e(0x2f0)in _0x1a5d06&&(_0x1a5d06['writable']=!0x0),Object[_0x40ac6e(0x3a2)](_0x5170c3,_0x1a5d06[_0x40ac6e(0x258)],_0x1a5d06);}}function _0x273462(_0x14657d,_0x28e8f7,_0x188819){return _0x28e8f7 in _0x14657d?Object['defineProperty'](_0x14657d,_0x28e8f7,{'value':_0x188819,'enumerable':!0x0,'configurable':!0x0,'writable':!0x0}):_0x14657d[_0x28e8f7]=_0x188819,_0x14657d;}function _0x212657(_0x538e14){if(Array['isArray'](_0x538e14))return _0x538e14;}function _0x58bd62(_0x5eaccb,_0x359c7e){var _0x378d15=a0_0x3813,_0x1ffe58=null==_0x5eaccb?null:_0x378d15(0x2b8)!=typeof Symbol&&_0x5eaccb[Symbol[_0x378d15(0x39e)]]||_0x5eaccb['@@iterator'];if(null!=_0x1ffe58){var _0x131312,_0x1cdd9d,_0x3d4478=[],_0x13d1b3=!0x0,_0x40371a=!0x1;try{for(_0x1ffe58=_0x1ffe58[_0x378d15(0x2e8)](_0x5eaccb);!(_0x13d1b3=(_0x131312=_0x1ffe58[_0x378d15(0x210)]())[_0x378d15(0x38c)])&&(_0x3d4478[_0x378d15(0x33c)](_0x131312[_0x378d15(0x2f0)]),!_0x359c7e||_0x3d4478[_0x378d15(0x317)]!==_0x359c7e);_0x13d1b3=!0x0);}catch(_0x56b7d1){_0x40371a=!0x0,_0x1cdd9d=_0x56b7d1;}finally{try{_0x13d1b3||null==_0x1ffe58[_0x378d15(0x297)]||_0x1ffe58[_0x378d15(0x297)]();}finally{if(_0x40371a)throw _0x1cdd9d;}}return _0x3d4478;}}function _0x40d2d3(_0x438f73,_0x32be8c){var _0xb79e8=a0_0x3813;if(_0x438f73){if(_0xb79e8(0x24d)==typeof _0x438f73)return _0x46b5dc(_0x438f73,_0x32be8c);var _0x1ecc74=Object[_0xb79e8(0x2b7)][_0xb79e8(0x374)][_0xb79e8(0x2e8)](_0x438f73)[_0xb79e8(0x2a1)](0x8,-0x1);return _0xb79e8(0x359)===_0x1ecc74&&_0x438f73[_0xb79e8(0x321)]&&(_0x1ecc74=_0x438f73[_0xb79e8(0x321)]['name']),'Map'===_0x1ecc74||_0xb79e8(0x2ba)===_0x1ecc74?Array[_0xb79e8(0x3b7)](_0x438f73):_0xb79e8(0x27b)===_0x1ecc74||/^(?:Ui|I)nt(?:8|16|32)(?:Clamped)?Array$/[_0xb79e8(0x34c)](_0x1ecc74)?_0x46b5dc(_0x438f73,_0x32be8c):void 0x0;}}function _0x46b5dc(_0xef0b95,_0x482e10){var _0x513157=a0_0x3813;(null==_0x482e10||_0x482e10>_0xef0b95['length'])&&(_0x482e10=_0xef0b95[_0x513157(0x317)]);for(var _0x289f23=0x0,_0x48e258=new Array(_0x482e10);_0x289f23<_0x482e10;_0x289f23++)_0x48e258[_0x289f23]=_0xef0b95[_0x289f23];return _0x48e258;}function _0x564523(){var _0x593357=a0_0x3813;throw new TypeError(_0x593357(0x1f2));}function _0x545f1d(_0x3c8dfa,_0x52f77d){var _0x3ef0f1=a0_0x3813,_0x594f46='undefined'!=typeof Symbol&&_0x3c8dfa[Symbol['iterator']]||_0x3c8dfa[_0x3ef0f1(0x393)];if(!_0x594f46){if(Array[_0x3ef0f1(0x2eb)](_0x3c8dfa)||(_0x594f46=_0x40d2d3(_0x3c8dfa))||_0x52f77d&&_0x3c8dfa&&_0x3ef0f1(0x358)==typeof _0x3c8dfa[_0x3ef0f1(0x317)]){_0x594f46&&(_0x3c8dfa=_0x594f46);var _0x352977=0x0,_0x3371d3=function(){};return{'s':_0x3371d3,'n':function(){var _0x55ca28=_0x3ef0f1;return _0x352977>=_0x3c8dfa[_0x55ca28(0x317)]?{'done':!0x0}:{'done':!0x1,'value':_0x3c8dfa[_0x352977++]};},'e':function(_0x4e8011){throw _0x4e8011;},'f':_0x3371d3};}throw new TypeError('Invalid\\x20attempt\\x20to\\x20iterate\\x20non-iterable\\x20instance.\\x0aIn\\x20order\\x20to\\x20be\\x20iterable,\\x20non-array\\x20objects\\x20must\\x20have\\x20a\\x20[Symbol.iterator]()\\x20method.');}var _0x330ad6,_0x4d56b3=!0x0,_0x5f58f0=!0x1;return{'s':function(){var _0xce4e4b=_0x3ef0f1;_0x594f46=_0x594f46[_0xce4e4b(0x2e8)](_0x3c8dfa);},'n':function(){var _0x3457e0=_0x3ef0f1,_0x4b2c5b=_0x594f46[_0x3457e0(0x210)]();return _0x4d56b3=_0x4b2c5b[_0x3457e0(0x38c)],_0x4b2c5b;},'e':function(_0x5e2753){_0x5f58f0=!0x0,_0x330ad6=_0x5e2753;},'f':function(){var _0x384c3f=_0x3ef0f1;try{_0x4d56b3||null==_0x594f46[_0x384c3f(0x297)]||_0x594f46[_0x384c3f(0x297)]();}finally{if(_0x5f58f0)throw _0x330ad6;}}};}var _0x10f6f1=void 0x0!==_0x10f6f1?_0x10f6f1:{};function _0x5a6491(_0x13b58f){return _0x106d56['apply'](this,arguments);}function _0x106d56(){var _0x20e2f7=a0_0x3813;return _0x106d56=_0x45b068(_0xc2bb1b()['mark'](function _0x309978(_0x11e454){var _0x51ec4a,_0xecb4a8,_0x328456,_0x2c43be,_0x3486ea,_0xcaf5c6,_0x5e4f18,_0x3c057d,_0x1ec9cb,_0x4efb83,_0x434813,_0x31ffa9,_0x3ffbc4,_0x3bce52,_0x1d584c,_0x46524e,_0x2b8208,_0x3818e3,_0x22a01d,_0x1539e4,_0x18f68a,_0x4ccc13,_0x1dd6b9,_0x14fe1e,_0x4ddf7f,_0x4f714d,_0x3d9f3a,_0x304619,_0x2b141b,_0x13f08b,_0x1d093f,_0x3481f5,_0x367792,_0x2ee177,_0x2cefa7,_0x8ba076,_0x2b8643,_0x9583a4,_0x1b5efa,_0x113ae6,_0x27cf02,_0x4407dc,_0x47314c,_0x30f15e,_0x5db0e2,_0x4d5bce,_0x288cef;return _0xc2bb1b()['wrap'](function(_0x341afe){var _0x302c4e=a0_0x3813;for(;;)switch(_0x341afe['prev']=_0x341afe[_0x302c4e(0x210)]){case 0x0:_0x4ccc13=function(_0x4516b3){var _0x14b01e=_0x302c4e;for(var _0xadf489=0x0,_0x51be97=0x0,_0x20c077=0x0;_0x20c077<_0x4516b3[_0x14b01e(0x317)];_0x20c077++){var _0x43a94a=_0x4516b3[_0x14b01e(0x385)](_0x20c077),_0x58f1b4=(_0xadf489<<0x6|_0x51be97>>>0x1a)>>>0x0,_0x459f5d=_0x51be97<<0x6>>>0x0,_0x162c7c=_0x459f5d+_0x43a94a>>>0x0;_0x58f1b4=_0x58f1b4+(_0x162c7c<_0x459f5d?0x1:0x0)>>>0x0;var _0x4ffc93=(_0x459f5d=_0x162c7c)+(_0x43a94a<<0xe>>>0x0)>>>0x0;_0x58f1b4=_0x58f1b4+(_0x4ffc93<_0x459f5d?0x1:0x0)>>>0x0,_0x51be97=_0x459f5d=_0x4ffc93;var _0x15cc8a=0xfc000000&(_0xadf489=_0x58f1b4);0x0!==_0x15cc8a&&(_0x51be97=(_0x51be97^_0x15cc8a>>>0x10)>>>0x0,_0xadf489=(0x3ffffff&_0xadf489)>>>0x0);}return(_0xadf489>>>0x0)[_0x14b01e(0x374)](0x10)['padStart'](0x8,'0')+(_0x51be97>>>0x0)['toString'](0x10)[_0x14b01e(0x220)](0x8,'0');},_0x2b8208=function(_0x779b3e,_0x54546d){return _0x779b3e();},_0x46524e=function(_0x2d7e3f){var _0x5d09eb=_0x302c4e;if(_0x4efb83>0x0){var _0xfea626=Math[_0x5d09eb(0x302)](_0x2d7e3f[_0x5d09eb(0x3ab)]-_0x4efb83);_0x4efb83=0x0,_0x5e4f18[_0x5d09eb(0x33c)](_0xfea626),_0x5e4f18[_0x5d09eb(0x317)]>0x3&&_0x5e4f18['shift'](),window[_0x2c43be]=_0x5e4f18[_0x5d09eb(0x2e2)]('&'),Math['abs'](_0xfea626-_0x434813)<0x5&&_0x31ffa9++,_0x434813=_0xfea626;}},_0x1d584c=function(_0x1c446d,_0xe9bf58){var _0x4b9ca9=_0x302c4e,_0x4e585e=_0xe9bf58?_0x1c446d[_0x4b9ca9(0x235)][0x0]:_0x1c446d,_0x992970=[];_0x992970[_0x4b9ca9(0x33c)](_0x1c446d[_0x4b9ca9(0x313)]?0x0:0x1),_0x992970[_0x4b9ca9(0x33c)](_0xe9bf58?_0x1c446d[_0x4b9ca9(0x235)]['length']:0x1),_0x3ffbc4++,_0x992970[_0x4b9ca9(0x33c)](_0x3ffbc4),_0x992970[_0x4b9ca9(0x33c)](_0x31ffa9),_0x992970[_0x4b9ca9(0x33c)](_0x3bce52);var _0x2d9c4d=_0x4e585e&&null!=_0x4e585e['radiusY']?parseFloat(_0x4e585e['radiusY']['toFixed'](0x4)):-0x1;_0x992970[_0x4b9ca9(0x33c)](_0x2d9c4d),window[_0x3486ea]=_0x992970[_0x4b9ca9(0x2e2)]('&');var _0x236cce=Math[_0x4b9ca9(0x302)](_0x4e585e[_0x4b9ca9(0x232)]),_0x30e0fa=Math['round'](_0x4e585e[_0x4b9ca9(0x38e)]);_0xcaf5c6['push'](_0x236cce+'_'+_0x30e0fa),_0xcaf5c6['length']>0x3&&_0xcaf5c6[_0x4b9ca9(0x238)](),window[_0x328456]=_0xcaf5c6[_0x4b9ca9(0x2e2)]('&'),_0x4efb83=_0x1c446d[_0x4b9ca9(0x3ab)];},_0x51ec4a='FF','TT',_0xecb4a8='NS','CA',_0x328456=_0x302c4e(0x277),_0x2c43be='uycvb',_0x3486ea='rhvcg',_0xcaf5c6=[],_0x5e4f18=[],_0x3c057d=_0x302c4e(0x2b3)in window,_0x1ec9cb=_0x3c057d&&navigator[_0x302c4e(0x270)]>0x0,_0x4efb83=0x0,_0x434813=0x0,_0x31ffa9=0x1,_0x3ffbc4=0x0,_0x3bce52=0x0,_0x328456 in window||(window[_0x328456]=_0x51ec4a),_0x3486ea in window||(window[_0x3486ea]=_0x51ec4a);try{_0x1ec9cb?(document[_0x302c4e(0x2b0)](_0x302c4e(0x3ae),function(_0x4127c2){_0x1d584c(_0x4127c2,_0x1ec9cb);},!0x0),document['addEventListener']('touchend',function(_0x282ca9){_0x46524e(_0x282ca9);},!0x0),document[_0x302c4e(0x2b0)]('touchmove',function(_0x3b7e69){_0x3bce52++;},!0x0)):(document[_0x302c4e(0x2b0)]('mousedown',function(_0x3993f0){_0x1d584c(_0x3993f0,_0x1ec9cb);},!0x0),document['addEventListener']('mouseup',function(_0x1791d2){_0x46524e(_0x1791d2);},!0x0));}catch(_0x319e49){window[_0x328456]=_0x319e49[_0x302c4e(0x22a)];}return _0x3818e3=function(){var _0x16423f=_0x302c4e,_0x5a324e=document[_0x16423f(0x371)](_0x16423f(0x2a5));return!(!_0x5a324e[_0x16423f(0x2b2)]||!_0x5a324e[_0x16423f(0x2b2)]('2d'));},_0x22a01d=function(){var _0x573b4d=_0x302c4e,_0x2bf79c=document['createElement']('canvas'),_0x4268df=null;try{_0x4268df=_0x2bf79c[_0x573b4d(0x2b2)]('webgl')||_0x2bf79c[_0x573b4d(0x2b2)]('experimental-webgl');}catch(_0x914ecc){}return _0x4268df||(_0x4268df=null),_0x4268df;},_0x1539e4=function(_0x50cce7){var _0x5903cb=_0x302c4e;if(_0x50cce7){var _0x88e512=_0x50cce7[_0x5903cb(0x389)]('WEBGL_lose_context');null!=_0x88e512&&_0x88e512['loseContext']();}},_0x18f68a=function(_0x24aa8b){var _0x2a066a=_0x302c4e,_0x445bad,_0x339df9,_0x1fc8cb,_0x1428ff='';for(_0x445bad=0x0,_0x339df9=(_0x24aa8b+='')[_0x2a066a(0x317)];_0x445bad<_0x339df9;_0x445bad++)_0x1428ff+=(_0x1fc8cb=_0x24aa8b[_0x2a066a(0x385)](_0x445bad)['toString'](0x10))[_0x2a066a(0x317)]<0x2?'0'+_0x1fc8cb:_0x1fc8cb;return _0x1428ff;},_0x1dd6b9=function(_0x65513e,_0xf924fd){var _0x2c5472=_0x302c4e;if(Array[_0x2c5472(0x2b7)][_0x2c5472(0x340)]&&_0x65513e[_0x2c5472(0x340)]===Array[_0x2c5472(0x2b7)][_0x2c5472(0x340)])_0x65513e[_0x2c5472(0x340)](_0xf924fd);else{if(_0x65513e['length']===+_0x65513e['length']){for(var _0x262260=0x0,_0x2ab771=_0x65513e[_0x2c5472(0x317)];_0x262260<_0x2ab771;_0x262260++)_0xf924fd(_0x65513e[_0x262260],_0x262260,_0x65513e);}else{for(var _0x437f81 in _0x65513e)_0x65513e[_0x2c5472(0x215)](_0x437f81)&&_0xf924fd(_0x65513e[_0x437f81],_0x437f81,_0x65513e);}}},_0x14fe1e={'appName':function(){var _0x54fa09=_0x302c4e;if(navigator['appName'])return navigator[_0x54fa09(0x290)];},'platform':function(){var _0x5ee5b4=_0x302c4e;if(navigator[_0x5ee5b4(0x26c)])return navigator['platform'];},'canvasId':(function(){var _0x3b80e8=_0x45b068(_0xc2bb1b()['mark'](function _0x16d4e0(){var _0xed525c=a0_0x3813,_0x2e576b,_0x373f97,_0x54a460,_0x5b7219;return _0xc2bb1b()[_0xed525c(0x2ad)](function(_0x588af2){var _0x3f2726=_0xed525c;for(;;)switch(_0x588af2[_0x3f2726(0x378)]=_0x588af2[_0x3f2726(0x210)]){case 0x0:if(!_0x3818e3()){_0x588af2[_0x3f2726(0x210)]=0x29;break;}if((_0x2e576b=document[_0x3f2726(0x371)](_0x3f2726(0x2a5)))['width']=0x7d0,_0x2e576b[_0x3f2726(0x25c)]=0xc8,_0x2e576b['style'][_0x3f2726(0x279)]=_0x3f2726(0x223),(_0x373f97=_0x2e576b['getContext']('2d'))[_0x3f2726(0x36f)](0x0,0x0,0xa,0xa),_0x373f97['rect'](0x2,0x2,0x6,0x6),_0x373f97[_0x3f2726(0x3b6)]=_0x3f2726(0x2a0),_0x373f97['fillStyle']='#f60',_0x373f97[_0x3f2726(0x3bc)](0x7d,0x1,0x3e,0x14),_0x373f97[_0x3f2726(0x281)]=_0x3f2726(0x25b),_0x373f97[_0x3f2726(0x1eb)]=_0x3f2726(0x399),_0x373f97[_0x3f2726(0x2d6)](_0x3f2726(0x293),0x2,0xf),_0x373f97['fillStyle']='rgba(102,\\x20204,\\x200,\\x200.2)',_0x373f97[_0x3f2726(0x1eb)]=_0x3f2726(0x3bb),_0x373f97['fillText']('Cwm\\x20fjordbank\\x20glyphs\\x20vext\\x20quiz,\\x20\ud83d\ude03',0x4,0x2d),_0x373f97[_0x3f2726(0x20c)]=_0x3f2726(0x2c4),_0x373f97['fillStyle']='rgb(255,0,255)',_0x373f97[_0x3f2726(0x3b3)](),_0x373f97[_0x3f2726(0x28e)](0x32,0x32,0x32,0x0,0x2*Math['PI'],!0x0),_0x373f97['closePath'](),_0x373f97['fill'](),_0x373f97[_0x3f2726(0x281)]=_0x3f2726(0x214),_0x373f97[_0x3f2726(0x3b3)](),_0x373f97['arc'](0x64,0x32,0x32,0x0,0x2*Math['PI'],!0x0),_0x373f97[_0x3f2726(0x348)](),_0x373f97[_0x3f2726(0x379)](),_0x373f97[_0x3f2726(0x281)]=_0x3f2726(0x26f),_0x373f97[_0x3f2726(0x3b3)](),_0x373f97[_0x3f2726(0x28e)](0x4b,0x64,0x32,0x0,0x2*Math['PI'],!0x0),_0x373f97[_0x3f2726(0x348)](),_0x373f97[_0x3f2726(0x379)](),_0x373f97['fillStyle']=_0x3f2726(0x312),_0x373f97[_0x3f2726(0x28e)](0x4b,0x4b,0x4b,0x0,0x2*Math['PI'],!0x0),_0x373f97[_0x3f2726(0x28e)](0x4b,0x4b,0x19,0x0,0x2*Math['PI'],!0x0),_0x373f97['fill']('evenodd'),!_0x2e576b[_0x3f2726(0x27a)]){_0x588af2[_0x3f2726(0x210)]=0x29;break;}return _0x54a460=_0x2e576b['toDataURL']()[_0x3f2726(0x29e)](_0x3f2726(0x2da),''),_0x5b7219=atob(_0x54a460),_0x588af2['abrupt'](_0x3f2726(0x297),_0x18f68a(_0x5b7219[_0x3f2726(0x2a1)](-0x10,-0xc)));case 0x29:return _0x588af2[_0x3f2726(0x366)](_0x3f2726(0x297),_0x51ec4a);case 0x2a:case'end':return _0x588af2[_0x3f2726(0x229)]();}},_0x16d4e0);}));return function(){var _0x1aa874=a0_0x3813;return _0x3b80e8[_0x1aa874(0x2b6)](this,arguments);};}()),'webglId':(function(){var _0x1dac8d=_0x302c4e,_0x53b068=_0x45b068(_0xc2bb1b()[_0x1dac8d(0x319)](function _0x5db9a3(){var _0x5a08a5=_0x1dac8d,_0x17086f,_0x4cd68c,_0x50de90,_0x233bc4,_0x3fd9f1,_0x323891,_0x343ee8,_0x4d44f7,_0x59d375,_0x21b8d8,_0x4b006b,_0x13ea62,_0x1163a0;return _0xc2bb1b()[_0x5a08a5(0x2ad)](function(_0x224624){var _0x44f3e7=_0x5a08a5;for(;;)switch(_0x224624[_0x44f3e7(0x378)]=_0x224624['next']){case 0x0:if(_0x3818e3()){_0x224624['next']=0x2;break;}return _0x224624[_0x44f3e7(0x366)](_0x44f3e7(0x297),[_0xecb4a8,_0xecb4a8,_0xecb4a8]);case 0x2:if(_0x17086f=_0x22a01d(),!(!!window[_0x44f3e7(0x2ce)]&&!!_0x17086f)){_0x224624[_0x44f3e7(0x210)]=0x49;break;}if(_0x4cd68c=function(_0x741693){var _0xdeaf67=_0x44f3e7;return _0x17086f[_0xdeaf67(0x227)](0x0,0x0,0x0,0x1),_0x17086f[_0xdeaf67(0x2be)](_0x17086f[_0xdeaf67(0x20f)]),_0x17086f['depthFunc'](_0x17086f[_0xdeaf67(0x325)]),_0x17086f[_0xdeaf67(0x38a)](_0x17086f['COLOR_BUFFER_BIT']|_0x17086f['DEPTH_BUFFER_BIT']),'['+_0x741693[0x0]+',\\x20'+_0x741693[0x1]+']';},_0x50de90=function(_0x220ca1){var _0x16830d=_0x44f3e7,_0x4d39a3=_0x220ca1['getExtension']('EXT_texture_filter_anisotropic')||_0x220ca1[_0x16830d(0x389)]('WEBKIT_EXT_texture_filter_anisotropic')||_0x220ca1[_0x16830d(0x389)]('MOZ_EXT_texture_filter_anisotropic');if(_0x4d39a3){var _0x1c8dd7=_0x220ca1['getParameter'](_0x4d39a3[_0x16830d(0x307)]);return 0x0===_0x1c8dd7&&(_0x1c8dd7=0x2),_0x1c8dd7;}return null;},_0x17086f=_0x22a01d()){_0x224624[_0x44f3e7(0x210)]=0xa;break;}return _0x224624[_0x44f3e7(0x366)](_0x44f3e7(0x297),null);case 0xa:_0x233bc4=[],_0x44f3e7(0x328),_0x44f3e7(0x2e6),_0x3fd9f1=_0x17086f[_0x44f3e7(0x3ba)](),_0x17086f['bindBuffer'](_0x17086f[_0x44f3e7(0x2cf)],_0x3fd9f1),_0x323891=new Float32Array([-0.2,-0.9,0x0,0.4,-0.26,0x0,0x0,0.732134444,0x0]),_0x17086f[_0x44f3e7(0x267)](_0x17086f['ARRAY_BUFFER'],_0x323891,_0x17086f['STATIC_DRAW']),_0x3fd9f1[_0x44f3e7(0x27d)]=0x3,_0x3fd9f1[_0x44f3e7(0x291)]=0x3,_0x343ee8=_0x17086f[_0x44f3e7(0x23e)](),_0x4d44f7=_0x17086f[_0x44f3e7(0x255)](_0x17086f[_0x44f3e7(0x3a6)]),_0x17086f[_0x44f3e7(0x2f5)](_0x4d44f7,_0x44f3e7(0x328)),_0x17086f[_0x44f3e7(0x332)](_0x4d44f7),_0x59d375=_0x17086f[_0x44f3e7(0x255)](_0x17086f[_0x44f3e7(0x23d)]),_0x17086f[_0x44f3e7(0x2f5)](_0x59d375,_0x44f3e7(0x2e6)),_0x17086f[_0x44f3e7(0x332)](_0x59d375),_0x17086f[_0x44f3e7(0x2bb)](_0x343ee8,_0x4d44f7),_0x17086f[_0x44f3e7(0x2bb)](_0x343ee8,_0x59d375),_0x17086f[_0x44f3e7(0x263)](_0x343ee8),_0x17086f[_0x44f3e7(0x35b)](_0x343ee8),_0x343ee8[_0x44f3e7(0x2f4)]=_0x17086f['getAttribLocation'](_0x343ee8,'attrVertex'),_0x343ee8[_0x44f3e7(0x324)]=_0x17086f[_0x44f3e7(0x3ac)](_0x343ee8,'uniformOffset'),_0x17086f['enableVertexAttribArray'](_0x343ee8[_0x44f3e7(0x1ef)]),_0x17086f[_0x44f3e7(0x289)](_0x343ee8[_0x44f3e7(0x2f4)],_0x3fd9f1[_0x44f3e7(0x27d)],_0x17086f[_0x44f3e7(0x2cb)],!0x1,0x0,0x0),_0x17086f[_0x44f3e7(0x21c)](_0x343ee8['offsetUniform'],0x1,0x1),_0x17086f[_0x44f3e7(0x2e1)](_0x17086f[_0x44f3e7(0x2fb)],0x0,_0x3fd9f1[_0x44f3e7(0x291)]);try{_0x233bc4[_0x44f3e7(0x33c)](_0x17086f['canvas'][_0x44f3e7(0x27a)]());}catch(_0xb11fa8){}_0x233bc4[_0x44f3e7(0x33c)]((_0x17086f[_0x44f3e7(0x38f)]()||[])[_0x44f3e7(0x2e2)](';')),_0x233bc4[_0x44f3e7(0x33c)](_0x4cd68c(_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x2cc)]))),_0x233bc4[_0x44f3e7(0x33c)](_0x4cd68c(_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x31b)]))),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x20b)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x36c)]()[_0x44f3e7(0x2f1)]?_0x44f3e7(0x261):'no'),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x226)])),_0x233bc4['push'](_0x17086f['getParameter'](_0x17086f[_0x44f3e7(0x305)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x2c8)])),_0x233bc4[_0x44f3e7(0x33c)](_0x50de90(_0x17086f)),_0x233bc4['push'](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x3a7)])),_0x233bc4['push'](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x326)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f['MAX_FRAGMENT_UNIFORM_VECTORS'])),_0x233bc4['push'](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x34b)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f['MAX_TEXTURE_IMAGE_UNITS'])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x3a3)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f['getParameter'](_0x17086f['MAX_VARYING_VECTORS'])),_0x233bc4['push'](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f['MAX_VERTEX_ATTRIBS'])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x3b5)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x382)])),_0x233bc4[_0x44f3e7(0x33c)](_0x4cd68c(_0x17086f['getParameter'](_0x17086f[_0x44f3e7(0x205)]))),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f['getParameter'](_0x17086f[_0x44f3e7(0x37a)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x2ca)])),_0x233bc4['push'](_0x17086f['getParameter'](_0x17086f['SHADING_LANGUAGE_VERSION'])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f['getParameter'](_0x17086f[_0x44f3e7(0x357)])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f['VENDOR'])),_0x233bc4[_0x44f3e7(0x33c)](_0x17086f[_0x44f3e7(0x2fd)](_0x17086f[_0x44f3e7(0x27c)])),_0x21b8d8=_0x51ec4a,_0x4b006b=_0x51ec4a;try{(_0x13ea62=_0x17086f['getExtension'](_0x44f3e7(0x2f8)))&&(_0x21b8d8=_0x17086f[_0x44f3e7(0x2fd)](_0x13ea62[_0x44f3e7(0x341)]),_0x233bc4[_0x44f3e7(0x33c)](_0x21b8d8),_0x4b006b=_0x17086f[_0x44f3e7(0x2fd)](_0x13ea62[_0x44f3e7(0x219)]),_0x233bc4[_0x44f3e7(0x33c)](_0x4b006b));}catch(_0x789d71){}if(_0x17086f['getShaderPrecisionFormat']){_0x224624[_0x44f3e7(0x210)]=0x45;break;}return _0x1539e4(_0x17086f),_0x224624[_0x44f3e7(0x366)]('return',_0x233bc4);case 0x45:return _0x1dd6b9(['FLOAT','INT'],function(_0x225156){var _0xd6ed10=_0x44f3e7;_0x1dd6b9(['VERTEX',_0xd6ed10(0x247)],function(_0x15730e){var _0x2127e0=_0xd6ed10;_0x1dd6b9([_0x2127e0(0x224),_0x2127e0(0x356),_0x2127e0(0x32e)],function(_0xd58423){var _0x532266=_0x2127e0;_0x1dd6b9([_0x532266(0x25d),_0x532266(0x370),_0x532266(0x344)],function(_0x4da0af){var _0x1fe91c=_0x532266,_0x4e3e8d=_0x17086f[_0x1fe91c(0x21e)](_0x17086f[_0x15730e+_0x1fe91c(0x2d2)],_0x17086f[_0xd58423+'_'+_0x225156])[_0x4da0af];_0x1fe91c(0x25d)!==_0x4da0af&&(_0x4da0af=_0x1fe91c(0x2a3)+_0x4da0af);var _0xe0d1e2=[_0x1fe91c(0x264),_0x15730e[_0x1fe91c(0x259)](),'\\x20shader\\x20',_0xd58423[_0x1fe91c(0x259)](),'\\x20',_0x225156['toLowerCase'](),'\\x20',_0x4da0af,':',_0x4e3e8d][_0x1fe91c(0x2e2)]('');_0x233bc4[_0x1fe91c(0x33c)](_0xe0d1e2);});});});}),_0x1539e4(_0x17086f),_0x1163a0=_0x2b8208(function(){var _0x472427=_0x44f3e7;return _0x4ccc13(_0x233bc4[_0x472427(0x2e2)]('::'));}),_0x224624[_0x44f3e7(0x366)](_0x44f3e7(0x297),[_0x1163a0,_0x21b8d8,_0x4b006b]);case 0x49:return _0x1539e4(_0x17086f),_0x224624[_0x44f3e7(0x366)](_0x44f3e7(0x297),[_0x51ec4a,_0x51ec4a,_0x51ec4a]);case 0x4b:case _0x44f3e7(0x3b1):return _0x224624[_0x44f3e7(0x229)]();}},_0x5db9a3);}));return function(){return _0x53b068['apply'](this,arguments);};}()),'audioId':function(){var _0x1ee872=_0x302c4e,_0x25e2af=0x3e8;if(navigator[_0x1ee872(0x22c)][_0x1ee872(0x274)](/OS 11.+Version\\/11.+Safari/))return _0x51ec4a;var _0x408f6f=window[_0x1ee872(0x21b)]||window[_0x1ee872(0x30f)];if(null==_0x408f6f)return _0x51ec4a;var _0x578423=new _0x408f6f(0x1,0x434a90,0xac44),_0x4ef3be=_0x578423[_0x1ee872(0x2a6)]();_0x4ef3be[_0x1ee872(0x24b)]='triangle',_0x4ef3be[_0x1ee872(0x31a)][_0x1ee872(0x275)](0x2710,_0x578423[_0x1ee872(0x283)]);var _0x532edc=_0x578423[_0x1ee872(0x278)]();return _0x1dd6b9([[_0x1ee872(0x211),-0x32],[_0x1ee872(0x287),0x28],[_0x1ee872(0x234),0xc],[_0x1ee872(0x25f),-0x14],[_0x1ee872(0x2d0),0x0],['release',0.25]],function(_0x593a60){var _0x2e213e=_0x1ee872;void 0x0!==_0x532edc[_0x593a60[0x0]]&&_0x2e213e(0x26a)==typeof _0x532edc[_0x593a60[0x0]]['setValueAtTime']&&_0x532edc[_0x593a60[0x0]]['setValueAtTime'](_0x593a60[0x1],_0x578423[_0x2e213e(0x283)]);}),_0x4ef3be[_0x1ee872(0x208)](_0x532edc),_0x532edc['connect'](_0x578423[_0x1ee872(0x31c)]),_0x4ef3be[_0x1ee872(0x335)](0x0),_0x578423[_0x1ee872(0x346)](),new Promise(function(_0x5f5b17,_0xc13732){var _0x2f4461=_0x1ee872,_0x1be248=setTimeout(function(){var _0x191ef3=a0_0x3813;_0x578423[_0x191ef3(0x216)]=function(){},_0x578423=null,_0x5f5b17('TT');},_0x25e2af);_0x578423[_0x2f4461(0x216)]=function(_0x547a8e){var _0x1900d9=_0x2f4461,_0x3fee57;try{clearTimeout(_0x1be248),_0x3fee57=_0x547a8e['renderedBuffer'][_0x1900d9(0x320)](0x0)['slice'](0x1194,0x1388)[_0x1900d9(0x311)](function(_0x39b733,_0x2398ef){var _0x24e82e=_0x1900d9;return _0x39b733+Math[_0x24e82e(0x203)](_0x2398ef);},0x0)[_0x1900d9(0x374)](),_0x4ef3be[_0x1900d9(0x292)](),_0x532edc['disconnect']();}catch(_0x394dac){_0xc13732(_0x394dac);}_0x5f5b17(_0x3fee57);};});},'userAgent':function(){var _0xa83557=_0x302c4e;if(navigator['userAgent']){var _0x48df48=navigator[_0xa83557(0x22c)];return _0x48df48[_0xa83557(0x317)]>0xa0&&(_0x48df48=_0x48df48[_0xa83557(0x26e)](0x0,0xa0)+_0xa83557(0x2dc)),_0x48df48;}},'host':function(){var _0x1fd438=_0x302c4e;return location[_0x1fd438(0x24f)];},'flashEnabled':function(){},'cookieEnabled':function(){var _0xb211f9=_0x302c4e;return navigator[_0xb211f9(0x2a9)]?0x0:0x1;},'navigationStart':function(){var _0x54437e=_0x302c4e,_0xd461a4=_0x51ec4a;return performance&&(_0xd461a4=Math[_0x54437e(0x2d3)](performance[_0x54437e(0x368)])),_0xd461a4;},'referer':function(){if(document['referrer'])return document['referrer'];},'screenRes':function(){var _0x811e5a=_0x302c4e;return window[_0x811e5a(0x39d)][_0x811e5a(0x25c)]+'*'+window[_0x811e5a(0x39d)][_0x811e5a(0x269)];},'initTime':function(){},'currentTime':function(){var _0x2ba614=_0x302c4e;return new Date()[_0x2ba614(0x29d)]();},'timezone':function(){var _0xe98a73=_0x302c4e;return Intl[_0xe98a73(0x375)]()[_0xe98a73(0x36e)]()[_0xe98a73(0x2e0)];},'vebgl_vendor':function(){var _0xcb74=_0x302c4e;if(navigator[_0xcb74(0x314)])return navigator['vendor'];},'language':function(){if(navigator['languages'])return navigator['languages'];},'available_resolution':function(){var _0xc9a926=_0x302c4e;return window[_0xc9a926(0x39d)]['availHeight']+'*'+window[_0xc9a926(0x39d)][_0xc9a926(0x257)];},'mimeTypes':function(){var _0x57e030=_0x302c4e;for(var _0x5f5369=[],_0x3f25b0=0x0;_0x3f25b0<navigator['mimeTypes']['length'];_0x3f25b0++){var _0x2197e6=navigator[_0x57e030(0x28b)][_0x3f25b0];_0x5f5369[_0x57e030(0x33c)]([_0x2197e6[_0x57e030(0x284)],_0x2197e6['type'],_0x2197e6[_0x57e030(0x3b9)]]['join'](','));}return _0x5f5369;},'hlct':function(){var _0x457582=_0x302c4e;return/HeadlessChrome/[_0x457582(0x34c)](navigator[_0x457582(0x22c)])?'1':'0';},'wdt':function(){var _0x43fb43=_0x302c4e;return navigator[_0x43fb43(0x296)]?'1':'0';},'debugTest':function(){var _0x4a51a0=_0x302c4e;try{return window[_0x4a51a0(0x217)]-window[_0x4a51a0(0x37d)]>0xa0||window[_0x4a51a0(0x248)]-window[_0x4a51a0(0x206)]>0xa0?'1':'0';}catch(_0x5cc10e){return'CA';}},'lrt':function(){var _0x1b17f1=_0x302c4e;return navigator['languages']&&0x0!==navigator[_0x1b17f1(0x200)]['length']?'0':'1';},'lsId':function(){var _0x4be6b0=_0x302c4e,_0x17e8dc=_0x4be6b0(0x380),_0x5bd34a=_0xecb4a8;try{localStorage&&(_0x5bd34a=localStorage[_0x4be6b0(0x383)](_0x17e8dc),_0x5bd34a||(_0x5bd34a=_0x11e454||_0x4be6b0(0x299),localStorage[_0x4be6b0(0x337)](_0x17e8dc,_0x5bd34a)));}catch(_0xd1e6f6){}return _0x5bd34a;},'colorDepth':function(){var _0x47a493=_0x302c4e;return window[_0x47a493(0x39d)][_0x47a493(0x22d)]||_0x51ec4a;},'pct':function(){var _0x3d5cef=_0x302c4e;return'object'==(_0x3d5cef(0x2b8)==typeof process?_0x3d5cef(0x2b8):_0xb71d86(process))?'1':'0';},'nodejsTest':function(){var _0x165251=_0x302c4e;return _0x165251(0x2b8)!=typeof global||navigator['userAgent'][_0x165251(0x1f9)](_0x165251(0x2c5))?'1':'0';},'touchCheck':function(){var _0x5108d8=_0x302c4e,_0x45f3d9=0x0,_0x22a021='1';void 0x0!==navigator['maxTouchPoints']?_0x45f3d9=navigator[_0x5108d8(0x270)]:void 0x0!==navigator[_0x5108d8(0x2c1)]&&(_0x45f3d9=navigator[_0x5108d8(0x2c1)]);try{document['createEvent'](_0x5108d8(0x2d5)),_0x22a021='0';}catch(_0x3a8705){}return _0x22a021+(_0x3c057d?'0':'1')+_0x45f3d9;},'androidGlobalParamCheck':function(){var _0x4be0a2=_0x302c4e;return _0x4be0a2(0x2df)in window?'0':'1';}},_0x4ddf7f=_0x14fe1e['audioId'](),_0x4f714d=_0x2b8208(_0x14fe1e[_0x302c4e(0x2b5)]),_0x3d9f3a=_0x2b8208(_0x14fe1e['webglId']),_0x304619=_0x14fe1e[_0x302c4e(0x290)](),_0x2b141b=_0x14fe1e[_0x302c4e(0x26c)](),_0x13f08b=_0x14fe1e[_0x302c4e(0x22c)](),_0x1d093f=_0x14fe1e[_0x302c4e(0x397)](),_0x3481f5=_0x14fe1e[_0x302c4e(0x34d)](),_0x367792=_0x14fe1e[_0x302c4e(0x242)](),_0x2ee177=_0x14fe1e[_0x302c4e(0x345)](),_0x2cefa7=_0x14fe1e[_0x302c4e(0x350)](),_0x8ba076=_0x14fe1e[_0x302c4e(0x363)](),_0x2b8643=_0x14fe1e[_0x302c4e(0x2a9)](),_0x9583a4=_0x14fe1e[_0x302c4e(0x28a)](),_0x1b5efa=_0x14fe1e[_0x302c4e(0x1f7)](),_0x113ae6=Date[_0x302c4e(0x2e3)](),_0x27cf02=_0x1d093f+_0x3481f5+_0x367792+_0x2ee177+_0x2cefa7,_0x4407dc=_0x8ba076+_0x1b5efa+_0x2b8643+_0x9583a4,_0x47314c=_0x2b8208(_0x14fe1e[_0x302c4e(0x1fc)]),_0x30f15e=_0x14fe1e[_0x302c4e(0x22d)](),_0x5db0e2=_0x14fe1e[_0x302c4e(0x24f)](),_0x4d5bce=_0x14fe1e[_0x302c4e(0x333)](),_0x288cef=[_0x304619,_0x2b141b,_0x30f15e,_0x13f08b,_0x27cf02,_0x5db0e2,_0x4407dc,_0x113ae6,_0x4d5bce,'8',_0x47314c],_0x341afe[_0x302c4e(0x366)](_0x302c4e(0x297),new Promise(function(_0x157dba,_0x4978e9){var _0x341241=_0x302c4e;Promise['all']([_0x3d9f3a,_0x4f714d,_0x4ddf7f])['then'](function(_0x5e8109){var _0x520309=a0_0x3813,_0x31247d=_0x5e8109[0x0],_0x581a9c=_0x31247d[0x0];_0x288cef[_0x520309(0x33c)](_0x581a9c);var _0x58c22f=_0x31247d[0x2];_0x288cef[_0x520309(0x33c)](_0x58c22f);var _0x31384b=_0x5e8109[0x1];_0x288cef['push'](_0x31384b);var _0x299828=_0x5e8109[0x2];_0x288cef[_0x520309(0x33c)](Date['now']());var _0x8aed1d='::'[_0x520309(0x329)](_0x31384b,'::')['concat'](_0x581a9c,'::')[_0x520309(0x329)](_0x299828,'::')[_0x520309(0x329)](_0x58c22f),_0x1a509a=_0x4ccc13(_0x8aed1d);_0x288cef[_0x520309(0x33c)](_0x1a509a),_0x157dba(_0x288cef[_0x520309(0x2e2)]('::'));})[_0x341241(0x20e)](function(_0x379fcb){var _0x63722e=_0x341241;for(_0x288cef[_0x63722e(0x33c)](_0x63722e(0x252)+_0x379fcb['message']);_0x288cef[_0x63722e(0x317)]<0x10;)_0x288cef['push']('CA');_0x157dba(_0x288cef['join']('::'));});}));case 0x35:case _0x302c4e(0x3b1):return _0x341afe[_0x302c4e(0x229)]();}},_0x309978);})),_0x106d56[_0x20e2f7(0x2b6)](this,arguments);}!(function(){var _0x87b29c=a0_0x3813,_0x1e913f=_0x87b29c(0x2b8)!=typeof globalThis?globalThis:_0x87b29c(0x2b8)!=typeof window?window:_0x87b29c(0x2b8)!=typeof self?self:this;function _0x28f79e(){var _0x5c1b42=_0x87b29c;return void 0x0!==_0x10f6f1?_0x10f6f1:(_0x1e913f['Module']||(_0x1e913f['Module']={}),_0x1e913f[_0x5c1b42(0x3a4)]);}_0x1e913f[_0x87b29c(0x2c9)]=_0x1e913f[_0x87b29c(0x2c9)]||{},_0x1e913f[_0x87b29c(0x2c9)][_0x87b29c(0x2a7)]=function(_0x274859){var _0x4779c8=_0x87b29c,_0x240cc7=_0x28f79e();if(_0x4779c8(0x26a)!=typeof _0x240cc7[_0x4779c8(0x212)]){if(_0x4779c8(0x26a)==typeof _0x240cc7[_0x4779c8(0x2e5)]){var _0x39e2a8=lengthBytesUTF8(_0x274859)+0x1,_0x17eefa=_malloc(_0x39e2a8);stringToUTF8(_0x274859,_0x17eefa,_0x39e2a8),_0x240cc7['_collect_callback'](_0x17eefa),_free(_0x17eefa);}}else _0x240cc7[_0x4779c8(0x212)](_0x4779c8(0x37f),null,['string'],[_0x274859]);},_0x28f79e()['__run_env_collect']=function(_0x1bef9e){var _0x1ffa55=_0x87b29c;_0x5a6491(_0x1bef9e)[_0x1ffa55(0x32d)](function(_0x5b0ce3){var _0x2eab54=_0x1ffa55;_0x1e913f[_0x2eab54(0x2c9)]['cbcb'](_0x5b0ce3);})[_0x1ffa55(0x20e)](function(_0x488724){var _0x5044b2=_0x1ffa55;console['log']('ec\\x20error'+_0x488724[_0x5044b2(0x22a)]),_0x1e913f[_0x5044b2(0x2c9)][_0x5044b2(0x2a7)](_0x488724[_0x5044b2(0x22a)]);});};}());var _0x4886ba=Object[_0x4ffc81(0x202)]({},_0x10f6f1),_0x2372f9=_0x4ffc81(0x28f)==(_0x4ffc81(0x2b8)==typeof wx?'undefined':_0xb71d86(wx))&&'object'===(_0x4ffc81(0x2b8)==typeof WXWebAssembly?_0x4ffc81(0x2b8):_0xb71d86(WXWebAssembly));_0x4ffc81(0x28f)===('undefined'==typeof WebAssembly?_0x4ffc81(0x2b8):_0xb71d86(WebAssembly))||_0x4ffc81(0x2b8)==typeof WXWebAssembly||_0xb71d86(WXWebAssembly);var _0x1fd16b='object'===(_0x4ffc81(0x2b8)==typeof WebAssembly?_0x4ffc81(0x2b8):_0xb71d86(WebAssembly))?WebAssembly:_0x4ffc81(0x28f)===(_0x4ffc81(0x2b8)==typeof WXWebAssembly?_0x4ffc81(0x2b8):_0xb71d86(WXWebAssembly))?WXWebAssembly:{};if(!_0x2372f9&&'undefined'!=typeof window&&!window[_0x4ffc81(0x22b)]){var _0x6431da=window['eval'],_0x330500=function(_0xb29599){var _0x1246d9=_0x4ffc81;try{return _0x6431da(_0xb29599);}catch(_0x5de19a){return _0x10f6f1[_0x1246d9(0x2bd)](_0x1246d9(0x2d9)+_0x5de19a[_0x1246d9(0x22a)]+'_'+_0x5de19a[_0x1246d9(0x36b)]),-0x1;}}['bind'](null);_0x330500['toString']=_0x6431da[_0x4ffc81(0x374)],Object[_0x4ffc81(0x3a2)](window,_0x4ffc81(0x22b),{'value':_0x330500});}var _0x15861d='';'undefined'!=typeof document&&document[_0x4ffc81(0x24e)]&&(_0x15861d=document[_0x4ffc81(0x24e)][_0x4ffc81(0x2d4)]),_0x15861d=0x0!==_0x15861d[_0x4ffc81(0x213)](_0x4ffc81(0x367))?_0x15861d['substr'](0x0,_0x15861d[_0x4ffc81(0x29e)](/[?#].*/,'')['lastIndexOf']('/')+0x1):'',_0x10f6f1[_0x4ffc81(0x323)]='',_0x10f6f1[_0x4ffc81(0x2bd)]=function(_0x27c9ed,_0x17299){var _0xcd3670=_0x4ffc81;_0x10f6f1[_0xcd3670(0x323)][_0xcd3670(0x1f9)](_0x27c9ed)&&(_0x27c9ed=_0x27c9ed[_0xcd3670(0x26e)](0x0,0xa));var _0x35bf4f=_0x17299?_0x17299+_0x27c9ed:_0x27c9ed;_0x10f6f1[_0xcd3670(0x323)][_0xcd3670(0x1f9)](_0x35bf4f)||(_0x10f6f1['errorMsg']=_0x10f6f1[_0xcd3670(0x323)]+'_'+_0x35bf4f);};var _0x572938,_0x204075=_0x10f6f1[_0x4ffc81(0x384)]||console[_0x4ffc81(0x343)][_0x4ffc81(0x327)](console),_0x30b297=_0x10f6f1[_0x4ffc81(0x2bd)]||console['warn'][_0x4ffc81(0x327)](console);if(Object[_0x4ffc81(0x202)](_0x10f6f1,_0x4886ba),_0x4886ba=null,_0x10f6f1[_0x4ffc81(0x2c0)]&&_0x10f6f1[_0x4ffc81(0x2c0)],_0x10f6f1[_0x4ffc81(0x2a4)]&&_0x10f6f1[_0x4ffc81(0x2a4)],_0x10f6f1[_0x4ffc81(0x2e9)]&&_0x10f6f1[_0x4ffc81(0x2e9)],_0x10f6f1[_0x4ffc81(0x2fa)]&&(_0x572938=_0x10f6f1[_0x4ffc81(0x2fa)]),_0x10f6f1['noExitRuntime'],'object'===(_0x4ffc81(0x2b8)==typeof WebAssembly?'undefined':_0xb71d86(WebAssembly))){var _0x289c3b,_0x2db944,_0x81561b,_0x35309b,_0x2a3c39=function(_0x20acf5){return _0x10f6f1['_'+_0x20acf5];},_0x25006e=function(_0x45a032,_0x175026,_0x440cdd,_0x189bd1,_0x4f3130){var _0x4eb051=_0x4ffc81,_0x3399fe={'string':function(_0x5137fc){var _0x3032fd=a0_0x3813,_0x4d8a81=0x0;if(null!=_0x5137fc&&0x0!==_0x5137fc){var _0x546b65=0x1+(_0x5137fc[_0x3032fd(0x317)]<<0x2);_0x4d8a81=_0xefacd3(_0x546b65),_0x380570(_0x5137fc,_0x4d8a81,_0x546b65);}return _0x4d8a81;},'array':function(_0x428a92){var _0xafc888=_0xefacd3(_0x428a92['length']);return _0x3021d6(_0x428a92,_0xafc888),_0xafc888;}},_0x4749d9=_0x2a3c39(_0x45a032),_0x21df2f=[],_0x312062=0x0;if(_0x189bd1)for(var _0x25bbdd=0x0;_0x25bbdd<_0x189bd1[_0x4eb051(0x317)];_0x25bbdd++){var _0xa3a636=_0x3399fe[_0x440cdd[_0x25bbdd]];_0xa3a636?(0x0===_0x312062&&(_0x312062=_0x45d462()),_0x21df2f[_0x25bbdd]=_0xa3a636(_0x189bd1[_0x25bbdd])):_0x21df2f[_0x25bbdd]=_0x189bd1[_0x25bbdd];}var _0x2c26d1=_0x4749d9[_0x4eb051(0x2b6)](null,_0x21df2f);return _0x2c26d1=function(_0x27f5c4){return 0x0!==_0x312062&&_0x44f681(_0x312062),function(_0x4a8698){var _0x1037b4=a0_0x3813;return'string'===_0x175026?_0x251a70(_0x4a8698):_0x1037b4(0x209)===_0x175026?Boolean(_0x4a8698):_0x4a8698;}(_0x27f5c4);}(_0x2c26d1);},_0x1fc42f=function(_0x3e2fe5,_0x2979b0,_0x5787da){var _0x571fa6=_0x4ffc81;for(var _0x2b3698=_0x2979b0+_0x5787da,_0x2fe13e=_0x2979b0;_0x3e2fe5[_0x2fe13e]&&!(_0x2fe13e>=_0x2b3698);)++_0x2fe13e;if(_0x2fe13e-_0x2979b0>0x10&&_0x3e2fe5[_0x571fa6(0x2e7)]&&_0x4e7c22)return _0x4e7c22[_0x571fa6(0x1ed)](_0x3e2fe5[_0x571fa6(0x240)](_0x2979b0,_0x2fe13e));for(var _0x4cb461='';_0x2979b0<_0x2fe13e;){var _0x567063=_0x3e2fe5[_0x2979b0++];if(0x80&_0x567063){var _0x4c945d=0x3f&_0x3e2fe5[_0x2979b0++];if(0xc0!=(0xe0&_0x567063)){var _0x147943=0x3f&_0x3e2fe5[_0x2979b0++];if((_0x567063=0xe0==(0xf0&_0x567063)?(0xf&_0x567063)<<0xc|_0x4c945d<<0x6|_0x147943:(0x7&_0x567063)<<0x12|_0x4c945d<<0xc|_0x147943<<0x6|0x3f&_0x3e2fe5[_0x2979b0++])<0x10000)_0x4cb461+=String[_0x571fa6(0x35e)](_0x567063);else{var _0x386e20=_0x567063-0x10000;_0x4cb461+=String['fromCharCode'](0xd800|_0x386e20>>0xa,0xdc00|0x3ff&_0x386e20);}}else _0x4cb461+=String[_0x571fa6(0x35e)]((0x1f&_0x567063)<<0x6|_0x4c945d);}else _0x4cb461+=String[_0x571fa6(0x35e)](_0x567063);}return _0x4cb461;},_0x251a70=function(_0x105ff5,_0x188b22){return _0x105ff5?_0x1fc42f(_0x81561b,_0x105ff5,_0x188b22):'';},_0x380570=function(_0xc76438,_0x495f07,_0x2b8794){return function(_0x2bdad1,_0x57d868,_0x1d3634,_0x458ee7){var _0x4d8cd4=a0_0x3813;if(!(_0x458ee7>0x0))return 0x0;for(var _0x4548f3=_0x1d3634,_0x4af374=_0x1d3634+_0x458ee7-0x1,_0x5dd96d=0x0;_0x5dd96d<_0x2bdad1['length'];++_0x5dd96d){var _0x27c452=_0x2bdad1[_0x4d8cd4(0x385)](_0x5dd96d);if(_0x27c452>=0xd800&&_0x27c452<=0xdfff&&(_0x27c452=0x10000+((0x3ff&_0x27c452)<<0xa)|0x3ff&_0x2bdad1[_0x4d8cd4(0x385)](++_0x5dd96d)),_0x27c452<=0x7f){if(_0x1d3634>=_0x4af374)break;_0x57d868[_0x1d3634++]=_0x27c452;}else{if(_0x27c452<=0x7ff){if(_0x1d3634+0x1>=_0x4af374)break;_0x57d868[_0x1d3634++]=0xc0|_0x27c452>>0x6,_0x57d868[_0x1d3634++]=0x80|0x3f&_0x27c452;}else{if(_0x27c452<=0xffff){if(_0x1d3634+0x2>=_0x4af374)break;_0x57d868[_0x1d3634++]=0xe0|_0x27c452>>0xc,_0x57d868[_0x1d3634++]=0x80|_0x27c452>>0x6&0x3f,_0x57d868[_0x1d3634++]=0x80|0x3f&_0x27c452;}else{if(_0x1d3634+0x3>=_0x4af374)break;_0x57d868[_0x1d3634++]=0xf0|_0x27c452>>0x12,_0x57d868[_0x1d3634++]=0x80|_0x27c452>>0xc&0x3f,_0x57d868[_0x1d3634++]=0x80|_0x27c452>>0x6&0x3f,_0x57d868[_0x1d3634++]=0x80|0x3f&_0x27c452;}}}}return _0x57d868[_0x1d3634]=0x0,_0x1d3634-_0x4548f3;}(_0xc76438,_0x81561b,_0x495f07,_0x2b8794);},_0x3021d6=function(_0x5f08eb,_0x50929c){var _0x3c8e6b=_0x4ffc81;_0x2db944[_0x3c8e6b(0x249)](_0x5f08eb,_0x50929c);},_0x240c31=function(_0x236c0e){var _0x5393e0=_0x4ffc81;_0x4205b7[_0x5393e0(0x2a8)](_0x236c0e);},_0x2e465e=function(_0x319f16){var _0x426063=_0x4ffc81;_0x4c34fb[_0x426063(0x2a8)](_0x319f16);},_0x2f6b00=function(_0x46add4){var _0x4ade95=_0x4ffc81;_0x10f6f1['onAbort']&&_0x10f6f1[_0x4ade95(0x37c)](_0x46add4),_0x30b297(_0x46add4=_0x4ade95(0x360)+_0x46add4+')'),_0x397541=!0x0;},_0x5ef1cd=function(_0x441ead){var _0x3dc17c=_0x4ffc81;return _0x441ead[_0x3dc17c(0x372)](_0x2dfa76);},_0x34b42a=function(_0x57e700){var _0x20724b=_0x4ffc81;try{if(_0x57e700==_0xfcda5&&_0x572938)return new Uint8Array(_0x572938);var _0xf6e483=_0x2642f5(_0x57e700);if(_0xf6e483)return _0xf6e483;throw _0x20724b(0x266);}catch(_0x5b86f8){_0x2f6b00(_0x5b86f8);}},_0x69e6cf=function(_0x145cba){var _0x3c94fc=_0x4ffc81;for(;_0x145cba[_0x3c94fc(0x317)]>0x0;)_0x145cba[_0x3c94fc(0x238)]()(_0x10f6f1);},_0x2642f5=function(_0x8479c){var _0x356e4d=_0x4ffc81;if(_0x5ef1cd(_0x8479c))return function(_0x4a7d2d){var _0x593e84=a0_0x3813;try{for(var _0x4bae9a=_0x52ad1b(_0x4a7d2d),_0x135a3d=new Uint8Array(_0x4bae9a['length']),_0x3eebdd=0x0;_0x3eebdd<_0x4bae9a[_0x593e84(0x317)];++_0x3eebdd)_0x135a3d[_0x3eebdd]=_0x4bae9a[_0x593e84(0x385)](_0x3eebdd);return _0x135a3d;}catch(_0x166457){return _0x30b297('Converting\\x20base64\\x20string\\x20to\\x20bytes\\x20failed.'),new Uint8Array(0x0);}}(_0x8479c[_0x356e4d(0x2a1)](_0x2dfa76[_0x356e4d(0x317)]));},_0x35588b=function(_0x1c14d9){return _0xefacd3(_0x1c14d9);},_0x273695=function(_0x229a58){var _0x22de84=_0x4ffc81;function _0x31ba2d(){var _0x419b1a=a0_0x3813;_0xb831f||(_0xb831f=!0x0,_0x10f6f1['calledRun']=!0x0,_0x397541||(_0x69e6cf(_0x37a8f9),_0x10f6f1['isInitRuntime']=!0x0,_0x10f6f1['onRuntimeInitialized']&&_0x10f6f1[_0x419b1a(0x20d)](),(function(){var _0x2e28bc=_0x419b1a;if(_0x10f6f1[_0x2e28bc(0x35f)]){for('function'==typeof _0x10f6f1[_0x2e28bc(0x35f)]&&(_0x10f6f1[_0x2e28bc(0x35f)]=[_0x10f6f1['postRun']]);_0x10f6f1[_0x2e28bc(0x35f)][_0x2e28bc(0x317)];)_0x2e465e(_0x10f6f1[_0x2e28bc(0x35f)][_0x2e28bc(0x238)]());}_0x69e6cf(_0x4c34fb);}())));}_0x420f64>0x0||(!(function(){var _0x3c4b58=a0_0x3813;if(_0x10f6f1['preRun']){for(_0x3c4b58(0x26a)==typeof _0x10f6f1[_0x3c4b58(0x347)]&&(_0x10f6f1[_0x3c4b58(0x347)]=[_0x10f6f1['preRun']]);_0x10f6f1['preRun'][_0x3c4b58(0x317)];)_0x240c31(_0x10f6f1['preRun'][_0x3c4b58(0x238)]());}_0x69e6cf(_0x4205b7);}()),_0x420f64>0x0||(_0x10f6f1[_0x22de84(0x35a)]?(_0x10f6f1[_0x22de84(0x35a)]('Running...'),setTimeout(function(){setTimeout(function(){var _0x21cea0=a0_0x3813;_0x10f6f1[_0x21cea0(0x35a)]('');},0x1),_0x31ba2d();},0x1)):_0x31ba2d()));},_0x397541=!0x1,_0x4e7c22='undefined'!=typeof TextDecoder?new TextDecoder(_0x4ffc81(0x330)):void 0x0;_0x10f6f1[_0x4ffc81(0x30d)];var _0xfcda5,_0x4205b7=[],_0x37a8f9=[],_0x4c34fb=[],_0x420f64=0x0,_0xacd9fc=null,_0x4f42d4=null,_0x2dfa76='data:application/octet-stream;base64,';_0x5ef1cd(_0xfcda5=_0x4ffc81(0x33e))||(_0x3ce34c=_0xfcda5,_0xfcda5=_0x10f6f1[_0x4ffc81(0x1ff)]?_0x10f6f1['locateFile'](_0x3ce34c,_0x15861d):_0x15861d+_0x3ce34c);var _0x470c39=[null,[],[]],_0x52ad1b=_0x4ffc81(0x26a)==typeof atob?atob:function(_0x47832a){var _0x41cd7f=_0x4ffc81,_0x7e2bb9,_0x19acab,_0x3a75c2,_0x315e5d,_0x399e0d,_0x428381,_0x391e50=_0x41cd7f(0x32f),_0x44f858='',_0x39186c=0x0;_0x47832a=_0x47832a['replace'](/[^A-Za-z0-9\\+\\/\\=]/g,'');do{_0x7e2bb9=_0x391e50[_0x41cd7f(0x213)](_0x47832a['charAt'](_0x39186c++))<<0x2|(_0x315e5d=_0x391e50[_0x41cd7f(0x213)](_0x47832a[_0x41cd7f(0x349)](_0x39186c++)))>>0x4,_0x19acab=(0xf&_0x315e5d)<<0x4|(_0x399e0d=_0x391e50[_0x41cd7f(0x213)](_0x47832a[_0x41cd7f(0x349)](_0x39186c++)))>>0x2,_0x3a75c2=(0x3&_0x399e0d)<<0x6|(_0x428381=_0x391e50['indexOf'](_0x47832a['charAt'](_0x39186c++))),_0x44f858+=String[_0x41cd7f(0x35e)](_0x7e2bb9),0x40!==_0x399e0d&&(_0x44f858+=String[_0x41cd7f(0x35e)](_0x19acab)),0x40!==_0x428381&&(_0x44f858+=String[_0x41cd7f(0x35e)](_0x3a75c2));}while(_0x39186c<_0x47832a['length']);return _0x44f858;},_0x5c998c={'c':function(){var _0x41b159=_0x4ffc81;return Date[_0x41b159(0x2e3)]();},'d':function(_0x549dbe,_0x1f0c36,_0x2e403c){_0x81561b['copyWithin'](_0x549dbe,_0x1f0c36,_0x1f0c36+_0x2e403c);},'a':function(_0x14bf34){return _0x2372f9?-0x1:0x0|window['bspMr'](_0x251a70(_0x14bf34));},'b':function(_0x5a69ad,_0x46247c,_0x590a74,_0x53379d){var _0x1e304d=_0x4ffc81;for(var _0x559615,_0x2da790,_0x6e35fb,_0x3bee4e=0x0,_0x4f0daa=0x0;_0x4f0daa<_0x590a74;_0x4f0daa++){var _0x18b44d=_0x35309b[_0x46247c>>0x2],_0x5ecb0b=_0x35309b[_0x46247c+0x4>>0x2];_0x46247c+=0x8;for(var _0x1294f5=0x0;_0x1294f5<_0x5ecb0b;_0x1294f5++)_0x559615=_0x5a69ad,_0x2da790=_0x81561b[_0x18b44d+_0x1294f5],_0x6e35fb=void 0x0,_0x6e35fb=_0x470c39[_0x559615],0x0===_0x2da790||0xa===_0x2da790?((0x1===_0x559615?_0x204075:_0x30b297)(_0x1fc42f(_0x6e35fb,0x0)),_0x6e35fb[_0x1e304d(0x317)]=0x0):_0x6e35fb['push'](_0x2da790);_0x3bee4e+=_0x5ecb0b;}return _0x35309b[_0x53379d>>0x2]=_0x3bee4e,0x0;},'e':function(){var _0x183123=_0x4ffc81;if(_0x2372f9)return'wx_gfs';var _0x19f361,_0x53c3c0=[],_0x191775=[];try{var _0x24371c=new Error()[_0x183123(0x36b)],_0x1a529c=(_0x24371c+='')[_0x183123(0x310)]('\\x0a');if(_0x1a529c[_0x183123(0x317)]>0x6)for(var _0x118674=0x6;_0x118674<_0x1a529c['length']&&_0x191775[_0x183123(0x317)]<0x18;_0x118674++){var _0x4f785b=_0x1a529c[_0x118674][_0x183123(0x29e)]('https://','')[_0x183123(0x26e)](_0x1a529c[_0x118674][_0x183123(0x213)]('at\\x20')+0x3,_0x1a529c[_0x118674][_0x183123(0x213)]('at\\x20')+0x8);_0x191775['push'](_0x4f785b);}else _0x191775['push']('SE');}catch(_0x2e1215){_0x191775[_0x183123(0x33c)]('CA');}_0x53c3c0[_0x183123(0x33c)](_0x191775[_0x183123(0x2e2)]('$'));try{_0x19f361=window[_0x183123(0x217)]-window[_0x183123(0x37d)]>0xa0||window[_0x183123(0x248)]-window[_0x183123(0x206)]>0xa0?'1':'0';}catch(_0x1720c9){_0x19f361='CA';}_0x53c3c0[_0x183123(0x33c)]([_0x19f361,window[_0x183123(0x3bd)]][_0x183123(0x2e2)]('&'));var _0x4caf5f=window[_0x183123(0x277)];_0x53c3c0[_0x183123(0x33c)](_0x4caf5f||'RF'),_0x183123(0x2b8)!=typeof performance&&_0x183123(0x26a)==typeof performance[_0x183123(0x2e3)]?_0x53c3c0['push'](Math[_0x183123(0x302)](performance['now']())):_0x53c3c0['push']('FF'),_0x53c3c0[_0x183123(0x33c)](window[_0x183123(0x2d1)]?window['uycvb']:'RF');try{var _0x3cbc86=_0x53c3c0[_0x183123(0x2e2)]('::'),_0x50fac6=function(_0x40350c){var _0x524b49=_0x183123;for(var _0x45e550=0x0,_0x140d47=0x0;_0x140d47<_0x40350c['length'];++_0x140d47){var _0x452caa=_0x40350c[_0x524b49(0x385)](_0x140d47);_0x452caa>=0xd800&&_0x452caa<=0xdfff&&(_0x452caa=0x10000+((0x3ff&_0x452caa)<<0xa)|0x3ff&_0x40350c[_0x524b49(0x385)](++_0x140d47)),_0x452caa<=0x7f?++_0x45e550:_0x45e550+=_0x452caa<=0x7ff?0x2:_0x452caa<=0xffff?0x3:0x4;}return _0x45e550;}(_0x3cbc86)+0x1,_0x24dfeb=_0x35588b(_0x50fac6);return _0x380570(_0x3cbc86,_0x24dfeb,_0x50fac6),_0x24dfeb;}catch(_0x29600e){return 0x0;}},'f':function(_0x3747a1){var _0x73da81=_0x4ffc81;'function'==typeof _0x10f6f1[_0x73da81(0x377)]&&_0x10f6f1[_0x73da81(0x377)](_0x251a70(_0x3747a1));}};!(function(){var _0x565614=_0x4ffc81,_0x2e32a0={'a':_0x5c998c};function _0x252acd(_0x19c63e,_0x4cc79d){var _0x384edd=a0_0x3813,_0x4aa377,_0x24ddb6,_0x4d7818=_0x19c63e[_0x384edd(0x35c)];_0x10f6f1[_0x384edd(0x21d)]=_0x4d7818,_0x289c3b=_0x10f6f1['asm']['g'],_0x4aa377=_0x289c3b['buffer'],_0x10f6f1[_0x384edd(0x256)]=_0x2db944=new Int8Array(_0x4aa377),_0x10f6f1[_0x384edd(0x246)]=new Int16Array(_0x4aa377),_0x10f6f1[_0x384edd(0x3a1)]=new Int32Array(_0x4aa377),_0x10f6f1[_0x384edd(0x20a)]=_0x81561b=new Uint8Array(_0x4aa377),_0x10f6f1['HEAPU16']=new Uint16Array(_0x4aa377),_0x10f6f1[_0x384edd(0x3aa)]=_0x35309b=new Uint32Array(_0x4aa377),_0x10f6f1[_0x384edd(0x276)]=new Float32Array(_0x4aa377),_0x10f6f1[_0x384edd(0x294)]=new Float64Array(_0x4aa377),_0x10f6f1['asm']['m'],_0x24ddb6=_0x10f6f1['asm']['h'],_0x37a8f9[_0x384edd(0x2a8)](_0x24ddb6),function(_0x26ade3){var _0x4aa155=_0x384edd;if(_0x420f64--,_0x10f6f1[_0x4aa155(0x2fc)]&&_0x10f6f1[_0x4aa155(0x2fc)](_0x420f64),0x0==_0x420f64&&(null!==_0xacd9fc&&(clearInterval(_0xacd9fc),_0xacd9fc=null),_0x4f42d4)){var _0x447255=_0x4f42d4;_0x4f42d4=null,_0x447255();}}();}function _0x38eaf5(_0x2cf479){var _0x4ca426=a0_0x3813;_0x252acd(_0x2cf479[_0x4ca426(0x37e)]);}function _0x31c97e(_0x30e7a3){var _0x2ddca6=a0_0x3813;return(_0x572938||_0x2ddca6(0x26a)!=typeof fetch?Promise['resolve']()[_0x2ddca6(0x32d)](function(){return _0x34b42a(_0xfcda5);}):fetch(_0xfcda5,{'credentials':'same-origin'})[_0x2ddca6(0x32d)](function(_0x1ae05f){var _0x3d1a37=_0x2ddca6;if(!_0x1ae05f['ok'])throw'failed\\x20to\\x20load\\x20wasm\\x20binary\\x20file\\x20at\\x20\\x27'+_0xfcda5+'\\x27';return _0x1ae05f[_0x3d1a37(0x1ee)]();})[_0x2ddca6(0x20e)](function(){return _0x34b42a(_0xfcda5);}))['then'](function(_0x3206b4){var _0x54aa6b=_0x2ddca6;return _0x1fd16b[_0x54aa6b(0x381)](_0x3206b4,_0x2e32a0);})[_0x2ddca6(0x32d)](function(_0x5f3629){return _0x5f3629;})[_0x2ddca6(0x32d)](_0x30e7a3,function(_0x374054){_0x30b297('failed\\x20to\\x20asynchronously\\x20prepare\\x20wasm:\\x20'+_0x374054),_0x2f6b00(_0x374054);});}if(_0x420f64++,_0x10f6f1[_0x565614(0x2fc)]&&_0x10f6f1[_0x565614(0x2fc)](_0x420f64),_0x10f6f1[_0x565614(0x391)])try{return _0x10f6f1['instantiateWasm'](_0x2e32a0,_0x252acd);}catch(_0x3c7e22){return _0x30b297(_0x565614(0x1fe)+_0x3c7e22),!0x1;}_0x572938||'function'!=typeof _0x1fd16b[_0x565614(0x2ef)]||_0x5ef1cd(_0xfcda5)||'function'!=typeof fetch?_0x31c97e(_0x38eaf5):fetch(_0xfcda5,{'credentials':_0x565614(0x2aa)})[_0x565614(0x32d)](function(_0x5773fb){var _0x200c20=_0x565614;return _0x1fd16b[_0x200c20(0x2ef)](_0x5773fb,_0x2e32a0)[_0x200c20(0x32d)](_0x38eaf5,function(_0x43d21d){var _0x514d03=_0x200c20;return _0x30b297(_0x514d03(0x3c0)+_0x43d21d),_0x30b297(_0x514d03(0x221)),_0x31c97e(_0x38eaf5);});});}()),_0x10f6f1[_0x4ffc81(0x2d8)]=function(){var _0x127a24=_0x4ffc81;return(_0x10f6f1[_0x127a24(0x2d8)]=_0x10f6f1['asm']['h'])['apply'](null,arguments);},_0x10f6f1[_0x4ffc81(0x2ff)]=function(){var _0x9af74f=_0x4ffc81;return(_0x10f6f1['_init_code']=_0x10f6f1[_0x9af74f(0x21d)]['i'])[_0x9af74f(0x2b6)](null,arguments);},_0x10f6f1[_0x4ffc81(0x230)]=function(){var _0xc67ced=_0x4ffc81;return(_0x10f6f1[_0xc67ced(0x230)]=_0x10f6f1[_0xc67ced(0x21d)]['j'])[_0xc67ced(0x2b6)](null,arguments);},_0x10f6f1[_0x4ffc81(0x2e5)]=function(){var _0x14ff7f=_0x4ffc81;return(_0x10f6f1[_0x14ff7f(0x2e5)]=_0x10f6f1[_0x14ff7f(0x21d)]['k'])['apply'](null,arguments);},_0x10f6f1[_0x4ffc81(0x3b0)]=function(){var _0xbf33ee=_0x4ffc81;return(_0x10f6f1[_0xbf33ee(0x3b0)]=_0x10f6f1['asm']['l'])['apply'](null,arguments);};var _0xb831f,_0x45d462=_0x10f6f1['stackSave']=function(){var _0x29070d=_0x4ffc81;return(_0x45d462=_0x10f6f1[_0x29070d(0x21f)]=_0x10f6f1[_0x29070d(0x21d)]['n'])[_0x29070d(0x2b6)](null,arguments);},_0x44f681=_0x10f6f1[_0x4ffc81(0x3be)]=function(){var _0x53b9c2=_0x4ffc81;return(_0x44f681=_0x10f6f1[_0x53b9c2(0x3be)]=_0x10f6f1['asm']['o'])[_0x53b9c2(0x2b6)](null,arguments);},_0xefacd3=_0x10f6f1[_0x4ffc81(0x243)]=function(){var _0x2bbac5=_0x4ffc81;return(_0xefacd3=_0x10f6f1['stackAlloc']=_0x10f6f1[_0x2bbac5(0x21d)]['p'])[_0x2bbac5(0x2b6)](null,arguments);};if(_0x10f6f1['ccall']=_0x25006e,_0x10f6f1[_0x4ffc81(0x207)]=function(_0x55fda0,_0x4c343c,_0x3d8e95,_0x44f3ba){var _0x1ddf6c=_0x4ffc81,_0x2fa423=(_0x3d8e95=_0x3d8e95||[])[_0x1ddf6c(0x376)](function(_0x563572){var _0x43ac0a=_0x1ddf6c;return _0x43ac0a(0x358)===_0x563572;});return _0x1ddf6c(0x24d)!==_0x4c343c&&_0x2fa423&&!_0x44f3ba?_0x2a3c39(_0x55fda0):function(){return _0x25006e(_0x55fda0,_0x4c343c,_0x3d8e95,arguments);};},_0x4f42d4=function _0x4535ad(){_0xb831f||_0x273695(),_0xb831f||(_0x4f42d4=_0x4535ad);},_0x10f6f1['run']=_0x273695,_0x10f6f1[_0x4ffc81(0x2af)]){for('function'==typeof _0x10f6f1[_0x4ffc81(0x2af)]&&(_0x10f6f1[_0x4ffc81(0x2af)]=[_0x10f6f1[_0x4ffc81(0x2af)]]);_0x10f6f1[_0x4ffc81(0x2af)][_0x4ffc81(0x317)]>0x0;)_0x10f6f1['preInit']['pop']()();}}function _0x431d8c(_0x28ff33,_0x2a89a2,_0xbb058b){var _0x4777c9=_0x4ffc81,_0x1f8b78,_0x3f6dff,_0x555c7d=_0x5c9c80(_0x28ff33,_0x417713(_0x2a89a2),_0xbb058b),_0x2438d1=[],_0x46f3eb=_0x545f1d(Object[_0x4777c9(0x364)](_0x555c7d)[_0x4777c9(0x280)]());try{for(_0x46f3eb['s']();!(_0x1f8b78=_0x46f3eb['n']())[_0x4777c9(0x38c)];){var _0x3ce7d4=_0x1f8b78[_0x4777c9(0x2f0)];_0x2438d1[_0x4777c9(0x33c)](_0x3ce7d4+(_0x555c7d[_0x3ce7d4]?'='+(_0x3f6dff=_0x555c7d[_0x3ce7d4],encodeURIComponent(_0x3f6dff['replace'](/(\\n|\\r)/g,''))):''));}}catch(_0x64f02){_0x46f3eb['e'](_0x64f02);}finally{_0x46f3eb['f']();}return _0x2438d1['join']('&');}function _0x417713(_0x5d6edd){var _0x35e985=_0x4ffc81;if(!_0x5d6edd)return{};var _0x41985f,_0x34a83b,_0x30ca8b,_0x580055={},_0x4b9cd3=_0x545f1d(new URLSearchParams(_0x5d6edd));try{for(_0x4b9cd3['s']();!(_0x41985f=_0x4b9cd3['n']())[_0x35e985(0x38c)];){var _0x3d3320=(_0x34a83b=_0x41985f[_0x35e985(0x2f0)],_0x30ca8b=0x2,_0x212657(_0x34a83b)||_0x58bd62(_0x34a83b,_0x30ca8b)||_0x40d2d3(_0x34a83b,_0x30ca8b)||_0x564523()),_0x41e745=_0x3d3320[0x0],_0x5edef3=_0x3d3320[0x1];_0x580055[_0x41e745]=decodeURIComponent(_0x5edef3);}}catch(_0x5aeafa){_0x4b9cd3['e'](_0x5aeafa);}finally{_0x4b9cd3['f']();}return _0x580055;}function _0x5c9c80(_0x1dbf2d,_0x21d02a,_0x57e610){var _0x344fed=_0x4ffc81,_0x14d951={};if(_0x344fed(0x28f)!=(_0x344fed(0x2b8)==typeof wx?_0x344fed(0x2b8):_0xb71d86(wx))&&(_0x1dbf2d instanceof FormData||_0x1dbf2d instanceof URLSearchParams)){var _0x5c8637,_0x2dc5af=_0x545f1d(_0x1dbf2d);try{for(_0x2dc5af['s']();!(_0x5c8637=_0x2dc5af['n']())['done'];){var _0xdf91b4=_0x5c8637[_0x344fed(0x2f0)];_0x344fed(0x24d)==typeof _0xdf91b4[0x1]&&(_0x14d951[_0xdf91b4[0x0]]=_0xdf91b4[0x1]);}}catch(_0x38c0ab){_0x2dc5af['e'](_0x38c0ab);}finally{_0x2dc5af['f']();}}else{if(_0x344fed(0x338)===_0x57e610)return _0x34cfc2(_0x34cfc2({},_0x1dbf2d),_0x21d02a);}return _0x34cfc2(_0x34cfc2({},_0x14d951),_0x21d02a);}function _0x1ddd15(_0x4b34fc,_0x1e34eb,_0x34c35d){var _0x227c4c=_0x4ffc81;return _0x4b34fc(_0x34c35d={'path':_0x1e34eb,'exports':{},'require':function(_0x28d29b,_0x3d7f26){var _0x14bd79=a0_0x3813;return _0x84b5(null==_0x3d7f26&&_0x34c35d[_0x14bd79(0x1f0)]);}},_0x34c35d[_0x227c4c(0x35c)]),_0x34c35d['exports'];}function _0x84b5(){throw new Error('Dynamic\\x20requires\\x20are\\x20not\\x20currently\\x20supported\\x20by\\x20@rollup/plugin-commonjs');}var _0x33de4d=_0x4c188e;function _0x4c188e(_0x46c414,_0xf291c7){var _0x2e46a2=_0x4ffc81;if(!_0x46c414)throw new Error(_0xf291c7||_0x2e46a2(0x244));}function _0x1250a5(_0x5c8189,_0x1af030){var _0x2b7f9c=_0x4ffc81;return 0xd800==(0xfc00&_0x5c8189[_0x2b7f9c(0x385)](_0x1af030))&&(!(_0x1af030<0x0||_0x1af030+0x1>=_0x5c8189['length'])&&0xdc00==(0xfc00&_0x5c8189[_0x2b7f9c(0x385)](_0x1af030+0x1)));}function _0x2ce10a(_0x1c66b7,_0x174c79){var _0x1d3a5f=_0x4ffc81;if(Array[_0x1d3a5f(0x2eb)](_0x1c66b7))return _0x1c66b7[_0x1d3a5f(0x2a1)]();if(!_0x1c66b7)return[];var _0x34ae86=[];if('string'==typeof _0x1c66b7){if(_0x174c79){if(_0x1d3a5f(0x1f6)===_0x174c79){for((_0x1c66b7=_0x1c66b7[_0x1d3a5f(0x29e)](/[^a-z0-9]+/gi,''))[_0x1d3a5f(0x317)]%0x2!=0x0&&(_0x1c66b7='0'+_0x1c66b7),_0x127844=0x0;_0x127844<_0x1c66b7[_0x1d3a5f(0x317)];_0x127844+=0x2)_0x34ae86[_0x1d3a5f(0x33c)](parseInt(_0x1c66b7[_0x127844]+_0x1c66b7[_0x127844+0x1],0x10));}}else for(var _0x332b3d=0x0,_0x127844=0x0;_0x127844<_0x1c66b7[_0x1d3a5f(0x317)];_0x127844++){var _0x21da45=_0x1c66b7[_0x1d3a5f(0x385)](_0x127844);_0x21da45<0x80?_0x34ae86[_0x332b3d++]=_0x21da45:_0x21da45<0x800?(_0x34ae86[_0x332b3d++]=_0x21da45>>0x6|0xc0,_0x34ae86[_0x332b3d++]=0x3f&_0x21da45|0x80):_0x1250a5(_0x1c66b7,_0x127844)?(_0x21da45=0x10000+((0x3ff&_0x21da45)<<0xa)+(0x3ff&_0x1c66b7[_0x1d3a5f(0x385)](++_0x127844)),_0x34ae86[_0x332b3d++]=_0x21da45>>0x12|0xf0,_0x34ae86[_0x332b3d++]=_0x21da45>>0xc&0x3f|0x80,_0x34ae86[_0x332b3d++]=_0x21da45>>0x6&0x3f|0x80,_0x34ae86[_0x332b3d++]=0x3f&_0x21da45|0x80):(_0x34ae86[_0x332b3d++]=_0x21da45>>0xc|0xe0,_0x34ae86[_0x332b3d++]=_0x21da45>>0x6&0x3f|0x80,_0x34ae86[_0x332b3d++]=0x3f&_0x21da45|0x80);}}else{for(_0x127844=0x0;_0x127844<_0x1c66b7[_0x1d3a5f(0x317)];_0x127844++)_0x34ae86[_0x127844]=0x0|_0x1c66b7[_0x127844];}return _0x34ae86;}function _0x3ea507(_0x4175e8){var _0x17e54d=_0x4ffc81;for(var _0x2c4a57='',_0x1bbe4e=0x0;_0x1bbe4e<_0x4175e8['length'];_0x1bbe4e++)_0x2c4a57+=_0x88cbfc(_0x4175e8[_0x1bbe4e][_0x17e54d(0x374)](0x10));return _0x2c4a57;}function _0x30e4ae(_0x48512f){return(_0x48512f>>>0x18|_0x48512f>>>0x8&0xff00|_0x48512f<<0x8&0xff0000|(0xff&_0x48512f)<<0x18)>>>0x0;}function _0x5f3200(_0x10ead8,_0xc1e4be){var _0x55ee5a=_0x4ffc81;for(var _0x561243='',_0x24c99d=0x0;_0x24c99d<_0x10ead8[_0x55ee5a(0x317)];_0x24c99d++){var _0x570e7b=_0x10ead8[_0x24c99d];_0x55ee5a(0x1f3)===_0xc1e4be&&(_0x570e7b=_0x30e4ae(_0x570e7b)),_0x561243+=_0x5e5af9(_0x570e7b[_0x55ee5a(0x374)](0x10));}return _0x561243;}function _0x88cbfc(_0xfa2ea0){var _0x3168f8=_0x4ffc81;return 0x1===_0xfa2ea0[_0x3168f8(0x317)]?'0'+_0xfa2ea0:_0xfa2ea0;}function _0x5e5af9(_0x577504){var _0x43c3fc=_0x4ffc81;return 0x7===_0x577504['length']?'0'+_0x577504:0x6===_0x577504[_0x43c3fc(0x317)]?'00'+_0x577504:0x5===_0x577504[_0x43c3fc(0x317)]?_0x43c3fc(0x2bc)+_0x577504:0x4===_0x577504[_0x43c3fc(0x317)]?'0000'+_0x577504:0x3===_0x577504['length']?'00000'+_0x577504:0x2===_0x577504['length']?_0x43c3fc(0x2c2)+_0x577504:0x1===_0x577504['length']?'0000000'+_0x577504:_0x577504;}function _0x42cc2c(_0x1411b7,_0x448463,_0x407174,_0x25f3ce){var _0x1bbe25=_0x4ffc81,_0x506299=_0x407174-_0x448463;_0x33de4d(_0x506299%0x4==0x0);for(var _0x661900=new Array(_0x506299/0x4),_0x3271a2=0x0,_0x439a3b=_0x448463;_0x3271a2<_0x661900[_0x1bbe25(0x317)];_0x3271a2++,_0x439a3b+=0x4){var _0xbd9537;_0xbd9537='big'===_0x25f3ce?_0x1411b7[_0x439a3b]<<0x18|_0x1411b7[_0x439a3b+0x1]<<0x10|_0x1411b7[_0x439a3b+0x2]<<0x8|_0x1411b7[_0x439a3b+0x3]:_0x1411b7[_0x439a3b+0x3]<<0x18|_0x1411b7[_0x439a3b+0x2]<<0x10|_0x1411b7[_0x439a3b+0x1]<<0x8|_0x1411b7[_0x439a3b],_0x661900[_0x3271a2]=_0xbd9537>>>0x0;}return _0x661900;}function _0x5ca61c(_0x33b3d9,_0x4e225d){var _0x1373a1=_0x4ffc81;for(var _0x9c8b3d=new Array(0x4*_0x33b3d9[_0x1373a1(0x317)]),_0x49d901=0x0,_0x480183=0x0;_0x49d901<_0x33b3d9[_0x1373a1(0x317)];_0x49d901++,_0x480183+=0x4){var _0xb8bd9f=_0x33b3d9[_0x49d901];_0x1373a1(0x39c)===_0x4e225d?(_0x9c8b3d[_0x480183]=_0xb8bd9f>>>0x18,_0x9c8b3d[_0x480183+0x1]=_0xb8bd9f>>>0x10&0xff,_0x9c8b3d[_0x480183+0x2]=_0xb8bd9f>>>0x8&0xff,_0x9c8b3d[_0x480183+0x3]=0xff&_0xb8bd9f):(_0x9c8b3d[_0x480183+0x3]=_0xb8bd9f>>>0x18,_0x9c8b3d[_0x480183+0x2]=_0xb8bd9f>>>0x10&0xff,_0x9c8b3d[_0x480183+0x1]=_0xb8bd9f>>>0x8&0xff,_0x9c8b3d[_0x480183]=0xff&_0xb8bd9f);}return _0x9c8b3d;}function _0x2c7294(_0x5510f4,_0x41026e){return _0x5510f4>>>_0x41026e|_0x5510f4<<0x20-_0x41026e;}function _0x4511ad(_0x54f8dc,_0x2efeaf){return _0x54f8dc<<_0x2efeaf|_0x54f8dc>>>0x20-_0x2efeaf;}function _0x5b9775(_0x3faa03,_0x4965bd){return _0x3faa03+_0x4965bd>>>0x0;}function _0xf8c67d(_0x527004,_0x28a1b4,_0x640fdc){return _0x527004+_0x28a1b4+_0x640fdc>>>0x0;}function _0x16b5ec(_0x1d8b56,_0xdccdc,_0x54b687,_0x24afac){return _0x1d8b56+_0xdccdc+_0x54b687+_0x24afac>>>0x0;}function _0x8cae0e(_0x333d79,_0x45bf7e,_0x2324f0,_0x85fb54,_0x23c069){return _0x333d79+_0x45bf7e+_0x2324f0+_0x85fb54+_0x23c069>>>0x0;}function _0x3b5850(_0x4b74bd,_0x3152bc,_0x3731d4,_0xdacaf5){var _0xd0660e=_0x4b74bd[_0x3152bc],_0x424896=_0xdacaf5+_0x4b74bd[_0x3152bc+0x1]>>>0x0,_0x3ff814=(_0x424896<_0xdacaf5?0x1:0x0)+_0x3731d4+_0xd0660e;_0x4b74bd[_0x3152bc]=_0x3ff814>>>0x0,_0x4b74bd[_0x3152bc+0x1]=_0x424896;}function _0x5f410c(_0x5420c1,_0x3eb9a8,_0x8831e1,_0x499562){return(_0x3eb9a8+_0x499562>>>0x0<_0x3eb9a8?0x1:0x0)+_0x5420c1+_0x8831e1>>>0x0;}function _0x4bfa87(_0x2205a0,_0x169574,_0x298e50,_0x4fd3e2){return _0x169574+_0x4fd3e2>>>0x0;}function _0x14323e(_0xa96ca8,_0x28c01b,_0x4a5edd,_0x30b708,_0x5ae71a,_0x249e3a,_0x451625,_0x17050d){var _0x28a85f=0x0,_0x4e6854=_0x28c01b;return _0x28a85f+=(_0x4e6854=_0x4e6854+_0x30b708>>>0x0)<_0x28c01b?0x1:0x0,_0x28a85f+=(_0x4e6854=_0x4e6854+_0x249e3a>>>0x0)<_0x249e3a?0x1:0x0,_0xa96ca8+_0x4a5edd+_0x5ae71a+_0x451625+(_0x28a85f+=(_0x4e6854=_0x4e6854+_0x17050d>>>0x0)<_0x17050d?0x1:0x0)>>>0x0;}function _0x17f62b(_0x4474b2,_0x2c3690,_0xeecb20,_0x561f11,_0x2fe1d7,_0x433347,_0x252a01,_0x3ef162){return _0x2c3690+_0x561f11+_0x433347+_0x3ef162>>>0x0;}function _0x3bca35(_0x3b0933,_0x30a4b4,_0x2a34b3,_0x5aaa41,_0x7005d7,_0x4a50df,_0x5ca11a,_0x1eb63b,_0x6e6621,_0x480eb8){var _0x40ea28=0x0,_0xe8c08=_0x30a4b4;return _0x40ea28+=(_0xe8c08=_0xe8c08+_0x5aaa41>>>0x0)<_0x30a4b4?0x1:0x0,_0x40ea28+=(_0xe8c08=_0xe8c08+_0x4a50df>>>0x0)<_0x4a50df?0x1:0x0,_0x40ea28+=(_0xe8c08=_0xe8c08+_0x1eb63b>>>0x0)<_0x1eb63b?0x1:0x0,_0x3b0933+_0x2a34b3+_0x7005d7+_0x5ca11a+_0x6e6621+(_0x40ea28+=(_0xe8c08=_0xe8c08+_0x480eb8>>>0x0)<_0x480eb8?0x1:0x0)>>>0x0;}function _0x55a578(_0x4b363e,_0x4afed8,_0x291ff2,_0x408b46,_0x56f68f,_0x2a34f1,_0x44f6ce,_0x204d93,_0x2e99c4,_0x129561){return _0x4afed8+_0x408b46+_0x2a34f1+_0x204d93+_0x129561>>>0x0;}function _0x1cd57f(_0x495bb7,_0xcddc2c,_0x376a3c){return(_0xcddc2c<<0x20-_0x376a3c|_0x495bb7>>>_0x376a3c)>>>0x0;}function _0x421915(_0x1b1ade,_0x1377e1,_0x36c565){return(_0x1b1ade<<0x20-_0x36c565|_0x1377e1>>>_0x36c565)>>>0x0;}function _0x5d83b2(_0x1f2d16,_0x3e7ee8,_0x592684){return _0x1f2d16>>>_0x592684;}function _0x26cd20(_0x17120b,_0x2f48b7,_0x3a704e){return(_0x17120b<<0x20-_0x3a704e|_0x2f48b7>>>_0x3a704e)>>>0x0;}_0x4c188e[_0x4ffc81(0x2db)]=function(_0x44948f,_0x4742d6,_0x153dd7){var _0x20e47d=_0x4ffc81;if(_0x44948f!=_0x4742d6)throw new Error(_0x153dd7||_0x20e47d(0x27f)+_0x44948f+_0x20e47d(0x336)+_0x4742d6);};var _0x37ee9a={'inherits':_0x4ffc81(0x26a)==typeof Object[_0x4ffc81(0x31d)]?function(_0xc38e0f,_0x33c4f9){var _0x38d5ef=_0x4ffc81;_0xc38e0f['super_']=_0x33c4f9,_0xc38e0f[_0x38d5ef(0x2b7)]=Object[_0x38d5ef(0x31d)](_0x33c4f9['prototype'],{'constructor':{'value':_0xc38e0f,'enumerable':!0x1,'writable':!0x0,'configurable':!0x0}});}:function(_0x19a680,_0x1491c5){var _0x3ad1f8=_0x4ffc81;_0x19a680[_0x3ad1f8(0x27e)]=_0x1491c5;var _0x43fa27=function(){};_0x43fa27[_0x3ad1f8(0x2b7)]=_0x1491c5[_0x3ad1f8(0x2b7)],_0x19a680[_0x3ad1f8(0x2b7)]=new _0x43fa27(),_0x19a680[_0x3ad1f8(0x2b7)][_0x3ad1f8(0x321)]=_0x19a680;},'toArray':_0x2ce10a,'toHex':_0x3ea507,'htonl':_0x30e4ae,'toHex32':_0x5f3200,'zero2':_0x88cbfc,'zero8':_0x5e5af9,'join32':_0x42cc2c,'split32':_0x5ca61c,'rotr32':_0x2c7294,'rotl32':_0x4511ad,'sum32':_0x5b9775,'sum32_3':_0xf8c67d,'sum32_4':_0x16b5ec,'sum32_5':_0x8cae0e,'sum64':_0x3b5850,'sum64_hi':_0x5f410c,'sum64_lo':_0x4bfa87,'sum64_4_hi':_0x14323e,'sum64_4_lo':_0x17f62b,'sum64_5_hi':_0x3bca35,'sum64_5_lo':_0x55a578,'rotr64_hi':_0x1cd57f,'rotr64_lo':_0x421915,'shr64_hi':_0x5d83b2,'shr64_lo':_0x26cd20};function _0x4f71e6(){var _0x50cea2=_0x4ffc81;this['pending']=null,this[_0x50cea2(0x388)]=0x0,this[_0x50cea2(0x265)]=this['constructor'][_0x50cea2(0x265)],this['outSize']=this[_0x50cea2(0x321)]['outSize'],this[_0x50cea2(0x353)]=this[_0x50cea2(0x321)][_0x50cea2(0x353)],this[_0x50cea2(0x396)]=this[_0x50cea2(0x321)][_0x50cea2(0x396)]/0x8,this[_0x50cea2(0x29c)]=_0x50cea2(0x39c),this[_0x50cea2(0x22f)]=this[_0x50cea2(0x265)]/0x8,this[_0x50cea2(0x231)]=this[_0x50cea2(0x265)]/0x20;}var _0x249b7c=_0x4f71e6;_0x4f71e6[_0x4ffc81(0x2b7)]['update']=function(_0x308feb,_0x45c405){var _0x34690f=_0x4ffc81;if(_0x308feb=_0x37ee9a[_0x34690f(0x1f5)](_0x308feb,_0x45c405),this[_0x34690f(0x2fe)]?this['pending']=this[_0x34690f(0x2fe)]['concat'](_0x308feb):this[_0x34690f(0x2fe)]=_0x308feb,this[_0x34690f(0x388)]+=_0x308feb[_0x34690f(0x317)],this[_0x34690f(0x2fe)][_0x34690f(0x317)]>=this[_0x34690f(0x22f)]){var _0x56e29f=(_0x308feb=this[_0x34690f(0x2fe)])[_0x34690f(0x317)]%this[_0x34690f(0x22f)];this['pending']=_0x308feb['slice'](_0x308feb[_0x34690f(0x317)]-_0x56e29f,_0x308feb[_0x34690f(0x317)]),0x0===this[_0x34690f(0x2fe)]['length']&&(this[_0x34690f(0x2fe)]=null),_0x308feb=_0x37ee9a[_0x34690f(0x2ee)](_0x308feb,0x0,_0x308feb[_0x34690f(0x317)]-_0x56e29f,this[_0x34690f(0x29c)]);for(var _0x5dae2e=0x0;_0x5dae2e<_0x308feb['length'];_0x5dae2e+=this[_0x34690f(0x231)])this[_0x34690f(0x262)](_0x308feb,_0x5dae2e,_0x5dae2e+this[_0x34690f(0x231)]);}return this;},_0x4f71e6['prototype']['digest']=function(_0x4bb24a){var _0x4bfac3=_0x4ffc81;return this['update'](this[_0x4bfac3(0x21a)]()),_0x33de4d(null===this[_0x4bfac3(0x2fe)]),this['_digest'](_0x4bb24a);},_0x4f71e6['prototype'][_0x4ffc81(0x21a)]=function(){var _0xddb4a5=_0x4ffc81,_0x280518=this[_0xddb4a5(0x388)],_0x2fc04e=this['_delta8'],_0x3c9274=_0x2fc04e-(_0x280518+this['padLength'])%_0x2fc04e,_0x2155e9=new Array(_0x3c9274+this['padLength']);_0x2155e9[0x0]=0x80;for(var _0x1e504c=0x1;_0x1e504c<_0x3c9274;_0x1e504c++)_0x2155e9[_0x1e504c]=0x0;if(_0x280518<<=0x3,_0xddb4a5(0x39c)===this[_0xddb4a5(0x29c)]){for(var _0x149d2c=0x8;_0x149d2c<this[_0xddb4a5(0x396)];_0x149d2c++)_0x2155e9[_0x1e504c++]=0x0;_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=_0x280518>>>0x18&0xff,_0x2155e9[_0x1e504c++]=_0x280518>>>0x10&0xff,_0x2155e9[_0x1e504c++]=_0x280518>>>0x8&0xff,_0x2155e9[_0x1e504c++]=0xff&_0x280518;}else{for(_0x2155e9[_0x1e504c++]=0xff&_0x280518,_0x2155e9[_0x1e504c++]=_0x280518>>>0x8&0xff,_0x2155e9[_0x1e504c++]=_0x280518>>>0x10&0xff,_0x2155e9[_0x1e504c++]=_0x280518>>>0x18&0xff,_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=0x0,_0x2155e9[_0x1e504c++]=0x0,_0x149d2c=0x8;_0x149d2c<this[_0xddb4a5(0x396)];_0x149d2c++)_0x2155e9[_0x1e504c++]=0x0;}return _0x2155e9;};var _0x368924={'BlockHash':_0x249b7c},_0xe59030=_0x37ee9a['rotr32'];function _0x6d715e(_0x26ad43,_0x1c132b,_0x3c15dc,_0x3d5e4c){return 0x0===_0x26ad43?_0x305af3(_0x1c132b,_0x3c15dc,_0x3d5e4c):0x1===_0x26ad43||0x3===_0x26ad43?_0x55fef4(_0x1c132b,_0x3c15dc,_0x3d5e4c):0x2===_0x26ad43?_0x51f34d(_0x1c132b,_0x3c15dc,_0x3d5e4c):void 0x0;}function _0x305af3(_0xebde57,_0x6e6222,_0x59c84e){return _0xebde57&_0x6e6222^~_0xebde57&_0x59c84e;}function _0x51f34d(_0x3e11a8,_0x5854b1,_0x39b502){return _0x3e11a8&_0x5854b1^_0x3e11a8&_0x39b502^_0x5854b1&_0x39b502;}function _0x55fef4(_0xa2ce2c,_0x4bd914,_0x27f32d){return _0xa2ce2c^_0x4bd914^_0x27f32d;}function _0x72c192(_0x347104){return _0xe59030(_0x347104,0x2)^_0xe59030(_0x347104,0xd)^_0xe59030(_0x347104,0x16);}function _0x11a1a0(_0x591392){return _0xe59030(_0x591392,0x6)^_0xe59030(_0x591392,0xb)^_0xe59030(_0x591392,0x19);}function _0x2ea439(_0x5c7cf6){return _0xe59030(_0x5c7cf6,0x7)^_0xe59030(_0x5c7cf6,0x12)^_0x5c7cf6>>>0x3;}function _0x405831(_0x4d1d33){return _0xe59030(_0x4d1d33,0x11)^_0xe59030(_0x4d1d33,0x13)^_0x4d1d33>>>0xa;}var _0x3a4d22={'ft_1':_0x6d715e,'ch32':_0x305af3,'maj32':_0x51f34d,'p32':_0x55fef4,'s0_256':_0x72c192,'s1_256':_0x11a1a0,'g0_256':_0x2ea439,'g1_256':_0x405831},_0x1085be=_0x37ee9a[_0x4ffc81(0x3b8)],_0x556184=_0x37ee9a[_0x4ffc81(0x29b)],_0x3a44be=_0x37ee9a[_0x4ffc81(0x26d)],_0x211480=_0x3a4d22[_0x4ffc81(0x3b2)],_0x1dca74=_0x368924['BlockHash'],_0x59dd54=[0x5a827999,0x6ed9eba1,0x8f1bbcdc,0xca62c1d6];function _0x1d669a(){if(!(this instanceof _0x1d669a))return new _0x1d669a();_0x1dca74['call'](this),this['h']=[0x67452301,0xefcdab89,0x98badcfe,0x10325476,0xc3d2e1f0],this['W']=new Array(0x50);}_0x37ee9a[_0x4ffc81(0x2c6)](_0x1d669a,_0x1dca74);var _0x254921=_0x1d669a;_0x1d669a[_0x4ffc81(0x265)]=0x200,_0x1d669a[_0x4ffc81(0x228)]=0xa0,_0x1d669a[_0x4ffc81(0x353)]=0x50,_0x1d669a[_0x4ffc81(0x396)]=0x40,_0x1d669a[_0x4ffc81(0x2b7)]['_update']=function(_0x164176,_0x23bb40){var _0x33fc1a=_0x4ffc81;for(var _0x1a827c=this['W'],_0x44f833=0x0;_0x44f833<0x10;_0x44f833++)_0x1a827c[_0x44f833]=_0x164176[_0x23bb40+_0x44f833];for(;_0x44f833<_0x1a827c[_0x33fc1a(0x317)];_0x44f833++)_0x1a827c[_0x44f833]=_0x1085be(_0x1a827c[_0x44f833-0x3]^_0x1a827c[_0x44f833-0x8]^_0x1a827c[_0x44f833-0xe]^_0x1a827c[_0x44f833-0x10],0x1);var _0x501df5=this['h'][0x0],_0x228e74=this['h'][0x1],_0x400901=this['h'][0x2],_0x495e05=this['h'][0x3],_0x282f70=this['h'][0x4];for(_0x44f833=0x0;_0x44f833<_0x1a827c[_0x33fc1a(0x317)];_0x44f833++){var _0x33f265=~~(_0x44f833/0x14),_0x53e26d=_0x3a44be(_0x1085be(_0x501df5,0x5),_0x211480(_0x33f265,_0x228e74,_0x400901,_0x495e05),_0x282f70,_0x1a827c[_0x44f833],_0x59dd54[_0x33f265]);_0x282f70=_0x495e05,_0x495e05=_0x400901,_0x400901=_0x1085be(_0x228e74,0x1e),_0x228e74=_0x501df5,_0x501df5=_0x53e26d;}this['h'][0x0]=_0x556184(this['h'][0x0],_0x501df5),this['h'][0x1]=_0x556184(this['h'][0x1],_0x228e74),this['h'][0x2]=_0x556184(this['h'][0x2],_0x400901),this['h'][0x3]=_0x556184(this['h'][0x3],_0x495e05),this['h'][0x4]=_0x556184(this['h'][0x4],_0x282f70);},_0x1d669a[_0x4ffc81(0x2b7)][_0x4ffc81(0x34a)]=function(_0x58b3b1){var _0x4bff8=_0x4ffc81;return'hex'===_0x58b3b1?_0x37ee9a[_0x4bff8(0x286)](this['h'],_0x4bff8(0x39c)):_0x37ee9a[_0x4bff8(0x355)](this['h'],_0x4bff8(0x39c));};var _0x3750fd=_0x37ee9a['sum32'],_0x574c96=_0x37ee9a['sum32_4'],_0x3da467=_0x37ee9a[_0x4ffc81(0x26d)],_0x99812d=_0x3a4d22[_0x4ffc81(0x241)],_0xd01a4c=_0x3a4d22[_0x4ffc81(0x273)],_0x467c62=_0x3a4d22[_0x4ffc81(0x2dd)],_0x517221=_0x3a4d22['s1_256'],_0x5bef37=_0x3a4d22['g0_256'],_0xf00612=_0x3a4d22[_0x4ffc81(0x301)],_0x38b11d=_0x368924[_0x4ffc81(0x38b)],_0x3da1da=[0x428a2f98,0x71374491,0xb5c0fbcf,0xe9b5dba5,0x3956c25b,0x59f111f1,0x923f82a4,0xab1c5ed5,0xd807aa98,0x12835b01,0x243185be,0x550c7dc3,0x72be5d74,0x80deb1fe,0x9bdc06a7,0xc19bf174,0xe49b69c1,0xefbe4786,0xfc19dc6,0x240ca1cc,0x2de92c6f,0x4a7484aa,0x5cb0a9dc,0x76f988da,0x983e5152,0xa831c66d,0xb00327c8,0xbf597fc7,0xc6e00bf3,0xd5a79147,0x6ca6351,0x14292967,0x27b70a85,0x2e1b2138,0x4d2c6dfc,0x53380d13,0x650a7354,0x766a0abb,0x81c2c92e,0x92722c85,0xa2bfe8a1,0xa81a664b,0xc24b8b70,0xc76c51a3,0xd192e819,0xd6990624,0xf40e3585,0x106aa070,0x19a4c116,0x1e376c08,0x2748774c,0x34b0bcb5,0x391c0cb3,0x4ed8aa4a,0x5b9cca4f,0x682e6ff3,0x748f82ee,0x78a5636f,0x84c87814,0x8cc70208,0x90befffa,0xa4506ceb,0xbef9a3f7,0xc67178f2];function _0x5e33a7(){if(!(this instanceof _0x5e33a7))return new _0x5e33a7();_0x38b11d['call'](this),this['h']=[0x6a09e667,0xbb67ae85,0x3c6ef372,0xa54ff53a,0x510e527f,0x9b05688c,0x1f83d9ab,0x5be0cd19],this['k']=_0x3da1da,this['W']=new Array(0x40);}_0x37ee9a[_0x4ffc81(0x2c6)](_0x5e33a7,_0x38b11d);var _0x45a9fc=_0x5e33a7;function _0x492e74(){var _0x10ddaf=_0x4ffc81;if(!(this instanceof _0x492e74))return new _0x492e74();_0x45a9fc[_0x10ddaf(0x2e8)](this),this['h']=[0xc1059ed8,0x367cd507,0x3070dd17,0xf70e5939,0xffc00b31,0x68581511,0x64f98fa7,0xbefa4fa4];}_0x5e33a7['blockSize']=0x200,_0x5e33a7[_0x4ffc81(0x228)]=0x100,_0x5e33a7[_0x4ffc81(0x353)]=0xc0,_0x5e33a7[_0x4ffc81(0x396)]=0x40,_0x5e33a7[_0x4ffc81(0x2b7)]['_update']=function(_0x410d74,_0x266b93){var _0x1dab41=_0x4ffc81;for(var _0x4caf8a=this['W'],_0xf565df=0x0;_0xf565df<0x10;_0xf565df++)_0x4caf8a[_0xf565df]=_0x410d74[_0x266b93+_0xf565df];for(;_0xf565df<_0x4caf8a[_0x1dab41(0x317)];_0xf565df++)_0x4caf8a[_0xf565df]=_0x574c96(_0xf00612(_0x4caf8a[_0xf565df-0x2]),_0x4caf8a[_0xf565df-0x7],_0x5bef37(_0x4caf8a[_0xf565df-0xf]),_0x4caf8a[_0xf565df-0x10]);var _0x4ae233=this['h'][0x0],_0x5fb8a=this['h'][0x1],_0x47fd5c=this['h'][0x2],_0xfffd25=this['h'][0x3],_0x2114c0=this['h'][0x4],_0x8b5573=this['h'][0x5],_0x4d9908=this['h'][0x6],_0x1c5c7d=this['h'][0x7];for(_0x33de4d(this['k']['length']===_0x4caf8a[_0x1dab41(0x317)]),_0xf565df=0x0;_0xf565df<_0x4caf8a[_0x1dab41(0x317)];_0xf565df++){var _0x4fd175=_0x3da467(_0x1c5c7d,_0x517221(_0x2114c0),_0x99812d(_0x2114c0,_0x8b5573,_0x4d9908),this['k'][_0xf565df],_0x4caf8a[_0xf565df]),_0x2ea34f=_0x3750fd(_0x467c62(_0x4ae233),_0xd01a4c(_0x4ae233,_0x5fb8a,_0x47fd5c));_0x1c5c7d=_0x4d9908,_0x4d9908=_0x8b5573,_0x8b5573=_0x2114c0,_0x2114c0=_0x3750fd(_0xfffd25,_0x4fd175),_0xfffd25=_0x47fd5c,_0x47fd5c=_0x5fb8a,_0x5fb8a=_0x4ae233,_0x4ae233=_0x3750fd(_0x4fd175,_0x2ea34f);}this['h'][0x0]=_0x3750fd(this['h'][0x0],_0x4ae233),this['h'][0x1]=_0x3750fd(this['h'][0x1],_0x5fb8a),this['h'][0x2]=_0x3750fd(this['h'][0x2],_0x47fd5c),this['h'][0x3]=_0x3750fd(this['h'][0x3],_0xfffd25),this['h'][0x4]=_0x3750fd(this['h'][0x4],_0x2114c0),this['h'][0x5]=_0x3750fd(this['h'][0x5],_0x8b5573),this['h'][0x6]=_0x3750fd(this['h'][0x6],_0x4d9908),this['h'][0x7]=_0x3750fd(this['h'][0x7],_0x1c5c7d);},_0x5e33a7[_0x4ffc81(0x2b7)]['_digest']=function(_0x1c3c6b){var _0x481cdb=_0x4ffc81;return _0x481cdb(0x1f6)===_0x1c3c6b?_0x37ee9a['toHex32'](this['h'],_0x481cdb(0x39c)):_0x37ee9a[_0x481cdb(0x355)](this['h'],_0x481cdb(0x39c));},_0x37ee9a['inherits'](_0x492e74,_0x45a9fc);var _0x39cf72=_0x492e74;_0x492e74[_0x4ffc81(0x265)]=0x200,_0x492e74[_0x4ffc81(0x228)]=0xe0,_0x492e74[_0x4ffc81(0x353)]=0xc0,_0x492e74[_0x4ffc81(0x396)]=0x40,_0x492e74['prototype'][_0x4ffc81(0x34a)]=function(_0x1a18f8){var _0x294f19=_0x4ffc81;return'hex'===_0x1a18f8?_0x37ee9a['toHex32'](this['h'][_0x294f19(0x2a1)](0x0,0x7),_0x294f19(0x39c)):_0x37ee9a[_0x294f19(0x355)](this['h'][_0x294f19(0x2a1)](0x0,0x7),_0x294f19(0x39c));};var _0x5f45f1=_0x37ee9a['rotr64_hi'],_0x43df38=_0x37ee9a[_0x4ffc81(0x342)],_0x184b3e=_0x37ee9a[_0x4ffc81(0x30b)],_0x15c163=_0x37ee9a[_0x4ffc81(0x26b)],_0x1446b9=_0x37ee9a[_0x4ffc81(0x3ad)],_0x4e29fb=_0x37ee9a['sum64_hi'],_0x199966=_0x37ee9a[_0x4ffc81(0x352)],_0x1f8cd6=_0x37ee9a[_0x4ffc81(0x39f)],_0x2bf93d=_0x37ee9a['sum64_4_lo'],_0x40caad=_0x37ee9a[_0x4ffc81(0x298)],_0x509a14=_0x37ee9a[_0x4ffc81(0x361)],_0x4830d1=_0x368924[_0x4ffc81(0x38b)],_0x154bc5=[0x428a2f98,0xd728ae22,0x71374491,0x23ef65cd,0xb5c0fbcf,0xec4d3b2f,0xe9b5dba5,0x8189dbbc,0x3956c25b,0xf348b538,0x59f111f1,0xb605d019,0x923f82a4,0xaf194f9b,0xab1c5ed5,0xda6d8118,0xd807aa98,0xa3030242,0x12835b01,0x45706fbe,0x243185be,0x4ee4b28c,0x550c7dc3,0xd5ffb4e2,0x72be5d74,0xf27b896f,0x80deb1fe,0x3b1696b1,0x9bdc06a7,0x25c71235,0xc19bf174,0xcf692694,0xe49b69c1,0x9ef14ad2,0xefbe4786,0x384f25e3,0xfc19dc6,0x8b8cd5b5,0x240ca1cc,0x77ac9c65,0x2de92c6f,0x592b0275,0x4a7484aa,0x6ea6e483,0x5cb0a9dc,0xbd41fbd4,0x76f988da,0x831153b5,0x983e5152,0xee66dfab,0xa831c66d,0x2db43210,0xb00327c8,0x98fb213f,0xbf597fc7,0xbeef0ee4,0xc6e00bf3,0x3da88fc2,0xd5a79147,0x930aa725,0x6ca6351,0xe003826f,0x14292967,0xa0e6e70,0x27b70a85,0x46d22ffc,0x2e1b2138,0x5c26c926,0x4d2c6dfc,0x5ac42aed,0x53380d13,0x9d95b3df,0x650a7354,0x8baf63de,0x766a0abb,0x3c77b2a8,0x81c2c92e,0x47edaee6,0x92722c85,0x1482353b,0xa2bfe8a1,0x4cf10364,0xa81a664b,0xbc423001,0xc24b8b70,0xd0f89791,0xc76c51a3,0x654be30,0xd192e819,0xd6ef5218,0xd6990624,0x5565a910,0xf40e3585,0x5771202a,0x106aa070,0x32bbd1b8,0x19a4c116,0xb8d2d0c8,0x1e376c08,0x5141ab53,0x2748774c,0xdf8eeb99,0x34b0bcb5,0xe19b48a8,0x391c0cb3,0xc5c95a63,0x4ed8aa4a,0xe3418acb,0x5b9cca4f,0x7763e373,0x682e6ff3,0xd6b2b8a3,0x748f82ee,0x5defb2fc,0x78a5636f,0x43172f60,0x84c87814,0xa1f0ab72,0x8cc70208,0x1a6439ec,0x90befffa,0x23631e28,0xa4506ceb,0xde82bde9,0xbef9a3f7,0xb2c67915,0xc67178f2,0xe372532b,0xca273ece,0xea26619c,0xd186b8c7,0x21c0c207,0xeada7dd6,0xcde0eb1e,0xf57d4f7f,0xee6ed178,0x6f067aa,0x72176fba,0xa637dc5,0xa2c898a6,0x113f9804,0xbef90dae,0x1b710b35,0x131c471b,0x28db77f5,0x23047d84,0x32caab7b,0x40c72493,0x3c9ebe0a,0x15c9bebc,0x431d67c4,0x9c100d4c,0x4cc5d4be,0xcb3e42b6,0x597f299c,0xfc657e2a,0x5fcb6fab,0x3ad6faec,0x6c44198c,0x4a475817];function _0x5705f9(){var _0x3d0d36=_0x4ffc81;if(!(this instanceof _0x5705f9))return new _0x5705f9();_0x4830d1[_0x3d0d36(0x2e8)](this),this['h']=[0x6a09e667,0xf3bcc908,0xbb67ae85,0x84caa73b,0x3c6ef372,0xfe94f82b,0xa54ff53a,0x5f1d36f1,0x510e527f,0xade682d1,0x9b05688c,0x2b3e6c1f,0x1f83d9ab,0xfb41bd6b,0x5be0cd19,0x137e2179],this['k']=_0x154bc5,this['W']=new Array(0xa0);}_0x37ee9a[_0x4ffc81(0x2c6)](_0x5705f9,_0x4830d1);var _0x4b5fe8=_0x5705f9;function _0x532295(_0x16e57d,_0x387472,_0x59711c,_0xc84594,_0x1156e5){var _0x7010fb=_0x16e57d&_0x59711c^~_0x16e57d&_0x1156e5;return _0x7010fb<0x0&&(_0x7010fb+=0x100000000),_0x7010fb;}function _0x3e2a99(_0x13229e,_0xd55dde,_0x1c8f7d,_0x5be7c7,_0x52bfe9,_0x2353b2){var _0x2b7606=_0xd55dde&_0x5be7c7^~_0xd55dde&_0x2353b2;return _0x2b7606<0x0&&(_0x2b7606+=0x100000000),_0x2b7606;}function _0x13b1e9(_0x27b3cb,_0x4f8052,_0x3c3ca4,_0xa4080c,_0x49216a){var _0x486ca9=_0x27b3cb&_0x3c3ca4^_0x27b3cb&_0x49216a^_0x3c3ca4&_0x49216a;return _0x486ca9<0x0&&(_0x486ca9+=0x100000000),_0x486ca9;}function _0x9b8567(_0x1ca50f,_0x418759,_0x1291e8,_0xc61d72,_0x1c7f43,_0x146bfa){var _0x441bbd=_0x418759&_0xc61d72^_0x418759&_0x146bfa^_0xc61d72&_0x146bfa;return _0x441bbd<0x0&&(_0x441bbd+=0x100000000),_0x441bbd;}function _0x21252b(_0xf6cdd0,_0x3a64f7){var _0x543a7a=_0x5f45f1(_0xf6cdd0,_0x3a64f7,0x1c)^_0x5f45f1(_0x3a64f7,_0xf6cdd0,0x2)^_0x5f45f1(_0x3a64f7,_0xf6cdd0,0x7);return _0x543a7a<0x0&&(_0x543a7a+=0x100000000),_0x543a7a;}function _0xfbb9b9(_0xbc19d9,_0x5542f4){var _0x15b489=_0x43df38(_0xbc19d9,_0x5542f4,0x1c)^_0x43df38(_0x5542f4,_0xbc19d9,0x2)^_0x43df38(_0x5542f4,_0xbc19d9,0x7);return _0x15b489<0x0&&(_0x15b489+=0x100000000),_0x15b489;}function _0x4efb60(_0x5de5be,_0x7d2460){var _0x52123f=_0x5f45f1(_0x5de5be,_0x7d2460,0xe)^_0x5f45f1(_0x5de5be,_0x7d2460,0x12)^_0x5f45f1(_0x7d2460,_0x5de5be,0x9);return _0x52123f<0x0&&(_0x52123f+=0x100000000),_0x52123f;}function _0x4ee0db(_0x3d9676,_0xa0ae28){var _0x31cc6=_0x43df38(_0x3d9676,_0xa0ae28,0xe)^_0x43df38(_0x3d9676,_0xa0ae28,0x12)^_0x43df38(_0xa0ae28,_0x3d9676,0x9);return _0x31cc6<0x0&&(_0x31cc6+=0x100000000),_0x31cc6;}function _0x3fc40e(_0x513311,_0x27c7ca){var _0x32d148=_0x5f45f1(_0x513311,_0x27c7ca,0x1)^_0x5f45f1(_0x513311,_0x27c7ca,0x8)^_0x184b3e(_0x513311,_0x27c7ca,0x7);return _0x32d148<0x0&&(_0x32d148+=0x100000000),_0x32d148;}function _0x3fbddb(_0x38c4d5,_0x3a8718){var _0x59c7e9=_0x43df38(_0x38c4d5,_0x3a8718,0x1)^_0x43df38(_0x38c4d5,_0x3a8718,0x8)^_0x15c163(_0x38c4d5,_0x3a8718,0x7);return _0x59c7e9<0x0&&(_0x59c7e9+=0x100000000),_0x59c7e9;}function _0x3f7953(_0x1be6fd,_0x1bc6ce){var _0x4d56d2=_0x5f45f1(_0x1be6fd,_0x1bc6ce,0x13)^_0x5f45f1(_0x1bc6ce,_0x1be6fd,0x1d)^_0x184b3e(_0x1be6fd,_0x1bc6ce,0x6);return _0x4d56d2<0x0&&(_0x4d56d2+=0x100000000),_0x4d56d2;}function _0x58a292(_0xd4a740,_0x2956fd){var _0x4bf05e=_0x43df38(_0xd4a740,_0x2956fd,0x13)^_0x43df38(_0x2956fd,_0xd4a740,0x1d)^_0x15c163(_0xd4a740,_0x2956fd,0x6);return _0x4bf05e<0x0&&(_0x4bf05e+=0x100000000),_0x4bf05e;}function _0x56f0f7(){var _0x1289a8=_0x4ffc81;if(!(this instanceof _0x56f0f7))return new _0x56f0f7();_0x4b5fe8[_0x1289a8(0x2e8)](this),this['h']=[0xcbbb9d5d,0xc1059ed8,0x629a292a,0x367cd507,0x9159015a,0x3070dd17,0x152fecd8,0xf70e5939,0x67332667,0xffc00b31,0x8eb44a87,0x68581511,0xdb0c2e0d,0x64f98fa7,0x47b5481d,0xbefa4fa4];}_0x5705f9[_0x4ffc81(0x265)]=0x400,_0x5705f9['outSize']=0x200,_0x5705f9[_0x4ffc81(0x353)]=0xc0,_0x5705f9['padLength']=0x80,_0x5705f9[_0x4ffc81(0x2b7)]['_prepareBlock']=function(_0xba1a62,_0x2a56aa){var _0x598372=_0x4ffc81;for(var _0x33a5ad=this['W'],_0x34762b=0x0;_0x34762b<0x20;_0x34762b++)_0x33a5ad[_0x34762b]=_0xba1a62[_0x2a56aa+_0x34762b];for(;_0x34762b<_0x33a5ad[_0x598372(0x317)];_0x34762b+=0x2){var _0x1735a2=_0x3f7953(_0x33a5ad[_0x34762b-0x4],_0x33a5ad[_0x34762b-0x3]),_0x9881a=_0x58a292(_0x33a5ad[_0x34762b-0x4],_0x33a5ad[_0x34762b-0x3]),_0x5da094=_0x33a5ad[_0x34762b-0xe],_0x5d027c=_0x33a5ad[_0x34762b-0xd],_0x3bb6b2=_0x3fc40e(_0x33a5ad[_0x34762b-0x1e],_0x33a5ad[_0x34762b-0x1d]),_0x3c9b53=_0x3fbddb(_0x33a5ad[_0x34762b-0x1e],_0x33a5ad[_0x34762b-0x1d]),_0x2ed622=_0x33a5ad[_0x34762b-0x20],_0x1fc3dd=_0x33a5ad[_0x34762b-0x1f];_0x33a5ad[_0x34762b]=_0x1f8cd6(_0x1735a2,_0x9881a,_0x5da094,_0x5d027c,_0x3bb6b2,_0x3c9b53,_0x2ed622,_0x1fc3dd),_0x33a5ad[_0x34762b+0x1]=_0x2bf93d(_0x1735a2,_0x9881a,_0x5da094,_0x5d027c,_0x3bb6b2,_0x3c9b53,_0x2ed622,_0x1fc3dd);}},_0x5705f9[_0x4ffc81(0x2b7)][_0x4ffc81(0x262)]=function(_0x9a17cf,_0xeae2ea){var _0x1636fc=_0x4ffc81;this[_0x1636fc(0x316)](_0x9a17cf,_0xeae2ea);var _0x624fa0=this['W'],_0x39a708=this['h'][0x0],_0x3a7ae6=this['h'][0x1],_0x4fe7fd=this['h'][0x2],_0x4cf3ed=this['h'][0x3],_0x1a3c18=this['h'][0x4],_0x12772f=this['h'][0x5],_0x3e842c=this['h'][0x6],_0x571566=this['h'][0x7],_0x1429b9=this['h'][0x8],_0x3385d3=this['h'][0x9],_0x262c09=this['h'][0xa],_0x3802c7=this['h'][0xb],_0x23a422=this['h'][0xc],_0x58f53c=this['h'][0xd],_0x4e675c=this['h'][0xe],_0x4556cd=this['h'][0xf];_0x33de4d(this['k'][_0x1636fc(0x317)]===_0x624fa0[_0x1636fc(0x317)]);for(var _0x109bf6=0x0;_0x109bf6<_0x624fa0[_0x1636fc(0x317)];_0x109bf6+=0x2){var _0x2108dc=_0x4e675c,_0x6d5efd=_0x4556cd,_0x32e80c=_0x4efb60(_0x1429b9,_0x3385d3),_0x2bbbf9=_0x4ee0db(_0x1429b9,_0x3385d3),_0x695b78=_0x532295(_0x1429b9,_0x3385d3,_0x262c09,_0x3802c7,_0x23a422),_0x4b14ab=_0x3e2a99(_0x1429b9,_0x3385d3,_0x262c09,_0x3802c7,_0x23a422,_0x58f53c),_0x23352f=this['k'][_0x109bf6],_0x27d570=this['k'][_0x109bf6+0x1],_0x63ecf7=_0x624fa0[_0x109bf6],_0x40b549=_0x624fa0[_0x109bf6+0x1],_0x5cdc60=_0x40caad(_0x2108dc,_0x6d5efd,_0x32e80c,_0x2bbbf9,_0x695b78,_0x4b14ab,_0x23352f,_0x27d570,_0x63ecf7,_0x40b549),_0x5246f4=_0x509a14(_0x2108dc,_0x6d5efd,_0x32e80c,_0x2bbbf9,_0x695b78,_0x4b14ab,_0x23352f,_0x27d570,_0x63ecf7,_0x40b549);_0x2108dc=_0x21252b(_0x39a708,_0x3a7ae6),_0x6d5efd=_0xfbb9b9(_0x39a708,_0x3a7ae6),_0x32e80c=_0x13b1e9(_0x39a708,_0x3a7ae6,_0x4fe7fd,_0x4cf3ed,_0x1a3c18),_0x2bbbf9=_0x9b8567(_0x39a708,_0x3a7ae6,_0x4fe7fd,_0x4cf3ed,_0x1a3c18,_0x12772f);var _0x2f39f8=_0x4e29fb(_0x2108dc,_0x6d5efd,_0x32e80c,_0x2bbbf9),_0x48ee34=_0x199966(_0x2108dc,_0x6d5efd,_0x32e80c,_0x2bbbf9);_0x4e675c=_0x23a422,_0x4556cd=_0x58f53c,_0x23a422=_0x262c09,_0x58f53c=_0x3802c7,_0x262c09=_0x1429b9,_0x3802c7=_0x3385d3,_0x1429b9=_0x4e29fb(_0x3e842c,_0x571566,_0x5cdc60,_0x5246f4),_0x3385d3=_0x199966(_0x571566,_0x571566,_0x5cdc60,_0x5246f4),_0x3e842c=_0x1a3c18,_0x571566=_0x12772f,_0x1a3c18=_0x4fe7fd,_0x12772f=_0x4cf3ed,_0x4fe7fd=_0x39a708,_0x4cf3ed=_0x3a7ae6,_0x39a708=_0x4e29fb(_0x5cdc60,_0x5246f4,_0x2f39f8,_0x48ee34),_0x3a7ae6=_0x199966(_0x5cdc60,_0x5246f4,_0x2f39f8,_0x48ee34);}_0x1446b9(this['h'],0x0,_0x39a708,_0x3a7ae6),_0x1446b9(this['h'],0x2,_0x4fe7fd,_0x4cf3ed),_0x1446b9(this['h'],0x4,_0x1a3c18,_0x12772f),_0x1446b9(this['h'],0x6,_0x3e842c,_0x571566),_0x1446b9(this['h'],0x8,_0x1429b9,_0x3385d3),_0x1446b9(this['h'],0xa,_0x262c09,_0x3802c7),_0x1446b9(this['h'],0xc,_0x23a422,_0x58f53c),_0x1446b9(this['h'],0xe,_0x4e675c,_0x4556cd);},_0x5705f9[_0x4ffc81(0x2b7)][_0x4ffc81(0x34a)]=function(_0xc36405){var _0x5c7ae4=_0x4ffc81;return _0x5c7ae4(0x1f6)===_0xc36405?_0x37ee9a['toHex32'](this['h'],_0x5c7ae4(0x39c)):_0x37ee9a[_0x5c7ae4(0x355)](this['h'],'big');},_0x37ee9a[_0x4ffc81(0x2c6)](_0x56f0f7,_0x4b5fe8);var _0x164c32=_0x56f0f7;_0x56f0f7[_0x4ffc81(0x265)]=0x400,_0x56f0f7[_0x4ffc81(0x228)]=0x180,_0x56f0f7['hmacStrength']=0xc0,_0x56f0f7[_0x4ffc81(0x396)]=0x80,_0x56f0f7[_0x4ffc81(0x2b7)][_0x4ffc81(0x34a)]=function(_0x157085){var _0x5f8a38=_0x4ffc81;return _0x5f8a38(0x1f6)===_0x157085?_0x37ee9a[_0x5f8a38(0x286)](this['h'][_0x5f8a38(0x2a1)](0x0,0xc),_0x5f8a38(0x39c)):_0x37ee9a['split32'](this['h'][_0x5f8a38(0x2a1)](0x0,0xc),_0x5f8a38(0x39c));};var _0x38cc6e={'sha1':_0x254921,'sha224':_0x39cf72,'sha256':_0x45a9fc,'sha384':_0x164c32,'sha512':_0x4b5fe8},_0x2e8dff=_0x37ee9a['rotl32'],_0x17d35c=_0x37ee9a['sum32'],_0x18f82f=_0x37ee9a[_0x4ffc81(0x373)],_0x10ead0=_0x37ee9a[_0x4ffc81(0x2d7)],_0x3d6122=_0x368924['BlockHash'];function _0x23a86c(){var _0x22318a=_0x4ffc81;if(!(this instanceof _0x23a86c))return new _0x23a86c();_0x3d6122[_0x22318a(0x2e8)](this),this['h']=[0x67452301,0xefcdab89,0x98badcfe,0x10325476,0xc3d2e1f0],this[_0x22318a(0x29c)]=_0x22318a(0x1f3);}_0x37ee9a['inherits'](_0x23a86c,_0x3d6122);var _0x28d222=_0x23a86c;function _0x242b2c(_0xac4a9c,_0x21e596,_0x5c642a,_0x1b664a){return _0xac4a9c<=0xf?_0x21e596^_0x5c642a^_0x1b664a:_0xac4a9c<=0x1f?_0x21e596&_0x5c642a|~_0x21e596&_0x1b664a:_0xac4a9c<=0x2f?(_0x21e596|~_0x5c642a)^_0x1b664a:_0xac4a9c<=0x3f?_0x21e596&_0x1b664a|_0x5c642a&~_0x1b664a:_0x21e596^(_0x5c642a|~_0x1b664a);}function _0x16705f(_0x5f1a9c){return _0x5f1a9c<=0xf?0x0:_0x5f1a9c<=0x1f?0x5a827999:_0x5f1a9c<=0x2f?0x6ed9eba1:_0x5f1a9c<=0x3f?0x8f1bbcdc:0xa953fd4e;}function _0x25dcaa(_0x269497){return _0x269497<=0xf?0x50a28be6:_0x269497<=0x1f?0x5c4dd124:_0x269497<=0x2f?0x6d703ef3:_0x269497<=0x3f?0x7a6d76e9:0x0;}_0x23a86c[_0x4ffc81(0x265)]=0x200,_0x23a86c[_0x4ffc81(0x228)]=0xa0,_0x23a86c[_0x4ffc81(0x353)]=0xc0,_0x23a86c[_0x4ffc81(0x396)]=0x40,_0x23a86c[_0x4ffc81(0x2b7)][_0x4ffc81(0x262)]=function(_0x1f955e,_0xa0640b){for(var _0x3e0b71=this['h'][0x0],_0x344023=this['h'][0x1],_0x4f8739=this['h'][0x2],_0x3f9d17=this['h'][0x3],_0x2b814b=this['h'][0x4],_0x58b078=_0x3e0b71,_0x270355=_0x344023,_0x5bfa56=_0x4f8739,_0x584f49=_0x3f9d17,_0x5c9885=_0x2b814b,_0x4a8fa5=0x0;_0x4a8fa5<0x50;_0x4a8fa5++){var _0x428163=_0x17d35c(_0x2e8dff(_0x10ead0(_0x3e0b71,_0x242b2c(_0x4a8fa5,_0x344023,_0x4f8739,_0x3f9d17),_0x1f955e[_0xf2e48d[_0x4a8fa5]+_0xa0640b],_0x16705f(_0x4a8fa5)),_0x6e809b[_0x4a8fa5]),_0x2b814b);_0x3e0b71=_0x2b814b,_0x2b814b=_0x3f9d17,_0x3f9d17=_0x2e8dff(_0x4f8739,0xa),_0x4f8739=_0x344023,_0x344023=_0x428163,_0x428163=_0x17d35c(_0x2e8dff(_0x10ead0(_0x58b078,_0x242b2c(0x4f-_0x4a8fa5,_0x270355,_0x5bfa56,_0x584f49),_0x1f955e[_0x349c69[_0x4a8fa5]+_0xa0640b],_0x25dcaa(_0x4a8fa5)),_0x244354[_0x4a8fa5]),_0x5c9885),_0x58b078=_0x5c9885,_0x5c9885=_0x584f49,_0x584f49=_0x2e8dff(_0x5bfa56,0xa),_0x5bfa56=_0x270355,_0x270355=_0x428163;}_0x428163=_0x18f82f(this['h'][0x1],_0x4f8739,_0x584f49),this['h'][0x1]=_0x18f82f(this['h'][0x2],_0x3f9d17,_0x5c9885),this['h'][0x2]=_0x18f82f(this['h'][0x3],_0x2b814b,_0x58b078),this['h'][0x3]=_0x18f82f(this['h'][0x4],_0x3e0b71,_0x270355),this['h'][0x4]=_0x18f82f(this['h'][0x0],_0x344023,_0x5bfa56),this['h'][0x0]=_0x428163;},_0x23a86c[_0x4ffc81(0x2b7)][_0x4ffc81(0x34a)]=function(_0x25834e){var _0x31fe1b=_0x4ffc81;return _0x31fe1b(0x1f6)===_0x25834e?_0x37ee9a['toHex32'](this['h'],_0x31fe1b(0x1f3)):_0x37ee9a[_0x31fe1b(0x355)](this['h'],'little');};var _0xf2e48d=[0x0,0x1,0x2,0x3,0x4,0x5,0x6,0x7,0x8,0x9,0xa,0xb,0xc,0xd,0xe,0xf,0x7,0x4,0xd,0x1,0xa,0x6,0xf,0x3,0xc,0x0,0x9,0x5,0x2,0xe,0xb,0x8,0x3,0xa,0xe,0x4,0x9,0xf,0x8,0x1,0x2,0x7,0x0,0x6,0xd,0xb,0x5,0xc,0x1,0x9,0xb,0xa,0x0,0x8,0xc,0x4,0xd,0x3,0x7,0xf,0xe,0x5,0x6,0x2,0x4,0x0,0x5,0x9,0x7,0xc,0x2,0xa,0xe,0x1,0x3,0x8,0xb,0x6,0xf,0xd],_0x349c69=[0x5,0xe,0x7,0x0,0x9,0x2,0xb,0x4,0xd,0x6,0xf,0x8,0x1,0xa,0x3,0xc,0x6,0xb,0x3,0x7,0x0,0xd,0x5,0xa,0xe,0xf,0x8,0xc,0x4,0x9,0x1,0x2,0xf,0x5,0x1,0x3,0x7,0xe,0x6,0x9,0xb,0x8,0xc,0x2,0xa,0x0,0x4,0xd,0x8,0x6,0x4,0x1,0x3,0xb,0xf,0x0,0x5,0xc,0x2,0xd,0x9,0x7,0xa,0xe,0xc,0xf,0xa,0x4,0x1,0x5,0x8,0x7,0x6,0x2,0xd,0xe,0x0,0x3,0x9,0xb],_0x6e809b=[0xb,0xe,0xf,0xc,0x5,0x8,0x7,0x9,0xb,0xd,0xe,0xf,0x6,0x7,0x9,0x8,0x7,0x6,0x8,0xd,0xb,0x9,0x7,0xf,0x7,0xc,0xf,0x9,0xb,0x7,0xd,0xc,0xb,0xd,0x6,0x7,0xe,0x9,0xd,0xf,0xe,0x8,0xd,0x6,0x5,0xc,0x7,0x5,0xb,0xc,0xe,0xf,0xe,0xf,0x9,0x8,0x9,0xe,0x5,0x6,0x8,0x6,0x5,0xc,0x9,0xf,0x5,0xb,0x6,0x8,0xd,0xc,0x5,0xc,0xd,0xe,0xb,0x8,0x5,0x6],_0x244354=[0x8,0x9,0x9,0xb,0xd,0xf,0xf,0x5,0x7,0x7,0x8,0xb,0xe,0xe,0xc,0x6,0x9,0xd,0xf,0x7,0xc,0x8,0x9,0xb,0x7,0x7,0xc,0x7,0x6,0xf,0xd,0xb,0x9,0x7,0xf,0xb,0x8,0x6,0x6,0xe,0xc,0xd,0x5,0xe,0xd,0xd,0x7,0x5,0xf,0x5,0x8,0xb,0xe,0xe,0x6,0xe,0x6,0x9,0xc,0x9,0xc,0x5,0xf,0x8,0x8,0x5,0xc,0x9,0xc,0x5,0xe,0x6,0x8,0xd,0x6,0x5,0xf,0xd,0xb,0xb],_0x1d7abb={'ripemd160':_0x28d222};function _0x1c1456(_0x3787be,_0x16fd82,_0x545a80){var _0x401742=_0x4ffc81;if(!(this instanceof _0x1c1456))return new _0x1c1456(_0x3787be,_0x16fd82,_0x545a80);this[_0x401742(0x204)]=_0x3787be,this[_0x401742(0x265)]=_0x3787be['blockSize']/0x8,this[_0x401742(0x228)]=_0x3787be['outSize']/0x8,this[_0x401742(0x2ea)]=null,this['outer']=null,this[_0x401742(0x250)](_0x37ee9a[_0x401742(0x1f5)](_0x16fd82,_0x545a80));}var _0x4cd590=_0x1c1456;_0x1c1456[_0x4ffc81(0x2b7)][_0x4ffc81(0x250)]=function(_0xb6e1ce){var _0x1b79af=_0x4ffc81;_0xb6e1ce[_0x1b79af(0x317)]>this['blockSize']&&(_0xb6e1ce=new this['Hash']()['update'](_0xb6e1ce)[_0x1b79af(0x318)]()),_0x33de4d(_0xb6e1ce[_0x1b79af(0x317)]<=this[_0x1b79af(0x265)]);for(var _0x2cd1b4=_0xb6e1ce[_0x1b79af(0x317)];_0x2cd1b4<this[_0x1b79af(0x265)];_0x2cd1b4++)_0xb6e1ce[_0x1b79af(0x33c)](0x0);for(_0x2cd1b4=0x0;_0x2cd1b4<_0xb6e1ce[_0x1b79af(0x317)];_0x2cd1b4++)_0xb6e1ce[_0x2cd1b4]^=0x36;for(this[_0x1b79af(0x2ea)]=new this['Hash']()[_0x1b79af(0x236)](_0xb6e1ce),_0x2cd1b4=0x0;_0x2cd1b4<_0xb6e1ce[_0x1b79af(0x317)];_0x2cd1b4++)_0xb6e1ce[_0x2cd1b4]^=0x6a;this[_0x1b79af(0x1f1)]=new this[(_0x1b79af(0x204))]()[_0x1b79af(0x236)](_0xb6e1ce);},_0x1c1456[_0x4ffc81(0x2b7)]['update']=function(_0x517d09,_0x5a42a2){var _0x2e97fb=_0x4ffc81;return this['inner'][_0x2e97fb(0x236)](_0x517d09,_0x5a42a2),this;},_0x1c1456[_0x4ffc81(0x2b7)]['digest']=function(_0x2954d2){var _0x388221=_0x4ffc81;return this[_0x388221(0x1f1)]['update'](this[_0x388221(0x2ea)][_0x388221(0x318)]()),this[_0x388221(0x1f1)][_0x388221(0x318)](_0x2954d2);};var _0x50f4e6=_0x1ddd15(function(_0x44d58e,_0x30c9da){var _0x1d195d=_0x4ffc81,_0x781a74=_0x30c9da;_0x781a74[_0x1d195d(0x218)]=_0x37ee9a,_0x781a74[_0x1d195d(0x394)]=_0x368924,_0x781a74[_0x1d195d(0x33f)]=_0x38cc6e,_0x781a74[_0x1d195d(0x30a)]=_0x1d7abb,_0x781a74[_0x1d195d(0x33d)]=_0x4cd590,_0x781a74[_0x1d195d(0x285)]=_0x781a74[_0x1d195d(0x33f)][_0x1d195d(0x285)],_0x781a74[_0x1d195d(0x32c)]=_0x781a74[_0x1d195d(0x33f)][_0x1d195d(0x32c)],_0x781a74[_0x1d195d(0x306)]=_0x781a74[_0x1d195d(0x33f)][_0x1d195d(0x306)],_0x781a74[_0x1d195d(0x24a)]=_0x781a74[_0x1d195d(0x33f)]['sha384'],_0x781a74['sha512']=_0x781a74['sha']['sha512'],_0x781a74[_0x1d195d(0x25e)]=_0x781a74[_0x1d195d(0x30a)][_0x1d195d(0x25e)];}),_0x3fbd4d=_0x4ffc81(0x28f)==(_0x4ffc81(0x2b8)==typeof wx?'undefined':_0xb71d86(wx))&&'object'==(_0x4ffc81(0x2b8)==typeof WXWebAssembly?_0x4ffc81(0x2b8):_0xb71d86(WXWebAssembly)),_0x34f095=!0x1,_0x46fd51=null,_0x2ad483='',_0x5a7cb3='',_0x478090=_0x4ffc81(0x28f)===(_0x4ffc81(0x2b8)==typeof WebAssembly?_0x4ffc81(0x2b8):_0xb71d86(WebAssembly))||_0x4ffc81(0x28f)===(_0x4ffc81(0x2b8)==typeof WXWebAssembly?'undefined':_0xb71d86(WXWebAssembly));function _0x4b6071(_0x56cdb1,_0x444c5e){var _0x580cff=_0x4ffc81;return _0x56cdb1+_0x580cff(0x3a0)+_0x444c5e+'\\x20';}function _0x512ac6(_0x121001){var _0x3e596f=_0x4ffc81;return{'x-euler-const':_0x4b6071(_0x3e596f(0x354),_0x1273a5(_0x121001)),'x-euler-headers':''};}function _0x4fd0a8(_0x5d35a1){var _0x57bd1b=_0x4ffc81,_0xb0f07d={'path':'','queryParams':''};if(_0x3fbd4d||_0x57bd1b(0x2b8)==typeof URL){var _0x29e671=_0x5d35a1[_0x57bd1b(0x213)]('/',_0x5d35a1[_0x57bd1b(0x213)]('://')+0x3);if(-0x1!==_0x29e671){var _0x2b2b0f=_0x5d35a1['indexOf']('?');-0x1!==_0x2b2b0f?(_0xb0f07d[_0x57bd1b(0x1f0)]=_0x5d35a1[_0x57bd1b(0x26e)](_0x29e671,_0x2b2b0f),_0xb0f07d[_0x57bd1b(0x2ec)]=_0x5d35a1['substring'](_0x2b2b0f+0x1)):_0xb0f07d['path']=_0x5d35a1[_0x57bd1b(0x26e)](_0x29e671);}}else{var _0x27b92c=new URL(_0x5d35a1,_0x57bd1b(0x29a));_0xb0f07d['path']=_0x27b92c[_0x57bd1b(0x2ac)],_0xb0f07d[_0x57bd1b(0x2ec)]=null==_0x27b92c?void 0x0:_0x27b92c[_0x57bd1b(0x38d)][_0x57bd1b(0x2a1)](0x1);}return _0xb0f07d;}function _0x3be223(_0xf1fde3){var _0x20a571=_0x4ffc81;_0x2ad483[_0x20a571(0x1f9)](_0xf1fde3)||(_0x2ad483=_0x2ad483+'_'+_0xf1fde3);}function _0x2d35bc(_0x284017){var _0x44594a=_0x4ffc81;_0x5a7cb3[_0x44594a(0x1f9)](_0x284017)||(_0x5a7cb3=_0x5a7cb3+'_'+_0x284017);}function _0x1273a5(_0x195025){var _0xc15774=_0x4ffc81,_0x594f1e=_0x195025;return void 0x0!==_0x10f6f1&&null!=_0x10f6f1['errorMsg']&&_0x10f6f1[_0xc15774(0x323)]['length']>0x0&&(_0x594f1e=_0x594f1e+_0xc15774(0x3a8)+_0x10f6f1[_0xc15774(0x323)]),_0x2ad483[_0xc15774(0x317)]>0x0&&(_0x594f1e=_0x594f1e+'_e'+_0x2ad483),_0x5a7cb3[_0xc15774(0x317)]>0x0&&(_0x594f1e=_0x594f1e+'_d'+_0x5a7cb3),(_0x594f1e=_0x594f1e+_0xc15774(0x23c)+(_0xc15774(0x2b8)!=typeof navigator?navigator[_0xc15774(0x22c)]:_0xc15774(0x392)))[_0xc15774(0x26e)](0x0,0x1f4);}var _0x11f8ca,_0x4cfff9=(function(){var _0x13138c=_0x4ffc81;function _0x5c8ff4(_0x12702e){_0x3d8524(this,_0x5c8ff4),this['configs']=_0x12702e;}var _0x20cff9,_0x4e9e3a,_0x3cc8db,_0x4caa09;return _0x20cff9=_0x5c8ff4,_0x4e9e3a=[{'key':_0x13138c(0x34e),'value':(_0x4caa09=_0x45b068(_0xc2bb1b()['mark'](function _0x199908(_0x59a276){var _0x4cd141=_0x13138c;return _0xc2bb1b()[_0x4cd141(0x2ad)](function(_0x1acecc){var _0x2a194c=_0x4cd141;for(;;)switch(_0x1acecc['prev']=_0x1acecc[_0x2a194c(0x210)]){case 0x0:if(_0x1acecc[_0x2a194c(0x378)]=0x0,_0x2d35bc(_0x2a194c(0x2bf)),this[_0x2a194c(0x251)]=Object[_0x2a194c(0x202)](this[_0x2a194c(0x251)],_0x59a276),_0x1acecc[_0x2a194c(0x378)]=0x3,_0x478090){_0x1acecc['next']=0x7;break;}return _0x3be223(_0x2a194c(0x260)),_0x1acecc['abrupt'](_0x2a194c(0x297));case 0x7:if(!_0x34f095){_0x1acecc[_0x2a194c(0x210)]=0x9;break;}return _0x1acecc[_0x2a194c(0x366)]('return');case 0x9:if(!_0x46fd51){_0x1acecc[_0x2a194c(0x210)]=0xb;break;}return _0x1acecc['abrupt']('return',_0x46fd51);case 0xb:return _0x46fd51=new Promise(function(_0x29806c,_0x1ac637){var _0xd46fc9=_0x2a194c,_0x3dca7a=setTimeout(function(){var _0x920bd9=a0_0x3813;_0x3be223(_0x920bd9(0x2f6)),_0x29806c();},0x1770),_0x48dd08=function(_0x16e432){var _0x28604d=a0_0x3813;if(_0x2d35bc(_0x28604d(0x28d)),_0x3fbd4d)clearTimeout(_0x16e432),_0x29806c();else try{var _0x16084d=function(_0x4485fa){var _0x4f6b1a=_0x28604d;try{_0x10f6f1[_0x4f6b1a(0x212)](_0x4f6b1a(0x37f),_0x4f6b1a(0x339),[_0x4f6b1a(0x24d)],[_0x4485fa]),_0x34f095=!0x0,clearTimeout(_0x16e432),_0x29806c();}catch(_0x77e8ec){_0x3be223(_0x4f6b1a(0x253)+_0x77e8ec['message']),_0x29806c();}};_0x11f8ca[_0x28604d(0x2a7)]=_0x16084d,'undefined'!=typeof window&&(window[_0x28604d(0x2c9)]=window[_0x28604d(0x2c9)]||_0x11f8ca,window[_0x28604d(0x2c9)][_0x28604d(0x2a7)]=_0x16084d),_0x10f6f1[_0x28604d(0x230)]();}catch(_0x37ef2f){_0x3be223(_0x28604d(0x303)+_0x37ef2f[_0x28604d(0x22a)]),_0x29806c();}};void 0x0!==_0x10f6f1&&(_0x10f6f1[_0xd46fc9(0x31e)]?_0x48dd08(_0x3dca7a):_0x10f6f1[_0xd46fc9(0x20d)]=function(){_0x48dd08(_0x3dca7a);});}),_0x1acecc[_0x2a194c(0x366)](_0x2a194c(0x297),_0x46fd51);case 0xf:return _0x1acecc[_0x2a194c(0x378)]=0xf,_0x1acecc['t0']=_0x1acecc['catch'](0x3),_0x3be223(_0x2a194c(0x36d)+_0x1acecc['t0'][_0x2a194c(0x22a)]),console[_0x2a194c(0x271)](_0x1acecc['t0']||_0x2a194c(0x22e)),_0x1acecc[_0x2a194c(0x366)](_0x2a194c(0x297),_0x1acecc['t0']);case 0x14:_0x1acecc[_0x2a194c(0x210)]=0x19;break;case 0x16:_0x1acecc['prev']=0x16,_0x1acecc['t1']=_0x1acecc[_0x2a194c(0x20e)](0x0),_0x3be223(_0x2a194c(0x34f)+(_0x1acecc['t1']&&_0x1acecc['t1'][_0x2a194c(0x22a)]||_0x2a194c(0x31f)));case 0x19:case _0x2a194c(0x3b1):return _0x1acecc['stop']();}},_0x199908,this,[[0x0,0x16],[0x3,0xf]]);})),function(_0xba922d){var _0x4ec9fb=_0x13138c;return _0x4caa09[_0x4ec9fb(0x2b6)](this,arguments);})},{'key':_0x13138c(0x2a7),'value':function(_0x4a11b2){var _0x2f0cbe=_0x13138c;try{_0x10f6f1[_0x2f0cbe(0x212)]('collect_callback','null',['string'],[_0x4a11b2]),_0x34f095=!0x0;}catch(_0x548b3b){_0x3be223(_0x2f0cbe(0x39a)+_0x548b3b['message']);}}},{'key':_0x13138c(0x2c3),'value':function(_0x162510,_0x182c2d,_0x1c722c,_0x13f2f6){var _0xa49a61=_0x13138c;try{_0x34f095||_0x3be223(_0xa49a61(0x2e4));var _0x3e0842=[];_0x162510=_0xa49a61(0x24d)==typeof _0x162510?_0x162510[_0xa49a61(0x322)]():'',_0x3e0842['push'](_0x162510);var _0x30d7f3,_0x2cf5e7=new Map(),_0x1dca63=[],_0x14e0ab='';_0x13f2f6 instanceof Map?_0x1dca63=_0x13f2f6['keys']():'object'===_0xb71d86(_0x13f2f6)&&null!==_0x13f2f6&&(_0x1dca63=Object['keys'](_0x13f2f6));var _0x50504f,_0x24fdea=_0xa49a61(0x3b4),_0x2f576b=_0x545f1d(_0x1dca63);try{for(_0x2f576b['s']();!(_0x50504f=_0x2f576b['n']())[_0xa49a61(0x38c)];){var _0x15e708=_0x50504f['value'],_0x21d453=_0x13f2f6 instanceof Map?_0x13f2f6['get'](_0x15e708):_0x13f2f6[_0x15e708];null!=_0x21d453&&''!==_0x21d453&&(['content-type',_0xa49a61(0x239)][_0xa49a61(0x1f9)](_0x15e708)?_0x24fdea=_0x21d453:_0x2cf5e7[_0xa49a61(0x249)](_0x15e708['toLowerCase'](),_0x21d453));}}catch(_0x47692c){_0x2f576b['e'](_0x47692c);}finally{_0x2f576b['f']();}var _0x20cd4c=Array[_0xa49a61(0x3b7)](_0x2cf5e7['keys']())[_0xa49a61(0x280)]();_0x30d7f3=_0x20cd4c[_0xa49a61(0x2e2)](';');var _0x2dad64,_0x27a890=_0x545f1d(_0x20cd4c);try{for(_0x27a890['s']();!(_0x2dad64=_0x27a890['n']())[_0xa49a61(0x38c)];){var _0x4d2935=_0x2dad64[_0xa49a61(0x2f0)];_0x14e0ab=_0x14e0ab+_0x4d2935+':'+_0x2cf5e7[_0xa49a61(0x362)](_0x4d2935)+'\\x0a';}}catch(_0xc56fd5){_0x27a890['e'](_0xc56fd5);}finally{_0x27a890['f']();}var _0x3ad3ff='/',_0xd3fc48='';if(_0x1c722c)try{var _0x4be017=_0x4fd0a8(_0x1c722c);_0x3ad3ff=_0x4be017[_0xa49a61(0x1f0)][_0xa49a61(0x2b4)]('/')?_0x4be017[_0xa49a61(0x1f0)]:_0x4be017[_0xa49a61(0x1f0)]+'/',_0xd3fc48=_0x431d8c(_0x182c2d,_0x4be017[_0xa49a61(0x2ec)],_0x24fdea);}catch(_0x1a4fea){return _0x512ac6(_0x1a4fea[_0xa49a61(0x22a)]+_0xa49a61(0x288)+_0x1c722c);}_0x3e0842[_0xa49a61(0x33c)](_0x3ad3ff),_0x3e0842['push'](_0xd3fc48),_0x3e0842['push'](_0x14e0ab),_0x3e0842[_0xa49a61(0x33c)](_0x30d7f3);var _0x450ced='';try{if(_0xa49a61(0x222)===_0x162510||null===_0x182c2d||''===_0x182c2d||_0xa49a61(0x338)===_0x24fdea||!_0x3fbd4d&&(_0xa49a61(0x2b8)!=typeof FormData&&_0x182c2d instanceof FormData||_0xa49a61(0x2b8)!=typeof URLSearchParams&&_0x182c2d instanceof URLSearchParams))_0x450ced='e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';else{var _0x378597=_0xa49a61(0x24d)==typeof _0x182c2d?_0x182c2d:JSON[_0xa49a61(0x201)](_0x182c2d);_0x450ced=_0x50f4e6[_0xa49a61(0x32c)]()[_0xa49a61(0x236)](_0x378597)[_0xa49a61(0x318)](_0xa49a61(0x1f6));}}catch(_0x57346d){return _0x512ac6(_0xa49a61(0x3bf)+_0x57346d[_0xa49a61(0x22a)]);}_0x3e0842[_0xa49a61(0x33c)](_0x450ced);var _0x4fa2c8=_0x3e0842[_0xa49a61(0x2e2)]('\\x0a'),_0x10615c='';try{if(!_0x478090)return _0x512ac6(_0xa49a61(0x233));if(void 0x0===_0x10f6f1)return _0x512ac6(_0xa49a61(0x386));if(!_0x10f6f1[_0xa49a61(0x31e)])return _0x512ac6(_0xa49a61(0x28c));_0x10615c=_0x10f6f1['ccall']('rdm_graph',_0xa49a61(0x24d),[_0xa49a61(0x24d)],[_0x4fa2c8]);}catch(_0x2e2a27){return _0x512ac6(_0xa49a61(0x29f)+_0x2e2a27['message']);}return{'x-euler-const':_0x10615c,'x-euler-headers':_0x30d7f3};}catch(_0x8a0f22){return _0x512ac6(_0xa49a61(0x3af)+(_0x8a0f22&&_0x8a0f22[_0xa49a61(0x22a)]||_0xa49a61(0x31f)));}}}],_0x4e9e3a&&_0x1622d5(_0x20cff9[_0x13138c(0x2b7)],_0x4e9e3a),_0x3cc8db&&_0x1622d5(_0x20cff9,_0x3cc8db),Object[_0x13138c(0x3a2)](_0x20cff9,'prototype',{'writable':!0x1}),_0x5c8ff4;}());try{(_0x11f8ca=new _0x4cfff9({'debug':!0x1}))['init']()[_0x4ffc81(0x20e)](function(){});}catch(_0x18a2f5){_0x3be223(_0x4ffc81(0x33b)+(_0x18a2f5&&_0x18a2f5[_0x4ffc81(0x22a)]||_0x4ffc81(0x31f))),_0x11f8ca={'init':(_0x16a3cc=_0x45b068(_0xc2bb1b()[_0x4ffc81(0x319)](function _0xdce43f(){var _0x558daa=_0x4ffc81;return _0xc2bb1b()[_0x558daa(0x2ad)](function(_0x34013c){var _0x3e81e3=_0x558daa;for(;;)switch(_0x34013c[_0x3e81e3(0x378)]=_0x34013c[_0x3e81e3(0x210)]){case 0x0:case'end':return _0x34013c[_0x3e81e3(0x229)]();}},_0xdce43f);})),function(){var _0x29cb41=_0x4ffc81;return _0x16a3cc[_0x29cb41(0x2b6)](this,arguments);}),'random':function(){var _0x2a3efc=_0x4ffc81;return _0x512ac6(_0x2a3efc(0x39b));},'cbcb':function(){}};}return _0x11f8ca;}catch(_0x370a58){return{'init':function(){var _0x4a31e9=_0x4ffc81;return Promise[_0x4a31e9(0x23f)]();},'random':function(){var _0x520965=_0x4ffc81;return{'x-euler-const':'13004130::null::null::bundle_fatal_'+(_0x370a58&&_0x370a58[_0x520965(0x22a)]||_0x520965(0x31f))+'::Vnbs=Ab=','x-euler-headers':''};},'cbcb':function(){}};}var _0x16a3cc,_0x3ce34c;});";
  const QQ_HOSTS = new Set(['openmobile.qq.com', 'xui.ptlogin2.qq.com',
    'ssl.ptlogin2.qq.com', 'ptlogin2.qq.com', 'graph.qq.com']);
  const API_HOSTS = new Set(['m.wegame.com.cn', 'anysdk.dobest.cn',
    '10th-sdk-login.sanguosha.com', 'web-login-api.sanguosha.com',
    'wpg-api.biligame.com', '10th-ly-login.sanguosha.com']);
  const UA = 'Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/124.0.0.0 Mobile Safari/537.36';
  const page = unsafeWindow;
  if (location.origin !== ORIGIN || window.top !== window) return;

  function failure(code, stage) {
    return Object.assign(new Error(code), {stage});
  }
  function assert(ok, code, stage) { if (!ok) throw failure(code, stage); }

  // Lifecycle audit log: what this login manager saved, restored, entered and
  // forgot, and when. Kept in private storage across reloads and separate from
  // SESSION_KEY, so logout and forget never erase the history. Enumerated
  // fields only: no account names, saved IDs, tokens, cookies, grants or codes.
  const LIFECYCLE_KEY = 'unified.lifecycle.v1';
  const LIFECYCLE_MAX = 500;
  const LIFECYCLE_EVENT = 'jnd:unified-login-lifecycle';
  // The registry is the compatibility contract for the UI and session layer.
  // Expiry fields are vendor/server values; local QR/attempt deadlines are not
  // reported as account-session expiry. New channels add one adapter entry here.
  const CHANNEL_PROVIDERS = Object.freeze({
    qq: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'wegame', expiry: 'wegame.atExpires', refresh: 'official-wegame-refresh', logout: 'local-only'}),
    wx: Object.freeze({modes: Object.freeze(['qr']), session: 'wegame', expiry: 'wegame.atExpires', refresh: 'official-wegame-refresh', logout: 'local-only'}),
    steam: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'steam', expiry: 'steam.expires', refresh: 'official-steam-validation', logout: 'local-only'}),
    oppo: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'oppo', expiry: null, refresh: 'official-session-validation', logout: 'local-only'}),
    vivo: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'vivo', expiry: null, refresh: 'official-any-sdk-validation', logout: 'local-only'}),
    huawei: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'huawei.auth', expiry: 'huawei.auth.expires', refresh: 'official-oauth-validation', logout: 'local-only'}),
    honor: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'honor.auth', expiry: 'honor.auth.expires', refresh: 'official-token-validation', logout: 'local-only'}),
    xiaomi: Object.freeze({modes: Object.freeze(['qr', 'web']), session: 'xiaomi', expiry: null, refresh: 'official-any-sdk-validation', logout: 'local-only'}),
    bilibili: Object.freeze({modes: Object.freeze(['qr']), session: 'bili', expiry: 'bili.expires-seconds', refresh: 'official-token-validation', logout: 'local-only'})
  });
  const CHANNEL_PROVIDER_IDS = Object.freeze(Object.keys(CHANNEL_PROVIDERS));
  // Keep the established web-sheet order so adding a descriptor cannot move
  // existing provider controls in the host UI.
  const WEB_CHANNEL_PROVIDER_IDS = Object.freeze(['steam', 'oppo', 'vivo', 'xiaomi', 'qq', 'huawei', 'honor']);
  function sessionSnapshot(message = '') {
    const current = webAuthorization || attempt;
    const candidateStage = microError?.stage || current?.stage || '';
    const stage = /^[a-z_0-9-]{1,64}$/.test(candidateStage) ? candidateStage : '';
    const provider = current?.provider || microError?.provider;
    const errorCode = /^[A-Z][A-Z_0-9-]{0,79}$/.test(microError?.code || '') ? microError.code : null;
    return Object.freeze({schemaVersion: 1, generation: current?.generation || attemptGeneration,
      providerId: Object.hasOwn(CHANNEL_PROVIDERS, provider || '') ? provider : null,
      phase: errorCode ? 'failed' : !current ? 'idle' : busy || current === webAuthorization ? 'working' : current.stage === 'ready' ? 'ready' : 'idle',
      stage, progress: null, canCancel: !!current, canRetry: !busy && !!errorCode, errorCode,
      // Only caller-supplied static, human-readable text; no exception/response.
      message: message.length <= 100 && !/https?:|[\r\n]/.test(message) ? message : ''});
  }
  function lifecycleLog() {
    const log = GM_getValue(LIFECYCLE_KEY, null);
    return log && Array.isArray(log.events) ? {v: 1, seq: Number.isSafeInteger(log.seq) && log.seq >= 0 ? log.seq : 0,
      dropped: Number.isSafeInteger(log.dropped) && log.dropped >= 0 ? log.dropped : 0,
      events: log.events.slice(-LIFECYCLE_MAX).map(safeLifecycleEvent)} : {v: 1, seq: 0, dropped: 0, events: []};
  }
  function safeLifecycleEvent(data) {
    const event = {};
    if (!data || typeof data !== 'object') return event;
    for (const key of ['seq', 't', 'ageMs', 'expiresAt']) {
      if (data[key] === null || Number.isFinite(data[key])) event[key] = data[key];
    }
    for (const key of ['version', 'type', 'provider', 'byProvider', 'code', 'reason', 'stage', 'result']) {
      if (typeof data[key] === 'string' && data[key].length <= 80 && /^[A-Za-z0-9_.-]+$/.test(data[key])) event[key] = data[key];
    }
    if (typeof data.serverRevoked === 'boolean') event.serverRevoked = data.serverRevoked;
    return event;
  }
  function lifecycle(type, data = {}) {
    try {
      const log = lifecycleLog();
      const event = safeLifecycleEvent({seq: ++log.seq, t: Date.now(), version: VERSION, type, ...data});
      log.events.push(event);
      if (log.events.length > LIFECYCLE_MAX) log.dropped += log.events.splice(0, log.events.length - LIFECYCLE_MAX).length;
      GM_setValue(LIFECYCLE_KEY, log);
      announce(LIFECYCLE_EVENT, event);
    } catch (error) {
      console.error('[统一登录器]', {error: 'LIFECYCLE_LOG_FAILED', type, reason: error?.message});
    }
  }
  // Page-visible bridge for the DEV lifecycle recorder, on the real page window.
  // JSON strings cross script worlds; object details may arrive as null.
  function bridgeTarget() {
    return typeof page?.dispatchEvent === 'function' ? page : typeof window.dispatchEvent === 'function' ? window : null;
  }
  function announce(name, detail) {
    const target = bridgeTarget(), Event = target?.CustomEvent || (typeof CustomEvent === 'function' ? CustomEvent : null);
    if (!target || !Event) return;
    target.dispatchEvent(new Event(name, {detail: JSON.stringify(detail)}));
  }
  function sessionAge(created) { return Number.isFinite(created) ? Date.now() - created : null; }
  function authExpiry(a) {
    const descriptor = CHANNEL_PROVIDERS[a?.provider || 'qq'];
    if (!descriptor?.expiry) return null;
    let value;
    switch (descriptor.expiry) {
      case 'wegame.atExpires': value = Number(a?.wegame?.atExpires); break;
      case 'steam.expires': value = Number(a?.steam?.expires); break;
      case 'huawei.auth.expires': value = Number(a?.huawei?.auth?.expires); break;
      case 'honor.auth.expires': value = Number(a?.honor?.auth?.expires); break;
      case 'bili.expires-seconds': value = Number(a?.bili?.expires) * 1000; break;
      default: return null;
    }
    return Number.isFinite(value) && value > 0 ? value : null;
  }
  function sessionFacts(a) {
    return {provider: a?.provider || 'qq', ageMs: sessionAge(a?.created)};
  }
  if (bridgeTarget()) {
    bridgeTarget().addEventListener(LIFECYCLE_EVENT + '-request', () => {
      try { announce(LIFECYCLE_EVENT + '-dump', lifecycleLog()); }
      catch (error) { console.error('[统一登录器]', {error: 'LIFECYCLE_DUMP_FAILED', reason: error?.message}); }
    });
  }
  function fields(value, keys, stage) {
    assert(value && typeof value === 'object' && !Array.isArray(value), 'RESPONSE_SCHEMA_CHANGED', stage);
    const result = {};
    for (const key of keys) {
      const v = value[key];
      assert((typeof v === 'string' || typeof v === 'number') && String(v).length > 0 &&
        String(v).length <= 32768, 'RESPONSE_SCHEMA_CHANGED', stage);
      result[key] = String(v);
    }
    return result;
  }
  function validateGrant(value) {
    const result = fields(value, ['account', 'token', 'sign'], 'handoff');
    const timestamp = Number(value.timestamp);
    assert(Number.isFinite(timestamp) && timestamp > 0 && timestamp < 1e14,
      'INVALID_TIMESTAMP', 'handoff');
    result.timestamp = timestamp;
    for (const key of ['open_id', 'user_type']) {
      if (typeof value[key] === 'string' || typeof value[key] === 'number') result[key] = String(value[key]);
    }
    return result;
  }
  // A tab marker contains only a record id, never a token. It distinguishes
  // our game from an official-account game opened elsewhere in this browser.
  function isWeGameTab() {
    try {
      const id = sessionStorage.getItem(TAB_KEY);
      return !!id && GM_getValue(SESSION_KEY, null)?.id === id;
    } catch (_) { return false; }
  }
  function markGameRestore() {
    try {
      if (!sessionStorage.getItem(TAB_RESTORE_KEY)) sessionStorage.setItem(TAB_RESTORE_KEY, 'pending');
    } catch (_) {}
  }
  if (location.pathname === '/login/x/index' && isWeGameTab()) {
    if (document.referrer.startsWith(ORIGIN + '/10/pc/')) markGameRestore();
    location.replace(ORIGIN + '/login/index.html'); return;
  }
  // Preserve the verified channel's official bootstrap contract. No auth in URLs.
  if (location.pathname === '/10/pc/index.php' || location.pathname === '/10/pc/bilibiliWD_index.php') {
    if (!window.name.startsWith(PREFIX)) {
      if (isWeGameTab()) {
        // A reload has no one-use grant left; the login page restores from storage.
        const saved = GM_getValue(SESSION_KEY, null);
        lifecycle('game.reload_bounced', sessionFacts(saved));
        markGameRestore();
        location.replace(ORIGIN + '/login/index.html');
      }
      return;
    }
    const name = window.name;
    let grant, payload, handoffResult = 'missing';
    try {
      const handoff = GM_getValue(HANDOFF_KEY, null);
      if (handoff?.name === name) {
        GM_deleteValue(HANDOFF_KEY); // Consume before exposing to the game bootstrap.
        handoffResult = 'expired';
        if (handoff.expires > Date.now() && handoff.expires <= Date.now() + 30000) {
          grant = handoff.grant; payload = handoff; handoffResult = 'ok';
        }
      }
    } catch (_) { handoffResult = 'unreadable'; }
    window.name = '';
    lifecycle('game.handoff', {result: handoffResult, provider: payload?.provider || null, savedId: payload?.id || null});
    if (location.pathname === '/10/pc/bilibiliWD_index.php') {
      if (payload?.provider !== 'bilibili') return;
      try {
        const saved = GM_getValue(SESSION_KEY, null);
        assert(saved?.id === payload.id && saved.provider === 'bilibili', 'SAVED_SESSION_EXPIRED', 'bili_handoff');
        const auth = validateBiliAuth(payload.bili);
        assert(auth.expires * 1000 > Date.now(), 'SAVED_SESSION_EXPIRED', 'bili_handoff');
        const result = validateBiliGrant(payload.grant);
        assert(result.account === saved.account, 'ACCOUNT_MISMATCH', 'bili_handoff');
        deliverBili(auth, result, payload.id);
      } catch (error) { console.error('[统一登录器]', {stage: 'bili_handoff', error: error.message}); }
      return;
    }
    if (payload?.provider === 'bilibili') return;
    if (payload?.provider === 'steam') {
      try {
        const saved = GM_getValue(SESSION_KEY, null);
        assert(saved?.id === payload.id && saved.provider === 'steam', 'SAVED_SESSION_EXPIRED', 'steam_handoff');
        const result = validateSteamGrant(grant);
        assert(result.account === saved.account, 'ACCOUNT_MISMATCH', 'steam_handoff');
        deliverSteam(result, payload.id);
      } catch (error) { console.error('[统一登录器]', {stage: 'steam_handoff', error: error.message}); }
      return;
    }
    if (!grant) return;
    if (['vivo', 'huawei', 'honor'].includes(payload?.provider)) {
      const saved = GM_getValue(SESSION_KEY, null);
      if (saved?.provider !== payload.provider || saved.id !== payload.id) return;
    }
    try { grant = validateGrant(grant); } catch (_) { return; }
    const channel = payload?.provider === 'honor' ? HONOR_CHANNEL : payload?.provider === 'huawei' ? HUAWEI_CHANNEL : payload?.provider === 'vivo' ? VIVO_CHANNEL : payload?.provider === 'xiaomi' ? XIAOMI_CHANNEL : payload?.provider === 'oppo' ? 320123 : 320023;
    let request = {...grant, channel_id: channel};
    Object.defineProperty(page, 'channel_id', {configurable: true, get: () => channel, set: () => {}});
    Object.defineProperty(page, 'ReqObj', {
      configurable: true, get: () => request,
      set: value => { request = {...value, ...grant, channel_id: channel}; }
    });

    return;
  }

  function validateSteamGrant(value) {
    const channel = String(value?.channel_id);
    assert(['120061', '320061'].includes(channel), 'STEAM_CHANNEL_MISMATCH', 'steam_grant');
    const grant = {...validateGrant(value), channel_id: channel};
    for (const key of ['channel_account', 'username', 'userAge', 'is_overseas']) {
      if (typeof value[key] === 'string' || typeof value[key] === 'number') {
        assert(String(value[key]).length <= 1024, 'RESPONSE_SCHEMA_CHANGED', 'steam_grant');
        grant[key] = value[key];
      }
    }
    return grant;
  }
  function deliverSteam(grant, savedId) {
    // Official GameMain 47a1fe4d1, 2026-09-21: EnterLoginScene waits for the
    // native Steam loginTicket unless called with true. platformLoginBack is
    // the exported, lexical-context-preserving entry for a server-issued grant.
    const channel = Number(grant.channel_id);
    let request = {...grant}, game, originalEntry, gate, timer, finished = false;
    let exported, exportInstalled = false;
    const previous = Object.getOwnPropertyDescriptor(page, 'Sgs');
    Object.defineProperty(page, 'channel_id', {configurable: true, get: () => channel, set: () => {}});
    Object.defineProperty(page, 'ReqObj', {configurable: true, get: () => request,
      set: value => { request = {...value, ...grant}; }});
    const getExport = () => exported;
    const restoreExport = () => {
      if (!exportInstalled) return;
      exportInstalled = false;
      const d = Object.getOwnPropertyDescriptor(page, 'Sgs');
      if (d?.get !== getExport || d?.set !== setExport) return;
      if (exported !== undefined) Object.defineProperty(page, 'Sgs',
        {value: exported, writable: true, configurable: true, enumerable: previous?.enumerable ?? true});
      else if (previous) Object.defineProperty(page, 'Sgs', previous);
      else delete page.Sgs;
    };
    const finish = reason => {
      if (finished) return;
      finished = true; clearTimeout(timer);
      if (game && gate && game.EnterLoginScene === gate) game.EnterLoginScene = originalEntry;
      restoreExport();
      if (reason) console.error('[统一登录器]', {stage: 'steam_handoff', available: false, reason});
    };
    const bind = value => {
      assert(typeof value?.EnterLoginScene === 'function' && typeof value?.platformLoginBack === 'function',
        'STEAM_GAME_CALLBACK_UNAVAILABLE', 'steam_handoff');
      game = value; originalEntry = game.EnterLoginScene;
      gate = function (...args) {
        if (finished) return originalEntry.apply(this, args);
        try {
          const saved = GM_getValue(SESSION_KEY, null);
          assert(saved?.id === savedId && saved.provider === 'steam' && saved.account === grant.account,
            'SAVED_SESSION_EXPIRED', 'steam_handoff');
          assert(String(page.ReqObj?.channel_id) === grant.channel_id, 'STEAM_CHANNEL_MISMATCH', 'steam_handoff');
          if (!game.parseConfiged || !game.preloaded) return originalEntry.apply(this, args);
          finish(); game.platformLoginBack({code: 0, data: grant});
          console.info('[统一登录器]', {stage: 'steam_handoff', available: true, source: 'Sgs.platformLoginBack'});
          grant = null;
        } catch (error) { finish(error.message); }
      };
      game.EnterLoginScene = gate;
      if (game.parseConfiged && game.preloaded) gate.call(game);
    };
    function setExport(value) {
      exported = value; restoreExport();
      try { bind(value); } catch (error) { finish(error.message); }
    }
    timer = setTimeout(() => finish('STEAM_GAME_CALLBACK_UNAVAILABLE'), 120000);
    window.addEventListener('pagehide', () => finish(), {once: true});
    try {
      if (page.Sgs) bind(page.Sgs);
      else {
        assert(!previous || previous.configurable, 'STEAM_EXPORT_UNAVAILABLE', 'steam_handoff');
        exported = previous?.value; exportInstalled = true;
        Object.defineProperty(page, 'Sgs', {configurable: true, enumerable: true, get: getExport, set: setExport});
      }
    } catch (error) { finish(error.message); }
  }

  function validateBiliAuth(value) {
    const auth = fields(value, ['uid', 'access_key'], 'bili_auth');
    assert(typeof value.uname === 'string' && value.uname.length <= 512,
      'BILI_AUTH_SCHEMA_CHANGED', 'bili_auth');
    const expires = Number(value.expires);
    assert(Number.isFinite(expires) && expires > 0 && expires < 1e11,
      'BILI_AUTH_SCHEMA_CHANGED', 'bili_auth');
    return {...auth, uname: value.uname, expires};
  }
  function validateBiliGrant(value) {
    assert(String(value?.channel_id) === '120133', 'BILI_CHANNEL_MISMATCH', 'bili_grant');
    const grant = {...validateGrant(value), channel_id: '120133'};
    if (value.channel_account !== undefined) grant.channel_account = fields(value, ['channel_account'], 'bili_grant').channel_account;
    return grant;
  }
  function deliverBili(auth, grant, savedId) {
    // Current official mainVersion 47a1fe4d1, checked 2026-09-21.
    // main.min.js SHA-256 553ec8dbba021c2c44fbd72580eaeb2acfa06d878676b9f54ba5ef34b3353fa2.
    // Sgs is the exported GameMain class. EnterLoginScene(false) displays the
    // Bilibili login button; platformLoginBack performs SetRequestInfo and then
    // EnterLoginScene(true). Reuse the already verified server grant exactly
    // when the official preload/config callbacks first request login entry.
    let complete = false, game = null, originalEntry = null, gate = null;
    let exportInstalled = false, exported;
    const previous = Object.getOwnPropertyDescriptor(page, 'Sgs');
    const deadline = Date.now() + 120000;
    const report = (available, reason) => console[available ? 'info' : 'error']('[统一登录器]',
      {stage: 'bili_handoff', available, source: 'Sgs.platformLoginBack', ...(reason ? {reason} : {})});
    const current = (requireChannel = false) => {
      const saved = GM_getValue(SESSION_KEY, null);
      assert(saved?.id === savedId && saved.provider === 'bilibili' && saved.account === grant.account &&
        auth.expires * 1000 > Date.now(), 'SAVED_SESSION_EXPIRED', 'bili_handoff');
      if (requireChannel || page.ReqObj?.channel_id !== undefined) {
        assert(String(page.ReqObj?.channel_id) === '120133', 'BILI_CHANNEL_MISMATCH', 'bili_handoff');
      }
      assert(Date.now() < deadline, 'BILI_GAME_CALLBACK_UNAVAILABLE', 'bili_handoff');
    };
    const getExport = () => exported;
    const restoreExport = () => {
      if (!exportInstalled) return;
      exportInstalled = false;
      const descriptor = Object.getOwnPropertyDescriptor(page, 'Sgs');
      if (descriptor?.get !== getExport || descriptor?.set !== setExport) return;
      if (exported !== undefined) Object.defineProperty(page, 'Sgs',
        {value: exported, writable: true, enumerable: previous?.enumerable ?? true, configurable: true});
      else if (previous) Object.defineProperty(page, 'Sgs', previous);
      else delete page.Sgs;
    };
    const finish = () => {
      complete = true; clearInterval(timer);
      if (game?.EnterLoginScene === gate) game.EnterLoginScene = originalEntry;
      restoreExport(); auth = null; grant = null;
    };
    const deliver = () => {
      current(true);
      assert(typeof page.BiLiBiLiLoginResult === 'function', 'BILI_GAME_CALLBACK_UNAVAILABLE', 'bili_handoff');
      const savedGetToken = game.GetWeGameToken;
      let accepted = false;
      // Preserve the official callback's PlatformID, GameID and username writes.
      // Its synchronous token exchange consumes the genuine grant already
      // returned by /bilibili/login, instead of issuing that request again.
      const useGrant = function () {
        assert(!accepted, 'BILI_DUPLICATE_DELIVERY', 'bili_handoff');
        current(true); accepted = true;
        game.GetWeGameToken = savedGetToken;
        game.EnterLoginScene = originalEntry;
        game.platformLoginBack({code: 0, data: grant});
      };
      try {
        game.GetWeGameToken = useGrant;
        page.BiLiBiLiLoginResult(0, '', auth.access_key, auth.uname, '9869');
        assert(accepted, 'BILI_GRANT_NOT_CONSUMED', 'bili_handoff');
        report(true);
      } finally {
        if (game.GetWeGameToken === useGrant) game.GetWeGameToken = savedGetToken;
        finish();
      }
    };
    const bind = candidate => {
      assert(candidate && typeof candidate.EnterLoginScene === 'function' &&
        typeof candidate.platformLoginBack === 'function' && typeof candidate.GetWeGameToken === 'function' &&
        typeof candidate.LoginTicketResult === 'function', 'BILI_GAME_CALLBACK_UNAVAILABLE', 'bili_handoff');
      game = candidate; originalEntry = game.EnterLoginScene;
      gate = function (...args) {
        if (complete) return originalEntry.apply(this, args);
        try {
          current(true);
          if (!game.parseConfiged || !game.preloaded) return originalEntry.apply(this, args);
          return deliver();
        } catch (error) { finish(); report(false, error.message); }
      };
      game.EnterLoginScene = gate;
      if (game.parseConfiged && game.preloaded) gate.call(game);
    };
    function setExport(value) {
      exported = value; restoreExport();
      try { bind(value); } catch (error) { finish(); report(false, error.message); }
    }
    const timer = setInterval(() => {
      if (complete) return;
      try { current(); } catch (error) { finish(); report(false, error.message); }
    }, 1000);
    window.addEventListener('pagehide', finish, {once: true});
    try {
      current();
      if (page.Sgs) bind(page.Sgs);
      else {
        // Capture the documented public export at assignment, before preload
        // completion can show its login button. Remove this accessor immediately.
        assert(!previous || previous.configurable, 'BILI_EXPORT_UNAVAILABLE', 'bili_handoff');
        exported = previous?.value; exportInstalled = true;
        Object.defineProperty(page, 'Sgs', {configurable: true, enumerable: true, get: getExport, set: setExport});
      }
    } catch (error) { finish(); report(false, error.message); }
  }

  const random = () => crypto.randomUUID().replaceAll('-', '');
  const sleep = ms => new Promise((resolve, reject) => {
    const owner = attempt;
    if (!owner?.requests) { setTimeout(resolve, ms); return; }
    let timer;
    const cancel = () => {
      clearTimeout(timer); owner.requests?.delete(cancel);
      reject(failure('REQUEST_CANCELLED', owner.stage || 'cancel'));
    };
    owner.requests.add(cancel);
    timer = setTimeout(() => { owner.requests?.delete(cancel); resolve(); }, ms);
  });
  const queryURL = (base, params) => base + '?' + new URLSearchParams(params);
  function parseURL(raw, hosts, stage) {
    let u;
    try { u = new URL(raw); } catch (_) { throw failure('ENDPOINT_INVALID', stage); }
    assert(u.protocol === 'https:' && hosts.has(u.hostname) && !u.username && !u.password &&
      (!u.port || u.port === '443'), 'ENDPOINT_DENIED', stage);
    return u;
  }
  function isProxy(raw) {
    try {
      const u = new URL(raw);
      return u.origin === 'https://imgcache.qq.com' && !u.username && !u.password &&
        u.pathname === '/open/connect/widget/mobile/login/proxy.htm';
    } catch (_) { return false; }
  }
  function uniqueParams(raw, stage) {
    const result = Object.create(null);
    for (const [k, v] of new URLSearchParams(raw)) {
      assert(!Object.hasOwn(result, k), 'DUPLICATE_FIELD', stage);
      result[k] = v;
    }
    return result;
  }
  function decodeJS(value) {
    // Parse literal escapes, never execute Tencent's returned script.
    return value.replace(/\\(x[0-9a-fA-F]{2}|u[0-9a-fA-F]{4}|[\\/'"])/g, (_, v) =>
      v[0] === 'x' || v[0] === 'u' ? String.fromCharCode(parseInt(v.slice(1), 16)) : v);
  }
  function hash33(value) {
    let hash = 0;
    for (const ch of value) hash = (Math.imul(hash, 33) + ch.charCodeAt(0)) | 0;
    return hash & 0x7fffffff;
  }

  // Local QR encoder adapted from src/qrcode.js; no CDN or QR upload service.
  // Preserve timing modules at (6,8)/(8,6) when reserving format information.
  const encodeBiliQR = (() => {
  const ECC_CODEWORDS_PER_BLOCK = {
    L: [-1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28,
      28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
    M: [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26,
      26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28],
    Q: [-1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30,
      28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
    H: [-1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28,
      30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
  };
  const NUM_ERROR_CORRECTION_BLOCKS = {
    L: [-1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8,
      8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25],
    M: [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16,
      17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49],
    Q: [-1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20,
      23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68],
    H: [-1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25,
      25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81],
  };
  const ECC_FORMAT_BITS = { L: 1, M: 0, Q: 3, H: 2 };

  // 版本 v 的数据模块总位数（扣掉定位、校正、时序与格式/版本信息占位）。
  // 用公式而不是查表：这一段是纯几何，能算就不该抄。
  function rawDataModules(version) {
    let result = (16 * version + 128) * version + 64;
    if (version >= 2) {
      const numAlign = Math.floor(version / 7) + 2;
      result -= (25 * numAlign - 10) * numAlign - 55;
      if (version >= 7) result -= 36;
    }
    return result;
  }
  function dataCodewords(version, ecc) {
    return Math.floor(rawDataModules(version) / 8)
      - ECC_CODEWORDS_PER_BLOCK[ecc][version] * NUM_ERROR_CORRECTION_BLOCKS[ecc][version];
  }
  function alignmentPositions(version) {
    if (version === 1) return [];
    const numAlign = Math.floor(version / 7) + 2;
    const size = version * 4 + 17;
    const step = version === 32 ? 26
      : Math.ceil((version * 4 + 4) / (numAlign * 2 - 2)) * 2;
    const result = [6];
    for (let pos = size - 7; result.length < numAlign; pos -= step) result.splice(1, 0, pos);
    return result;
  }

  // ---- GF(256) 与 RS 纠错 ----
  const GF_EXP = new Uint8Array(512);
  const GF_LOG = new Uint8Array(256);
  (function buildGaloisTables() {
    let x = 1;
    for (let i = 0; i < 255; i += 1) {
      GF_EXP[i] = x;
      GF_LOG[x] = i;
      x <<= 1;
      if (x & 0x100) x ^= 0x11d;
    }
    for (let i = 255; i < 512; i += 1) GF_EXP[i] = GF_EXP[i - 255];
  }());
  function gfMul(a, b) {
    if (a === 0 || b === 0) return 0;
    return GF_EXP[GF_LOG[a] + GF_LOG[b]];
  }
  function rsGeneratorPoly(degree) {
    let poly = [1];
    for (let i = 0; i < degree; i += 1) {
      const next = new Array(poly.length + 1).fill(0);
      for (let j = 0; j < poly.length; j += 1) {
        next[j] ^= gfMul(poly[j], 1);
        next[j + 1] ^= gfMul(poly[j], GF_EXP[i]);
      }
      poly = next;
    }
    return poly;
  }
  function rsRemainder(data, degree) {
    const generator = rsGeneratorPoly(degree);
    const result = new Array(degree).fill(0);
    for (const byte of data) {
      const factor = byte ^ result[0];
      result.shift();
      result.push(0);
      for (let i = 0; i < degree; i += 1) {
        result[i] ^= gfMul(generator[i + 1], factor);
      }
    }
    return result;
  }

  // ---- 位流 ----
  function toUtf8Bytes(text) {
    const out = [];
    for (const ch of String(text)) {
      const code = ch.codePointAt(0);
      if (code < 0x80) out.push(code);
      else if (code < 0x800) {
        out.push(0xc0 | (code >> 6), 0x80 | (code & 0x3f));
      } else if (code < 0x10000) {
        out.push(0xe0 | (code >> 12), 0x80 | ((code >> 6) & 0x3f), 0x80 | (code & 0x3f));
      } else {
        out.push(0xf0 | (code >> 18), 0x80 | ((code >> 12) & 0x3f),
          0x80 | ((code >> 6) & 0x3f), 0x80 | (code & 0x3f));
      }
    }
    return out;
  }
  function charCountBits(version) {
    return version <= 9 ? 8 : 16;
  }

  function buildCodewords(bytes, version, ecc) {
    const bits = [];
    const push = (value, length) => {
      for (let i = length - 1; i >= 0; i -= 1) bits.push((value >> i) & 1);
    };
    push(0b0100, 4);                       // 字节模式
    push(bytes.length, charCountBits(version));
    for (const byte of bytes) push(byte, 8);

    const capacityBits = dataCodewords(version, ecc) * 8;
    push(0, Math.min(4, capacityBits - bits.length));   // 终止符
    while (bits.length % 8 !== 0) bits.push(0);
    const data = [];
    for (let i = 0; i < bits.length; i += 8) {
      let byte = 0;
      for (let j = 0; j < 8; j += 1) byte = (byte << 1) | bits[i + j];
      data.push(byte);
    }
    // 填充字节交替 0xEC / 0x11，直到填满数据容量。
    for (let pad = 0xec; data.length < dataCodewords(version, ecc); pad ^= 0xec ^ 0x11) {
      data.push(pad);
    }

    // 分块、逐块算纠错、再按列交织。
    const numBlocks = NUM_ERROR_CORRECTION_BLOCKS[ecc][version];
    const eccLen = ECC_CODEWORDS_PER_BLOCK[ecc][version];
    const shortBlockLen = Math.floor(data.length / numBlocks);
    const numShortBlocks = numBlocks - (data.length % numBlocks);
    const blocks = [];
    for (let i = 0, offset = 0; i < numBlocks; i += 1) {
      const length = shortBlockLen + (i < numShortBlocks ? 0 : 1);
      const block = data.slice(offset, offset + length);
      offset += length;
      blocks.push({ data: block, ecc: rsRemainder(block, eccLen) });
    }
    const result = [];
    for (let i = 0; i < shortBlockLen + 1; i += 1) {
      for (let b = 0; b < numBlocks; b += 1) {
        if (i < blocks[b].data.length) result.push(blocks[b].data[i]);
      }
    }
    for (let i = 0; i < eccLen; i += 1) {
      for (let b = 0; b < numBlocks; b += 1) result.push(blocks[b].ecc[i]);
    }
    return result;
  }

  // ---- 矩阵 ----
  function createMatrix(version) {
    const size = version * 4 + 17;
    const modules = [];
    const reserved = [];
    for (let y = 0; y < size; y += 1) {
      modules.push(new Uint8Array(size));
      reserved.push(new Uint8Array(size));
    }
    return { size, modules, reserved };
  }
  function setFunction(m, x, y, dark) {
    if (x < 0 || y < 0 || x >= m.size || y >= m.size) return;
    m.modules[y][x] = dark ? 1 : 0;
    m.reserved[y][x] = 1;
  }
  function drawFinder(m, cx, cy) {
    for (let dy = -4; dy <= 4; dy += 1) {
      for (let dx = -4; dx <= 4; dx += 1) {
        const dist = Math.max(Math.abs(dx), Math.abs(dy));
        setFunction(m, cx + dx, cy + dy, dist !== 2 && dist !== 4);
      }
    }
  }
  function drawFunctionPatterns(m, version, ecc) {
    const { size } = m;
    for (let i = 0; i < size; i += 1) {
      setFunction(m, 6, i, i % 2 === 0);
      setFunction(m, i, 6, i % 2 === 0);
    }
    drawFinder(m, 3, 3);
    drawFinder(m, size - 4, 3);
    drawFinder(m, 3, size - 4);

    const positions = alignmentPositions(version);
    for (let i = 0; i < positions.length; i += 1) {
      for (let j = 0; j < positions.length; j += 1) {
        // 三个定位图案的角落不放校正图案。
        if ((i === 0 && j === 0) || (i === 0 && j === positions.length - 1)
          || (i === positions.length - 1 && j === 0)) continue;
        for (let dy = -2; dy <= 2; dy += 1) {
          for (let dx = -2; dx <= 2; dx += 1) {
            setFunction(m, positions[i] + dx, positions[j] + dy,
              Math.max(Math.abs(dx), Math.abs(dy)) !== 1);
          }
        }
      }
    }
    // 格式信息占位（掩模确定后再写真值）与固定的暗模块。
    for (let i = 0; i < 9; i += 1) {
      if (i === 6) continue;
      setFunction(m, i, 8, false);
      setFunction(m, 8, i, false);
    }
    for (let i = 0; i < 8; i += 1) {
      setFunction(m, size - 1 - i, 8, false);
      setFunction(m, 8, size - 1 - i, false);
    }
    setFunction(m, 8, size - 8, true);
    if (version >= 7) {
      let rem = version;
      for (let i = 0; i < 12; i += 1) rem = (rem << 1) ^ ((rem >>> 11) * 0x1f25);
      const bits = (version << 12) | rem;
      for (let i = 0; i < 18; i += 1) {
        const bit = ((bits >>> i) & 1) === 1;
        setFunction(m, i % 3 + size - 8 - 3, Math.floor(i / 3), bit);
        setFunction(m, Math.floor(i / 3), i % 3 + size - 8 - 3, bit);
      }
    }
    void ecc;
  }
  function drawFormatBits(m, ecc, mask) {
    const data = (ECC_FORMAT_BITS[ecc] << 3) | mask;
    let rem = data;
    for (let i = 0; i < 10; i += 1) rem = (rem << 1) ^ ((rem >>> 9) * 0x537);
    const bits = ((data << 10) | rem) ^ 0x5412;
    const { size } = m;
    for (let i = 0; i <= 5; i += 1) setFunction(m, 8, i, ((bits >>> i) & 1) === 1);
    setFunction(m, 8, 7, ((bits >>> 6) & 1) === 1);
    setFunction(m, 8, 8, ((bits >>> 7) & 1) === 1);
    setFunction(m, 7, 8, ((bits >>> 8) & 1) === 1);
    for (let i = 9; i < 15; i += 1) setFunction(m, 14 - i, 8, ((bits >>> i) & 1) === 1);
    for (let i = 0; i < 8; i += 1) {
      setFunction(m, size - 1 - i, 8, ((bits >>> i) & 1) === 1);
    }
    for (let i = 8; i < 15; i += 1) {
      setFunction(m, 8, size - 15 + i, ((bits >>> i) & 1) === 1);
    }
    setFunction(m, 8, size - 8, true);
  }
  function drawCodewords(m, codewords) {
    const { size } = m;
    let index = 0;
    for (let right = size - 1; right >= 1; right -= 2) {
      if (right === 6) right = 5;
      for (let vert = 0; vert < size; vert += 1) {
        for (let j = 0; j < 2; j += 1) {
          const x = right - j;
          const upward = ((right + 1) & 2) === 0;
          const y = upward ? size - 1 - vert : vert;
          if (m.reserved[y][x]) continue;
          const bit = index < codewords.length * 8
            ? (codewords[index >>> 3] >>> (7 - (index & 7))) & 1 : 0;
          m.modules[y][x] = bit;
          index += 1;
        }
      }
    }
  }
  function maskCondition(mask, x, y) {
    switch (mask) {
      case 0: return (x + y) % 2 === 0;
      case 1: return y % 2 === 0;
      case 2: return x % 3 === 0;
      case 3: return (x + y) % 3 === 0;
      case 4: return (Math.floor(x / 3) + Math.floor(y / 2)) % 2 === 0;
      case 5: return (x * y) % 2 + (x * y) % 3 === 0;
      case 6: return ((x * y) % 2 + (x * y) % 3) % 2 === 0;
      default: return ((x + y) % 2 + (x * y) % 3) % 2 === 0;
    }
  }
  function applyMask(m, mask) {
    for (let y = 0; y < m.size; y += 1) {
      for (let x = 0; x < m.size; x += 1) {
        if (m.reserved[y][x]) continue;
        if (maskCondition(mask, x, y)) m.modules[y][x] ^= 1;
      }
    }
  }
  function penaltyScore(m) {
    const { size, modules } = m;
    let score = 0;
    const runScore = run => (run >= 5 ? 3 + (run - 5) : 0);
    for (let y = 0; y < size; y += 1) {
      let run = 1;
      for (let x = 1; x < size; x += 1) {
        if (modules[y][x] === modules[y][x - 1]) run += 1;
        else { score += runScore(run); run = 1; }
      }
      score += runScore(run);
    }
    for (let x = 0; x < size; x += 1) {
      let run = 1;
      for (let y = 1; y < size; y += 1) {
        if (modules[y][x] === modules[y - 1][x]) run += 1;
        else { score += runScore(run); run = 1; }
      }
      score += runScore(run);
    }
    for (let y = 0; y < size - 1; y += 1) {
      for (let x = 0; x < size - 1; x += 1) {
        const v = modules[y][x];
        if (v === modules[y][x + 1] && v === modules[y + 1][x] && v === modules[y + 1][x + 1]) {
          score += 3;
        }
      }
    }
    const pattern = [1, 0, 1, 1, 1, 0, 1];
    const matches = (get, i, length) => {
      if (i + 11 > length) return false;
      for (let k = 0; k < 7; k += 1) if (get(i + k) !== pattern[k]) return false;
      for (let k = 7; k < 11; k += 1) if (get(i + k) !== 0) return false;
      return true;
    };
    for (let y = 0; y < size; y += 1) {
      for (let x = 0; x < size; x += 1) {
        if (matches(i => modules[y][i], x, size)) score += 40;
        if (matches(i => modules[i][x], y, size)) score += 40;
      }
    }
    let dark = 0;
    for (let y = 0; y < size; y += 1) for (let x = 0; x < size; x += 1) dark += modules[y][x];
    const percent = (dark * 100) / (size * size);
    score += Math.floor(Math.abs(percent - 50) / 5) * 10;
    return score;
  }

  function chooseVersion(byteLength, ecc, minVersion) {
    for (let version = Math.max(1, minVersion || 1); version <= 40; version += 1) {
      const capacity = dataCodewords(version, ecc) * 8 - 4 - charCountBits(version);
      if (byteLength * 8 <= capacity) return version;
    }
    return 0;
  }

  // 编码入口：返回 { size, modules }，modules[y][x] 为 1 表示暗模块。
  function encodeQr(text, { ecc = 'H', minVersion = 1 } = {}) {
    const level = ECC_CODEWORDS_PER_BLOCK[ecc] ? ecc : 'H';
    const bytes = toUtf8Bytes(text);
    const version = chooseVersion(bytes.length, level, minVersion);
    if (!version) return null;
    const codewords = buildCodewords(bytes, version, level);
    const matrix = createMatrix(version);
    drawFunctionPatterns(matrix, version, level);
    drawCodewords(matrix, codewords);

    let best = null;
    for (let mask = 0; mask < 8; mask += 1) {
      const trial = createMatrix(version);
      drawFunctionPatterns(trial, version, level);
      drawCodewords(trial, codewords);
      applyMask(trial, mask);
      drawFormatBits(trial, level, mask);
      const score = penaltyScore(trial);
      if (!best || score < best.score) best = { score, matrix: trial, mask };
    }
    return { size: best.matrix.size, modules: best.matrix.modules, version, mask: best.mask };
  }
    return encodeQr;
  })();

  // Capture this attempt's cookies from response headers and pin them on later
  // requests. Never read the user's unrelated browser cookies or use GM_cookie.
  class Cookies {
    constructor() { this.items = new Map(); }
    read(headers, rawURL) {
      const url = new URL(rawURL);
      for (const match of headers.matchAll(/^set-cookie:\s*([^\r\n]+)/gim)) {
        // Some transports combine header lines. Expires contains a comma too.
        for (const line of match[1].split(/,(?=\s*[^;,\s=]+=)/)) {
          const [first, ...attributes] = line.split(';');
          const equal = first.indexOf('=');
          if (equal < 1) continue;
          const name = first.slice(0, equal).trim(), value = first.slice(equal + 1).trim();
          if (!/^[\w!#$%&'*+.^`|~-]+$/.test(name) || /[\r\n;]/.test(value)) continue;
          const attr = Object.create(null);
          for (const part of attributes) {
            const i = part.indexOf('=');
            attr[(i < 0 ? part : part.slice(0, i)).trim().toLowerCase()] = i < 0 ? '' : part.slice(i + 1).trim();
          }
          const domain = (attr.domain || url.hostname).replace(/^\./, '').toLowerCase();
          if (url.hostname !== domain && !url.hostname.endsWith('.' + domain)) continue;
          if (!domain.includes('.')) continue;
          const path = attr.path?.startsWith('/') ? attr.path : url.pathname.slice(0, url.pathname.lastIndexOf('/') + 1) || '/';
          const key = domain + '\n' + path + '\n' + name;
          if (attr['max-age'] === '0' || (attr.expires && Date.parse(attr.expires) < Date.now())) {
            this.items.delete(key); continue;
          }
          this.items.set(key, {name, value, domain, path, hostOnly: !attr.domain});
        }
      }
    }
    forURL(rawURL) {
      const u = new URL(rawURL);
      return [...this.items.values()].filter(c =>
        (u.hostname === c.domain || (!c.hostOnly && u.hostname.endsWith('.' + c.domain))) &&
        (u.pathname === c.path || (u.pathname.startsWith(c.path) &&
          (c.path.endsWith('/') || u.pathname[c.path.length] === '/'))));
    }
    header(url) { return this.forURL(url).map(c => c.name + '=' + c.value).join('; '); }
    qrsig() {
      const values = this.forURL('https://ssl.ptlogin2.qq.com/ptqrlogin').filter(c => c.name === 'qrsig');
      assert(values.length === 1 && values[0].value, 'QQ_QRSIG_UNAVAILABLE', 'qq_qr');
      return values[0].value;
    }
    clear() { this.items.clear(); }
  }

  const diagnostics = [];
  let attempt = null, webAuthorization = null, busy = false, disposed = false, attemptGeneration = 0;
  let middle = null, ui = null, releaseLock = null;
  let microError = null; // 微端桥用：最近一次失败的 {code, stage}，start／cancel 时清空
  function record(stage, started, status, code) {
    const entry = {version: VERSION, stage, ms: Math.round(performance.now() - started), status, ...(code ? {code} : {})};
    diagnostics.push(entry);
    if (diagnostics.length > 80) diagnostics.shift();
    console.info('[统一登录器]', JSON.stringify(entry)); // No bodies, query strings, cookies or credentials.
  }
  function requestDiagnostic(a, stage, url, method, mode) {
    if (!['honor', 'xiaomi'].includes(a.provider)) return () => {};
    const u = new URL(url), started = performance.now(), previous = a.lastResponse;
    let ended = false;
    const base = {stage, method, endpoint: u.origin + u.pathname, mode,
      cookieCount: a.cookies.forURL(url).length,
      ...(previous ? {lastResponse: previous} : {})};
    const update = (event, response, error) => {
      if (attempt !== a || disposed || ended) return;
      if (event !== 'request') ended = true;
      const detail = {...base, event, ms: Math.round(performance.now() - started)};
      if (response) {
        detail.status = Number.isFinite(response.status) ? response.status : 0;
        if (Number.isInteger(response.readyState)) detail.readyState = response.readyState;
        detail.hasResponseHeaders = !!response.responseHeaders;
        const target = responseHeader(response.responseHeaders, 'location');
        detail.hasLocation = !!target;
        if (target) {
          try {
            const next = new URL(target, url);
            detail.locationScheme = next.protocol;
            detail.locationEndpoint = next.origin + next.pathname;
          } catch (_) {}
        }
        detail.setCookieCount = (String(response.responseHeaders || '').match(/^set-cookie:/gim) || []).length;
        detail.responseLength = typeof response.responseText === 'string' ? response.responseText.length : 0;
      }
      // Browser errors can embed full URLs. Retain their diagnostic identifiers
      // and standard messages, never account values, response bodies or headers.
      const messages = [response?.statusText, response?.error, response?.message, error?.message]
        .filter(v => typeof v === 'string').join('\n');
      const networkCode = /\b(?:net::)?ERR_[A-Z_]+\b/.exec(messages)?.[0];
      const reason = ['Failed to fetch', 'Network request failed', 'Failed to execute',
        'NetworkError when attempting to fetch resource.', 'Load failed'].find(v => messages.includes(v));
      if (networkCode) detail.networkCode = networkCode;
      if (reason) detail.reason = reason;
      if (error && /^[A-Z][A-Z_0-9-]*$/.test(error.message)) detail.error = error.message;
      a.requestDiagnostic = detail;
      if (event !== 'request') a.lastResponse = {stage, event, status: detail.status ?? 0};
      if (error && a.provider === 'honor') error.requestDiagnostic = detail;
      if (a.provider === 'honor' && ui?.output) ui.output.textContent = JSON.stringify({version: VERSION, ...detail}, null, 2);
      console.info('[统一登录器]', JSON.stringify({version: VERSION, ...detail}));
    };
    update('request');
    return update;
  }
  function active(a) {
    assert(!disposed && attempt === a && Date.now() < a.expires, 'ATTEMPT_EXPIRED', a.stage);
    if (a.savedId) {
      const saved = GM_getValue(SESSION_KEY, null);
      assert(saved?.id === a.savedId, 'SAVED_SESSION_EXPIRED', a.stage);
    }
  }
  function transport(a, url, options = {}) {
    active(a);
    const stage = options.stage || a.stage;
    const hosts = options.qq ? QQ_HOSTS : options.wx ? WX_HOSTS : options.oppo ? OPPO_HOSTS : API_HOSTS;
    const timeout = options.timeout || 20000;
    parseURL(url, hosts, stage);
    const started = performance.now();
    const diagnostic = requestDiagnostic(a, stage, url, options.body === undefined ? 'GET' : 'POST', 'GM_XHR');
    return new Promise((resolve, reject) => {
      let settled = false, handle;
      const finish = (error, response) => {
        if (settled) return;
        settled = true; clearTimeout(timer); a.requests.delete(cancel);
        record(stage, started, response?.status || 0, error?.message);
        if (error) reject(error); else resolve(response);
      };
      const cancel = () => { finish(failure('REQUEST_CANCELLED', stage)); handle?.abort(); };
      const timer = setTimeout(() => { finish(failure('REQUEST_TIMEOUT', stage)); handle?.abort(); }, timeout);
      a.requests.add(cancel);
      const received = response => {
        if (settled) return;
        try {
          active(a);
          const finalURL = response.finalUrl || url;
          if (!(options.qq && isProxy(finalURL))) parseURL(finalURL, hosts, stage);
          assert(response.status >= 200 && response.status < 300, 'HTTP_' + response.status, stage);
          const length = options.binary ? response.response?.byteLength : response.responseText?.length;
          assert(Number.isFinite(length) && length <= (options.limit || 1048576), 'RESPONSE_TOO_LARGE', stage);
          if (options.qq || options.oppo) a.cookies.read(response.responseHeaders || '', finalURL);
          diagnostic('onload', response); finish(null, response);
        } catch (error) { diagnostic('onload', response, error); finish(error, response); return; }
      };
      try {
        handle = GM_xmlhttpRequest({
          method: options.body === undefined ? 'GET' : 'POST', url,
          // Do not set anonymous/redirect/fetch: they force fetch mode in Chrome
          // and can hide Set-Cookie. Native XHR follows the official HTTPS chain.
          timeout, nocache: true, cookieScope: a.state,
          ...(options.wx || options.form ? {anonymous: true} : {}),
          ...(options.binary ? {responseType: 'arraybuffer'} : {}),
          ...(options.qq || options.oppo ? {cookie: a.cookies.header(url)} : {}),
          headers: options.qq ? {'User-Agent': UA, 'Accept': '*/*',
            ...(a.loginURL ? {Referer: a.loginURL} : {})} : options.wx ?
            {'User-Agent': WX_UA, 'Accept': '*/*'} : options.oppo ? options.headers :
            {'Accept': 'application/json',
              'Content-Type': options.form ? 'application/x-www-form-urlencoded' : 'application/json'},
          data: options.body === undefined ? undefined : options.form ? new URLSearchParams(options.body).toString() : JSON.stringify(options.body),
          onload: received,
          onerror: r => { const e = failure('NETWORK_ERROR', stage); diagnostic('onerror', r, e); finish(e, r); },
          ontimeout: r => { const e = failure('REQUEST_TIMEOUT', stage); diagnostic('ontimeout', r, e); finish(e, r); },
          onabort: r => { const e = failure('REQUEST_CANCELLED', stage); diagnostic('onabort', r, e); finish(e, r); }
        });
      } catch (cause) {
        const error = failure('GM_REQUEST_UNAVAILABLE', stage);
        diagnostic('throw', {message: cause?.message}, error); finish(error);
      }
    });
  }
  async function json(a, stage, url, body) {
    a.stage = stage;
    const response = await transport(a, url, {body, stage, limit: 131072});
    let value;
    try { value = JSON.parse(response.responseText); } catch (_) { throw failure('INVALID_JSON', stage); }
    assert(value && typeof value === 'object' && !Array.isArray(value), 'RESPONSE_SCHEMA_CHANGED', stage);
    return value;
  }
  function success(value, stage) {
    assert(value.code === 0, 'OFFICIAL_REJECTED_' + (Number.isInteger(value.code) ? value.code : 'UNKNOWN'), stage);
    return value;
  }
