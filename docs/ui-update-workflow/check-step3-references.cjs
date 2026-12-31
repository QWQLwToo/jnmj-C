// Official-reference metadata only: never fetch a production update or save licensed code.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const refs=[
 ['GitHub asset digest','https://docs.github.com/en/rest/releases/assets',['digest','sha256:']],
 ['Windows trust flags','https://learn.microsoft.com/en-us/windows/win32/api/wintrust/ns-wintrust-wintrust_data',['WTD_CACHE_ONLY_URL_RETRIEVAL','WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT']],
 ['Windows signature result','https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust',['WinVerifyTrust']],
 ['Windows App SDK 1.6 hide','https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.windowing.appwindow.hide?view=windows-app-sdk-1.6',['AppWindow']],
 ['HeroUI rolling ProgressBar','https://heroui.com/docs/react/components/progress-bar',['ProgressBar']],
 ['HeroUI rolling Select','https://heroui.com/docs/react/components/select',['Select']],
 ['HeroUI rolling Modal','https://heroui.com/docs/react/components/modal',['Modal']],
 ['HeroUI fixed v3.2.8 source','https://github.com/heroui-inc/heroui/blob/v3.2.8/packages/react/src/components/progress-bar/progress-bar.tsx',['v3.2.8']],
];
(async()=>{
 const pages=await Promise.all(refs.map(async([topic,url,terms])=>{
  try {const r=await fetch(url,{signal:AbortSignal.timeout(20000)}),body=await r.text();
   return {topic,url,status:r.status,title:body.match(/<title[^>]*>([\s\S]*?)<\/title>/i)?.[1],bytes:Buffer.byteLength(body),sha256:crypto.createHash('sha256').update(body).digest('hex'),terms:terms.map(term=>({term,present:body.includes(term)}))};
  }catch(e){return {topic,url,error:e.message};}
 }));
 const target=path.join(__dirname,'evidence/step3/official-references.json');fs.mkdirSync(path.dirname(target),{recursive:true});
 fs.writeFileSync(target,JSON.stringify({checkedAt:new Date().toISOString(),method:'Direct HTTPS primary references; web search/open returned no content. Rolling docs cross-checked against installed versions and local v3 examples. Metadata only, no copied bodies.',pages},null,2)+'\n');
 if(pages.some(p=>p.status!==200||p.terms.some(t=>!t.present)))throw Error('Reference check failed; inspect saved metadata');
 console.log('Eight official references checked; metadata saved.');
})();
