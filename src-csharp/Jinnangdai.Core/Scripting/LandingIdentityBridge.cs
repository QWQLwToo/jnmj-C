using System.Text.Json;
using Jinnangdai.Core.Security;

namespace Jinnangdai.Core.Scripting;

internal static class LandingIdentityBridge
{
    internal static string Build(string entry, int slot) => "(() => {const allowed=" + JsonSerializer.Serialize(CredentialOriginPolicy.Hosts(entry)) + ";const slot=" + slot + ";" + """
        if(location.protocol!=='https:'||!allowed.includes(location.hostname)||location.port&&location.port!=='443')return;
        if(window.__JND_LANDING_IDENTITY)return;window.__JND_LANDING_IDENTITY=true;
        let last='',checks=0,stopped=false;
        const clean=s=>String(s||'').replace(/^[【\[（(]|[】\]）)]$/g,'').trim();
        function check(){
          if(stopped||document.hidden||++checks>120)return;
          const logout=document.getElementById('logoutBtn')||[...document.querySelectorAll('a,button,[onclick]')].find(e=>/^(退出|退出登录|注销)$/.test(clean(e.textContent)));
          if(!logout)return;
          const nick=document.getElementById('nickName')||document.querySelector('[data-nickname],.nickname,.user-name,.username');
          let nickname=String(nick?.textContent||'').trim();
          if(!nickname&&/(^|\.)4399\.com$/i.test(location.hostname)){
            for(let node=logout.parentElement,i=0;node&&i<4;node=node.parentElement,i++){
              const text=(node.textContent||'').trim();
              if(text.length>240)break;
              const match=text.match(/您好[：:]\s*([^【\[\r\n]+?)(?=\s*[【\[]?\s*(?:退出|注销)|$)/);
              if(match){nickname=match[1].trim();break;}
            }
          }
          if(!nickname||nickname.length>128||nickname===last)return;last=nickname;
          chrome.webview.postMessage({type:'landing-state',slot,loggedIn:true,nickname});
        }
        const timer=setInterval(check,1000);
        const visible=()=>{if(!document.hidden){checks=0;check();}};
        document.addEventListener('visibilitychange',visible);
        addEventListener('pagehide',()=>{stopped=true;clearInterval(timer);document.removeEventListener('visibilitychange',visible);},{once:true});
        check();
        })();
        """;
}
