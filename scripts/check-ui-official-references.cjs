// Only public primary-reference metadata; never persist licensed source bodies.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const output=process.argv[2]; assert(output && !fs.existsSync(output),'Use a fresh JSON output path.');
const references=[
  ['HeroUI v3.2.8 Select','https://raw.githubusercontent.com/heroui-inc/heroui/v3.2.8/packages/react/src/components/select/select.tsx',['SelectPopover','placement']],
  ['HeroUI v3.2.8 Popover','https://raw.githubusercontent.com/heroui-inc/heroui/v3.2.8/packages/react/src/components/popover/popover.tsx',['Popover']],
  ['HeroUI Pro Navbar rolling docs','https://heroui.pro/docs/react/components/navbar',['Navbar','height']],
  ['HeroUI Pro Sidebar rolling docs','https://heroui.pro/docs/react/components/sidebar',['Sidebar','reduceMotion']],
  ['Windows GetParent owner semantics','https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getparent',['WS_POPUP','owner']],
  ['Windows GW_OWNER','https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindow',['GW_OWNER']],
  ['WebView2 suspend','https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.trysuspendasync',['TrySuspendAsync']]
];
(async()=>{
  const pages=await Promise.all(references.map(async([topic,url,terms])=>{
    try {const r=await fetch(url,{signal:AbortSignal.timeout(20000)}),body=await r.text();
      return {topic,url,checkedAt:new Date().toISOString(),status:r.status,bytes:Buffer.byteLength(body),
        sha256:crypto.createHash('sha256').update(body).digest('hex'),title:body.match(/<title[^>]*>([\s\S]*?)<\/title>/i)?.[1]??null,
        terms:terms.map(term=>({term,present:body.includes(term)}))};
    } catch(error) { return {topic,url,error:String(error.message)}; }
  }));
  const installed=['@heroui/react','@heroui/styles','@heroui-pro/react'].map(name=>{
    const file=path.join('src-ui/node_modules',name,'package.json'),data=JSON.parse(fs.readFileSync(file,'utf8'));
    return {name,version:data.version,peerDependencies:data.peerDependencies,sha256:crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex')};
  });
  fs.mkdirSync(path.dirname(output),{recursive:true});
  const result={checkedAt:new Date().toISOString(),installed,pages,
    policy:'Fixed HeroUI v3.2.8 source; Pro pages are rolling, NOT a version1.0.1 snapshot. Installed declarations must be cross-checked. HTTP200/keyword presence alone is NOT compatibility certification. Authorization inherited from explicit project user record. No purchase, credentials or licensed body stored.'};
  fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result,null,2));
})().catch(error=>{console.error(error);process.exitCode=1});
