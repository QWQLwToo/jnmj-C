using System.Text.Json;
using Jinnangdai.Common.Models;

namespace Jinnangdai.Core.Scripting;

public static class CustomPluginScript
{
    public static readonly HashSet<string> SupportedGrants = new(StringComparer.Ordinal)
    {
        "unsafeWindow", "GM_info", "GM_getValue", "GM_setValue", "GM_deleteValue", "GM_listValues",
        "GM_addStyle", "GM_xmlhttpRequest", "GM_setClipboard", "GM_getResourceText", "GM_getResourceURL",
        "GM_registerMenuCommand", "GM_unregisterMenuCommand", "GM.getValue", "GM.setValue", "GM.deleteValue",
        "GM.listValues", "GM.addStyle", "GM.xmlHttpRequest", "GM.setClipboard", "GM.getResourceText",
        "GM.getResourceUrl", "GM.registerMenuCommand", "GM.unregisterMenuCommand"
        , "GM_addValueChangeListener", "GM_removeValueChangeListener", "GM_openInTab",
        "GM.addValueChangeListener", "GM.removeValueChangeListener", "GM.openInTab"
    };

    public static string Build(IEnumerable<PluginMeta> plugins, int slot, GmStorageHost storage)
    {
        var records = plugins.ToArray();
        return BuildStorageInitialization(records, slot, storage) + "\n" + BuildCode(records);
    }

    // The small mutable snapshot is registered independently. Either document
    // script may run first; the rendezvous preserves document-start execution.
    public static string BuildStorageInitialization(IEnumerable<PluginMeta> plugins, int slot, GmStorageHost storage)
    {
        var stores = new Dictionary<string, Dictionary<string, object?>>();
        var errors = new Dictionary<string, string>();
        foreach (var plugin in plugins.Where(p => p.Enabled))
        {
            try { stores[plugin.Id] = storage.GetAll(slot, "custom-" + plugin.Id); }
            catch (IOException ex) { errors[plugin.Id] = ex.Message; }
        }
        return "window.__JND_CUSTOM_STORAGE_ERRORS=" + JsonSerializer.Serialize(errors) + ";window.__JND_CUSTOM_STORES=" +
            JsonSerializer.Serialize(stores) + ";window.__JND_CUSTOM_BOOT?.(window.__JND_CUSTOM_STORES);";
    }

    public static string BuildCode(IEnumerable<PluginMeta> plugins)
    {
        var records = plugins.Where(p => p.Enabled).Select(p => new {
            id = p.Id, name = p.Name, version = p.Version, revision = p.UpdatedAt.ToString(), code = p.Code, requires = p.DependencyCode,
            match = p.Match, exclude = p.Exclude, grants = p.Grants, runAt = p.RunAt, noframes = p.NoFrames,
            resources = p.ResourceData,
            resourceUrls = p.Resources,
            coalesceIdentityPoll = CustomPluginCompatibilityPolicy.NeedsIdentityPollCoalescing(p),
            dependencyError = p.Requires.Count > 0 && string.IsNullOrWhiteSpace(p.DependencyCode) || p.Resources.Keys.Any(k => !p.ResourceData.ContainsKey(k)),
            unsupported = p.Grants.Where(g => !SupportedGrants.Contains(g)).ToArray()
        });
        return "(function(){window.__JND_CUSTOM_BOOT=function(initialStores){const records=" + JsonSerializer.Serialize(records) + ";\n" + ScriptDiagnostics.ConsoleFactory + Runtime + "\n};if(window.__JND_CUSTOM_STORES)window.__JND_CUSTOM_BOOT(window.__JND_CUSTOM_STORES);})();";
    }

    internal const string Runtime = """
    if (window.__JND_CUSTOM) return;
    const clone=v=>{try{return typeof structuredClone==='function'?structuredClone(v):JSON.parse(JSON.stringify(v));}catch(_){return v;}};
    const token = globalThis.crypto?.randomUUID?.() || String(Date.now())+Math.random();
    const menus = new Map(), pending = new Map(), listeners = new Map(), handles = new Map(), reports = new Map(), compatibilityTimers = new Set();
    let sequence=0, exited=false;
    const send=(p,action,extra={})=>window.chrome.webview.postMessage({type:'jnd-custom',token,id:p.id,version:p.version,revision:p.revision,action,...extra});
    const report=(p,state,error='')=>{
        if(exited)return;
        const data={state,error:String(error).replace(/https?:\/\/\S+/g,'[url]').slice(0,300),commands:[...(menus.get(p.id)||new Map()).keys()]};
        const signature=JSON.stringify(data),last=reports.get(p.id);if(last?.signature===signature&&Date.now()-last.time<5000)return;
        reports.set(p.id,{signature,time:Date.now()});send(p,'state',data);
    };
    const game=()=> /(^|\.)sanguosha\.com$/i.test(location.hostname)&&/\/(x|10|10th)\/pc\//i.test(location.pathname)
        || /(^|\.)(4399iw\d*|iwan4399)\.com$/i.test(location.hostname)&&/\/yxxsgs\//i.test(location.pathname)
        || /(^|\.)qqopenapp\.com$/i.test(location.hostname)&&/\/pc\/qqLobby_index\.php/i.test(location.pathname)
        || /(^|\.)wan\.baidu\.com$/i.test(location.hostname)&&location.pathname==='/game'&&/gameId=19793616/.test(location.search)
        || /(^|\.)sgsszn\.wan\.360\.cn$/i.test(location.hostname)&&location.pathname==='/game_login.php';
    const matches=pattern=>{
        if(pattern==='<all_urls>')return /^https?:$/.test(location.protocol);
        if(pattern.startsWith('/')&&pattern.endsWith('/')&&pattern.length>2){try{return new RegExp(pattern.slice(1,-1)).test(location.href);}catch(_){return false;}}
        if(pattern.includes('://*.')&&matches(pattern.replace('://*.','://')))return true;
        try { return new RegExp('^'+pattern.replace(/[.+?^${}()|[\]\\]/g,'\\$&').replace(/\*/g,'.*')+'$','i').test(location.href); }catch(_){return false;}
    };
    const context={token,commands:menus};window.__JND_CUSTOM=context;
    const promoteFixedOverlay=node=>{
        if(!node||node.nodeType!==1||node.hasAttribute('popover')||typeof node.showPopover!=='function')return;
        const computed=getComputedStyle(node);
        if(computed.position!=='fixed')return;
        let ancestor=node.parentElement,transformed=false;
        while(ancestor){
            const style=getComputedStyle(ancestor),zoom=style.zoom;
            if(style.transform!=='none'||style.perspective!=='none'||style.filter!=='none'||style.backdropFilter!=='none'||
                /(^|\s)(paint|layout|strict|content)(\s|$)/.test(style.contain||'')||
                (style.containerType&&style.containerType!=='normal')||
                /transform|perspective|filter/.test(style.willChange||'')||(zoom&&zoom!=='normal'&&zoom!=='1')){
                transformed=true;break;
            }
            ancestor=ancestor.parentElement;
        }
        if(!transformed)return;
        const inlineLeft=node.style.getPropertyValue('left'),inlineRight=node.style.getPropertyValue('right');
        const inlineTop=node.style.getPropertyValue('top'),inlineBottom=node.style.getPropertyValue('bottom');
        const preserveLeft=inlineLeft&&inlineLeft!=='auto'&&(!inlineRight||inlineRight==='auto')||
            !inlineLeft&&!inlineRight&&computed.left!=='auto'&&computed.right==='auto';
        const preserveTop=inlineTop&&inlineTop!=='auto'&&(!inlineBottom||inlineBottom==='auto')||
            !inlineTop&&!inlineBottom&&computed.top!=='auto'&&computed.bottom==='auto';
        const changedNames=['left','right','top','bottom','margin'];
        const original=Object.fromEntries(changedNames.map(name=>[name,{
            value:node.style.getPropertyValue(name),priority:node.style.getPropertyPriority(name)
        }]));
        node.setAttribute('popover','manual');
        node.style.setProperty('margin','0','important');
        node.style.setProperty('left',preserveLeft?inlineLeft:'auto','important');
        node.style.setProperty('top',preserveTop?inlineTop:'auto','important');
        if(preserveLeft)node.style.setProperty('right','auto','important');
        if(preserveTop)node.style.setProperty('bottom','auto','important');
        try{node.showPopover();}
        catch(_){
            node.removeAttribute('popover');
            for(const name of changedNames){
                if(original[name].value)node.style.setProperty(name,original[name].value,original[name].priority);
                else node.style.removeProperty(name);
            }
        }
    };
    let overlayObserver=null;
    const watchPluginOverlays=()=>{
        if(!document.body){document.addEventListener?.('DOMContentLoaded',watchPluginOverlays,{once:true});return;}
        const inspect=node=>{
            if(node.nodeType!==1)return;
            try{promoteFixedOverlay(node);}catch(_){}
            node.querySelectorAll?.('*').forEach(child=>{try{promoteFixedOverlay(child);}catch(_){}});
        };
        overlayObserver=new MutationObserver(records=>records.forEach(record=>record.addedNodes.forEach(inspect)));
        overlayObserver.observe(document.body,{childList:true});
        addEventListener('pagehide',()=>overlayObserver?.disconnect(),{once:true});
    };
    watchPluginOverlays();
    const receive=event=>{
        const m=event.data;if(m?.type!=='jnd-custom-result'||m.token!==token||exited)return;
        if(m.change){
            const p=records.find(p=>p.id===m.id);if(!p||m.source===token)return;
            const store=p.store,old=clone(store[m.key]),value=m.removed?undefined:clone(m.value);if(m.removed)delete store[m.key];else store[m.key]=value;
            for(const l of listeners.values())if(l.id===p.id&&l.key===m.key)try{Promise.resolve(l.callback(m.key,old,clone(value),true)).catch(e=>report(p,'执行异常',e?.message||e));}catch(e){report(p,'执行异常',e.message);}return;
        }
        if(m.closed){const h=handles.get(m.handle);if(h){h.closed=true;handles.delete(m.handle);try{h.onclose?.();}catch(e){report(h.plugin,'执行异常',e.message);}}return;}
        if(m.command){const p=records.find(p=>p.id===m.id);try{Promise.resolve(menus.get(m.id)?.get(m.command)?.()).catch(e=>p&&report(p,'执行异常',e.message));}catch(e){if(p)report(p,'执行异常',e.message);}return;}
        const callback=pending.get(m.requestId);if(!callback)return;pending.delete(m.requestId);
        clearTimeout(callback.timer);if(m.error)callback.reject(new Error(m.error));else callback.resolve(m.value);
    };
    window.chrome.webview.addEventListener('message',receive);
    const request=(p,action,data)=>{
        const requestId=++sequence;
        return new Promise((resolve,reject)=>{
            const timer=setTimeout(()=>{pending.delete(requestId);send(p,'abort',{requestId});reject(new Error('请求超时'));},65000);
            pending.set(requestId,{resolve,reject,timer});
            try{send(p,action,{requestId,...data});}catch(e){clearTimeout(timer);pending.delete(requestId);reject(e);}
        });
    };
    for(const p of records)p.store=clone(initialStores[p.id]||{});
    for(const p of records){
        if(window.__JND_CUSTOM_STORAGE_ERRORS?.[p.id]){report(p,'存储故障',window.__JND_CUSTOM_STORAGE_ERRORS[p.id]);continue;}
        if(p.noframes&&window.top!==window.self){report(p,'未匹配页面');continue;}
        if(!(p.match.length?p.match.some(matches):game())||p.exclude.some(matches)){report(p,'未匹配页面');continue;}
        if(p.unsupported.length){report(p,'权限不支持',p.unsupported.join(', '));continue;}
        if(p.dependencyError){report(p,'依赖失败','请在管理页更新或重新导入以准备依赖资源');continue;}
        report(p,'等待运行时机');
        const run=()=>{
            if(exited||p.executed)return;p.executed=true;
            const commandMap=new Map();menus.set(p.id,commandMap);
            const store=p.store, resources=p.resources;
            const xhr=details=>{
                const data={};for(const key of ['method','url','headers','data','timeout','responseType','anonymous','user','password'])if(details[key]!==undefined)data[key]=details[key];
                const task=request(p,'xhr',{details:data}).then(v=>{
                    const result=v?.payload||v;
                    if(result.kind&&result.kind!=='load')throw Object.assign(new Error(result.error||result.kind),result);
                    if(data.responseType==='json'){try{result.response=JSON.parse(result.responseText);}catch(_){result.response=null;}}
                    else if(result.responseBase64){const bytes=Uint8Array.from(atob(result.responseBase64),c=>c.charCodeAt(0));result.response=data.responseType==='blob'?new Blob([bytes]):bytes.buffer;}
                    else result.response=result.responseText;
                    return result;
                });
                const nativeId=sequence;task.abort=()=>send(p,'abort',{requestId:nativeId});return task;
            };
            const resourceUrl=name=>{
                const extension=(p.resourceUrls[name]||'').split('?')[0].split('.').pop().toLowerCase();
                const mime=({png:'image/png',jpg:'image/jpeg',jpeg:'image/jpeg',svg:'image/svg+xml',gif:'image/gif',webp:'image/webp',css:'text/css',json:'application/json',txt:'text/plain',woff:'font/woff',woff2:'font/woff2'})[extension]||'application/octet-stream';
                return 'data:'+mime+';base64,'+(resources[name]||'');
            };
            const persist=(action,key,value)=>request(p,action,{key:String(key),value}).catch(e=>report(p,'保存失败',e.message));
            const notify=(key,old,value)=>{for(const l of listeners.values())if(l.id===p.id&&l.key===String(key))try{Promise.resolve(l.callback(String(key),clone(old),clone(value),false)).catch(e=>report(p,'执行异常',e?.message||e));}catch(e){report(p,'执行异常',e.message);}};
            const all={
                unsafeWindow:window,GM_info:{script:{name:p.name,version:p.version}},
                GM_getValue:(key,fallback)=>key in store?clone(store[key]):fallback,
                GM_setValue:(key,value)=>{const old=store[key];store[key]=clone(value);const task=persist('set',key,value);notify(key,old,value);return task;},
                GM_deleteValue:key=>{const old=store[key];delete store[key];const task=persist('delete',key);notify(key,old,undefined);return task;},GM_listValues:()=>Object.keys(store),
                GM_addValueChangeListener:(key,callback)=>{const id=++sequence;listeners.set(id,{id:p.id,key:String(key),callback});return id;},
                GM_removeValueChangeListener:id=>listeners.delete(id),
                GM_openInTab:(url,options={})=>{
                    if(typeof options==='boolean')options={active:!options};
                    const handle='popup-'+(++sequence);let closing=false;const h={closed:false,onclose:null,plugin:p,close:()=>{if(!h.closed&&!closing){closing=true;send(p,'closeTab',{handle});}}};
                    handles.set(handle,h);request(p,'openTab',{handle,url:String(url),active:options.active!==false,setParent:options.setParent!==false}).catch(e=>{h.closed=true;handles.delete(handle);report(p,'执行异常',e.message);});return h;
                },
                GM_addStyle:css=>{const style=document.createElement('style');style.textContent=css;(document.head||document.documentElement)?.appendChild(style);return style;},
                GM_setClipboard:text=>request(p,'clipboard',{text:String(text)}),
                GM_getResourceText:name=>new TextDecoder().decode(Uint8Array.from(atob(resources[name]||''),c=>c.charCodeAt(0))),
                GM_getResourceURL:resourceUrl,
                GM_registerMenuCommand:(name,callback)=>{commandMap.set(String(name),callback);report(p,'正在运行');return String(name);},
                GM_unregisterMenuCommand:name=>{commandMap.delete(String(name));report(p,'正在运行');},
                GM_xmlhttpRequest:details=>{
                    const task=xhr(details);
                    task.then(v=>details.onload?.(v),e=>(e.kind==='timeout'?details.ontimeout:e.kind==='abort'?details.onabort:details.onerror)?.({error:e.message,...e})).catch(e=>report(p,'执行异常',e?.message||e));
                    return {abort:task.abort};
                }
            };
            const aliases={getValue:'GM_getValue',setValue:'GM_setValue',deleteValue:'GM_deleteValue',listValues:'GM_listValues',addStyle:'GM_addStyle',setClipboard:'GM_setClipboard',getResourceText:'GM_getResourceText',getResourceUrl:'GM_getResourceURL',registerMenuCommand:'GM_registerMenuCommand',unregisterMenuCommand:'GM_unregisterMenuCommand',addValueChangeListener:'GM_addValueChangeListener',removeValueChangeListener:'GM_removeValueChangeListener',openInTab:'GM_openInTab'};
            const GM={};for(const [key,value] of Object.entries(aliases))if(p.grants.includes('GM.'+key))GM[key]=async(...args)=>all[value](...args);
            if(p.grants.includes('GM.xmlHttpRequest'))GM.xmlHttpRequest=xhr;
            const nativeSetTimeout=window.setTimeout.bind(window),nativeClearTimeout=window.clearTimeout.bind(window);
            let identityTimer=null;
            const compatibleSetTimeout=(callback,delay,...args)=>{
                if(typeof callback!=='function'||callback.name!=='poll'||!Function.prototype.toString.call(callback).includes('installNotifyHook'))return nativeSetTimeout(callback,delay,...args);
                if(identityTimer!==null)return identityTimer;
                const timer=nativeSetTimeout(()=>{compatibilityTimers.delete(timer);identityTimer=null;if(!exited)callback(...args);},delay);
                compatibilityTimers.add(timer);identityTimer=timer;return timer;
            };
            const compatibleClearTimeout=timer=>{compatibilityTimers.delete(timer);if(timer===identityTimer)identityTimer=null;nativeClearTimeout(timer);};
            // Lexical bindings hide the host's privileged login shims even for @grant none.
            const names=[...Object.keys(all),'GM',...(p.coalesceIdentityPoll?['setTimeout','clearTimeout']:[])];
            const values=names.map(name=>name==='GM'?GM:name==='setTimeout'?(p.coalesceIdentityPoll?compatibleSetTimeout:nativeSetTimeout):name==='clearTimeout'?(p.coalesceIdentityPoll?compatibleClearTimeout:nativeClearTimeout):p.grants.includes(name)?all[name]:undefined);
            p.source='jnd-plugin-'+encodeURIComponent(p.id)+'.user.js';
            try {
                const source = p.requires + '\n;\n' + p.code;
                const create = new Function('console', `return function(${names.join(',')}) {\n${source}\n};\n//# sourceURL=${p.source}`);
                const consoleProxy = typeof scriptConsole === 'function' ? scriptConsole((level, text) => send(p, 'diagnostic', {level, text})) : window.console;
                const result = create(consoleProxy)(...values);
                if (result?.then) result.catch(e => report(p, '执行异常', e.message));
                report(p, '正在运行');
            }
            catch(e){report(p,'执行异常',e.message);}
        };
        if(p.runAt==='document-start')run();
        else if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',()=>p.runAt==='document-idle'?setTimeout(run,0):run(),{once:true});
        else if(p.runAt==='document-idle')setTimeout(run,0);else run();
    }
    const errorOwner=e=>records.find(p=>p.source&&String(e?.stack||e?.filename||'').includes(p.source));
    const onError=e=>{const p=errorOwner(e.error)||errorOwner(e);if(p)report(p,'执行异常',e.message||e.error?.message||'脚本异常');};
    const onRejection=e=>{const p=errorOwner(e.reason);if(p)report(p,'执行异常',e.reason?.message||String(e.reason));};
    addEventListener('error',onError);addEventListener('unhandledrejection',onRejection);
    addEventListener('pagehide',event=>{if(event.persisted)return;exited=true;for(const timer of compatibilityTimers)clearTimeout(timer);compatibilityTimers.clear();listeners.clear();menus.clear();handles.clear();reports.clear();for(const c of pending.values()){clearTimeout(c.timer);c.reject(new Error('页面已关闭'));}pending.clear();window.chrome.webview.removeEventListener('message',receive);window.removeEventListener?.('error',onError);window.removeEventListener?.('unhandledrejection',onRejection);delete window.__JND_CUSTOM_BOOT;delete window.__JND_CUSTOM_STORES;},{once:true});
    """;
}
