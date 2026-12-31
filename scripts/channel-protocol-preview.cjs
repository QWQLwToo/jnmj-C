/* Local-only protocol preview. No credentials, accounts or external requests. */
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '..');
const bridge = path.join(root, 'src-csharp/Jinnangdai.Resources/LoginBridge');
const manifest = JSON.parse(fs.readFileSync(path.join(bridge, 'bundle.json'), 'utf8'));
const source = manifest.map(file => fs.readFileSync(path.join(bridge, file), 'utf8').trimEnd()).join('\n');
// Only the origin guard changes to permit this loopback test host. Protocol and
// UI bridge bodies are the real repository sources, assembled in manifest order.
const localSource = source.replace("const ORIGIN = 'https://web.sanguosha.com';", 'const ORIGIN = location.origin;');
if (localSource === source) throw new Error('Origin guard fixture is out of date');
const html = `<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>渠道协议 · 本地失败与取消检查</title>
<style>body{font:16px system-ui;margin:40px;max-width:900px;color:#dbe5ef;background:#101824}h1{font-size:26px}section{background:#1c2939;border-radius:14px;padding:24px;margin:20px 0}button,select{font:inherit;margin:6px;padding:10px 16px;border-radius:8px;border:1px solid #61768d}button{cursor:pointer}pre{white-space:pre-wrap;overflow-wrap:anywhere}small{color:#aabbd0}</style>
<h1>渠道协议本地检查</h1><p>真实登录脚本＋受控网络失败。此页不连接账号服务，不代表真实渠道验收。</p>
<section><label>模拟网络 <select id="network"><option value="offline">连接失败</option><option value="timeout">请求超时</option><option value="pending">保持请求直到取消</option></select></label><br>
<button data-provider="steam">开始 Steam</button><button data-provider="qq">开始 QQ</button><button data-provider="huawei">开始华为</button><button id="cancel">取消／返回</button><button id="retry">重试当前渠道</button></section>
<section><button data-web="qq">Web QQ URL</button><button data-web="steam">Web Steam URL</button><button data-web="huawei">Web Huawei URL</button><button id="web-cancel">Cancel web request</button><pre id="web-result">No web request</pre></section>
<section><h2>安全会话摘要</h2><pre id="status">等待脚本挂载</pre><small id="counts"></small></section>
<script>
window.unsafeWindow=window; window.__JND_HOST={kind:'micro'};
const store=new Map(); window.GM_getValue=(k,f)=>store.has(k)?structuredClone(store.get(k)):f;
window.GM_setValue=(k,v)=>store.set(k,structuredClone(v)); window.GM_deleteValue=k=>store.delete(k);
let requests=0,aborts=0,current='steam',webRequest=0;
window.GM_xmlhttpRequest=d=>{requests++;const mode=document.getElementById('network').value;
 const timer=mode==='pending'?null:setTimeout(()=>mode==='timeout'?d.ontimeout?.({}):d.onerror?.({}),100);
 return {abort(){aborts++;clearTimeout(timer);d.onabort?.({});}};};
</script><script src="/bridge.js"></script><script>
const api=window.__JND_UNIFIED_LOGIN;
function render(){document.getElementById('status').textContent=JSON.stringify(api.getSession(),null,2);document.getElementById('counts').textContent='模拟请求 '+requests+' · 取消 '+aborts+' · 注册渠道 '+api.providers.length;}
api.subscribeSession(render);setInterval(render,100);
document.querySelectorAll('[data-provider]').forEach(b=>b.onclick=()=>{current=b.dataset.provider;api.start(current).catch(()=>{}).finally(render);render();});
document.querySelectorAll('[data-web]').forEach(b=>b.onclick=()=>{const provider=b.dataset.web, request=++webRequest;
 document.getElementById('web-result').textContent='Request '+request+' started';
 api.webURL(provider,request).then(url=>{if(request===webRequest)document.getElementById('web-result').textContent='Authorization URL ready for '+new URL(url).hostname;},
 error=>{if(request===webRequest)document.getElementById('web-result').textContent='Request '+request+' failed: '+String(error?.message||error);}).finally(render);render();});
document.getElementById('web-cancel').onclick=()=>{api.cancelWeb(webRequest);document.getElementById('web-result').textContent='Web request cancelled';render();};
document.getElementById('cancel').onclick=()=>{api.cancel();render();};
document.getElementById('retry').onclick=()=>api.start(current).catch(()=>{}).finally(render);
window.fixtureFacts=()=>({requests,aborts,providers:api.providers,state:api.getSession(),hasLegacyQrChannel:typeof api.get==='function'});
</script></html>`;
http.createServer((request,response)=>{
 if(request.url==='/bridge.js'){response.writeHead(200,{'Content-Type':'application/javascript; charset=utf-8'});response.end(localSource);}
 else if(request.url==='/favicon.ico'){response.writeHead(204);response.end();}
 else if(request.url==='/'){response.writeHead(200,{'Content-Type':'text/html; charset=utf-8'});response.end(html);}
 else{response.writeHead(404);response.end();}
}).listen(5197,'127.0.0.1',()=>process.stdout.write('Protocol fixture http://127.0.0.1:5197 (loopback only)\n'));
