using System.Text.Json;
using Jinnangdai.Core.Plugins;

namespace Jinnangdai.Core.Scripting;

public static class MarketplaceBridgeScript
{
    public const string ReadLegacy = "(()=>{try { const raw=localStorage.getItem('jnd:plugins:v1'); const state=raw?JSON.parse(raw):{}; return {origin:location.origin,installed:state.installed||{}}; } catch(e) { return {error:String(e.message||e)}; }})()";

    public static Dictionary<string, bool> InstallationFlags(MarketplaceSnapshot snapshot) => snapshot.Plugins.Values
        .Where(p => p.Explicit || (p.Installed && p.Revision > 0)).ToDictionary(p => p.Id, p => p.Installed);

    public static string Hydrate(MarketplaceSnapshot snapshot, string? runtimeVersion = null)
    {
        var flags = InstallationFlags(snapshot);
        if (runtimeVersion?.StartsWith("1.8.", StringComparison.Ordinal) == true && flags.Remove("background", out bool enabled))
            flags["background-ol"] = enabled;
        if (flags.Count == 0) return "true";
        return "(()=>{const flags=" + JsonSerializer.Serialize(flags) + ";" + "const raw=localStorage.getItem('jnd:plugins:v1'); const state=raw?JSON.parse(raw):{}; state.installed={...(state.installed||{}),...flags}; localStorage.setItem('jnd:plugins:v1',JSON.stringify(state)); return true;})()";
    }

    public const string Install = """
    (function installMarketPersistence() {
        if (window.__JND_MARKET_BRIDGE) return;
        const token = window.__JND_REPORT_TOKEN;
        if (!token) return;
        const runtimeVersion = String(window.__JND_RUNTIME_OWNER?.version || window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || '');
        const versionParts = /^(\d+)\.(\d+)\./.exec(runtimeVersion);
        if (runtimeVersion && (!versionParts || Number(versionParts[1]) !== 1 || Number(versionParts[2]) > 8)) return;
        // The locked 1.8 runtime still implements API_VERSION 1 and uses the same
        // localStorage key. Its native OL background entry has a new catalog ID.
        const v30 = Number(versionParts?.[2]) === 8;
        const hostId = id => v30 && id === 'background-ol' ? 'background' : id;
        const runtimeId = id => v30 && id === 'background' ? 'background-ol' : id;
        const api = window.__JND?.plugins;
        if (!api || (v30 && api.API_VERSION !== 1) || typeof api.list !== 'function' || typeof api.get !== 'function' ||
            typeof api.install !== 'function' || typeof api.uninstall !== 'function' || typeof api.subscribe !== 'function') {
            const attempts = (window.__JND_MARKET_WAIT || 0) + 1;
            window.__JND_MARKET_WAIT = attempts;
            if (attempts <= 120) {
                const timer = setTimeout(installMarketPersistence,250);
                window.addEventListener('pagehide',()=>clearTimeout(timer),{once:true});
            }
            return;
        }
        const bridge = window.__JND_MARKET_BRIDGE = { pending: new Map(), sequence: 0 };
        let lastCatalog = '';
        const catalog = () => {
            const entries = api.list();
            const plugins = entries.map(p=>({id:hostId(p.id),name:p.name||p.id,version:p.version||'',description:p.desc||'',installed:!!p.installed,pendingReload:!!p.pendingReload,state:p.state||'',error:String(p.error||'').slice(0,300)}));
            const signature = JSON.stringify(plugins);
            if (signature === lastCatalog) return;
            lastCatalog = signature;
            window.chrome.webview.postMessage({type:'jnd-market', documentToken:token, operation:'catalog',
                version:runtimeVersion, plugins});
        };
        catalog();
        // Upstream freezes this API. Observe its documented subscription instead
        // of replacing methods (the market may already hold the frozen instance).
        const installed = new Map(api.list().map(p=>[p.id,!!api.get(p.id)?.installed]));
        const changed = event => {
            const id=event?.id, plugin=id && api.get(id);
            if (plugin && installed.has(id) && installed.get(id)!==!!plugin.installed && !bridge.synchronizing) {
                const before=installed.get(id), requestId=++bridge.sequence;
                installed.set(id,!!plugin.installed);
                bridge.pending.set(requestId,{id,before,installed:!!plugin.installed});
                window.chrome.webview.postMessage({type:'jnd-market', documentToken:token, requestId,
                    operation:plugin.installed?'install':'uninstall', id:hostId(id)});
            } else if(plugin) installed.set(id,!!plugin.installed);
            catalog();
        };
        const receive = event => {
            const msg = event.data;
            if (msg?.type === 'jnd-market-sync' && msg.documentToken === token) {
                bridge.synchronizing=true;
                try {
                    for (const [key,value] of Object.entries(msg.flags||{})) {
                        const id=runtimeId(key);
                        const p=api.get(id);if(p&&!!p.installed!==value){if(value)api.install(id);else api.uninstall(id);}
                    }
                } finally { bridge.synchronizing=false; catalog(); }
                return;
            }
            if (msg?.type !== 'jnd-market-result' || msg.documentToken !== token) return;
            const change = bridge.pending.get(msg.requestId);
            if (!change) return;
            bridge.pending.delete(msg.requestId);
            if (!msg.error) return;
            // Keep the old installation flag on disk if native persistence failed. The host
            // also displays an actionable error; a reload returns to the last saved manifest.
            if (![...bridge.pending.values()].some(p=>p.id===change.id)) {
                try { const state=JSON.parse(localStorage.getItem('jnd:plugins:v1')||'{}');
                    state.installed ||= {}; state.installed[change.id]=change.before;
                    localStorage.setItem('jnd:plugins:v1',JSON.stringify(state)); installed.set(change.id,change.before); } catch (_) {}
            }
        };
        window.chrome.webview.addEventListener('message',receive);
        const unsubscribe = api.subscribe(changed);
        window.addEventListener('pagehide',event=>{ if(event.persisted) return; unsubscribe?.(); window.chrome.webview.removeEventListener?.('message',receive); },{once:true});
    })();
    """;
}
