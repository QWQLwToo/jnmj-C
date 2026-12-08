using System.Text.Json;
using Jinnangdai.Core.Security;

namespace Jinnangdai.Core.Scripting;

internal static class CredentialFormBridge
{
    internal static string Build(string entry, int slot) => "(() => {const allowedHosts=" + JsonSerializer.Serialize(CredentialOriginPolicy.Hosts(entry)) + ";const slot=" + slot + ";const entry=" + JsonSerializer.Serialize(entry) + ";" + """
        if(location.protocol!=='https:'||location.port&&location.port!=='443'||!allowedHosts.includes(location.hostname))return;
        if(entry==='guanfu'&&!['/login/x/index','/login/index.html'].includes(location.pathname))return;
        const queried=new WeakSet();let lastCapture='',lastCaptureAt=0;
        function fields(){
          const visible=e=>!e.disabled&&e.getClientRects().length>0;
          const password=[...document.querySelectorAll('input[type=password]')].find(visible);
          if(!password)return null;
          const container=password.form||password.closest('#sgsPassApp,.login-box,.login-form,[role=form]')||password.parentElement?.parentElement;
          if(!container)return null;
          const username=[...container.querySelectorAll('input[autocomplete=username],input[type=text],input[type=email],input[type=tel],input:not([type])')]
            .find(e=>visible(e)&&!/captcha|verify|search|code/i.test(e.name+' '+e.id));
          return username?{username,password,container}:null;
        }
        function query(){const f=fields();if(!f||queried.has(f.password))return;queried.add(f.password);chrome.webview.postMessage({type:'credential-query',slot});observer?.disconnect();}
        function captureCredentials(){
          const f=fields();if(!f||!f.username.value.trim()||!f.password.value)return;
          const signature=f.username.value+'\0'+f.password.value;
          if(signature===lastCapture&&Date.now()-lastCaptureAt<1000)return;
          lastCapture=signature;lastCaptureAt=Date.now();
          chrome.webview.postMessage({type:'credential-submit',slot,account:f.username.value.trim(),password:f.password.value});
        }
        const isLogin=b=>b&&(/^(登录|登\s*录|立即登录|账号登录|log\s*in|sign\s*in)$/i.test((b.textContent||b.value||'').trim())||b.matches('button[type=submit],input[type=submit]'));
        document.addEventListener('submit',captureCredentials,true);
        document.addEventListener('click',e=>{const b=e.target instanceof Element?e.target.closest('button,input[type=submit],input[type=button],a,[role=button]'):null;if(isLogin(b))captureCredentials();},true);
        document.addEventListener('keydown',e=>{if(e.key==='Enter'&&fields()?.container.contains(e.target))captureCredentials();},true);
        document.addEventListener('focusin',query);
        const observer=new MutationObserver(query);observer.observe(document,{childList:true,subtree:true});
        const timeout=setTimeout(()=>observer.disconnect(),30000);
        addEventListener('pagehide',()=>{clearTimeout(timeout);observer.disconnect();lastCapture='';},{once:true});
        chrome.webview.addEventListener('message',e=>{
          if(e.data?.type!=='credential-fill')return;const f=fields();if(!f)return;
          const set=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set;
          for(const [input,value] of [[f.username,e.data.account],[f.password,e.data.password]]){
            set.call(input,value||'');input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new Event('change',{bubbles:true}));
          }
          if(e.data.submit!==true)return;
          const submit=[...f.container.querySelectorAll('button,input[type=submit],input[type=button],[role=button]')].find(b=>!b.disabled&&isLogin(b));
          if(submit)submit.click();else if(f.password.form?.contains(f.username))f.password.form.requestSubmit();
        });
        query();
        })();
        """;
}
