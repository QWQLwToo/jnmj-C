using System.Text.Json;
using Jinnangdai.Core.Plugins;

namespace Jinnangdai.Core.Scripting;

public static class MarketplaceBridgeScript
{
    public const string ReadLegacy = "(()=>{try { const raw=localStorage.getItem('jnd:plugins:v1'); const state=raw?JSON.parse(raw):{}; return {origin:location.origin,installed:state.installed||{}}; } catch(e) { return {error:String(e.message||e)}; }})()";

    public static Dictionary<string, bool> InstallationFlags(MarketplaceSnapshot snapshot) => snapshot.Plugins.Values
        .Where(p => p.Explicit || p.Installed).ToDictionary(p => p.Id, p => p.Installed && p.Enabled);

    public static string Hydrate(MarketplaceSnapshot snapshot, string? runtimeVersion = null)
    {
        var flags = InstallationFlags(snapshot);
        if (runtimeVersion != null && RuntimePayloadStore.IsNewer(runtimeVersion, "1.7.999") && flags.Remove("background", out bool enabled))
            flags["background-ol"] = enabled;
        return "(()=>{const flags=" + JsonSerializer.Serialize(flags) + ";" + "const raw=localStorage.getItem('jnd:plugins:v1'); const state=raw?JSON.parse(raw):{}; state.installed={...(state.installed||{}),...flags}; state.purge ||= {}; for(const [id,installed] of Object.entries(flags))if(installed)delete state.purge[id]; localStorage.setItem('jnd:plugins:v1',JSON.stringify(state)); return true;})()";
    }

    public const string Install = """
    (function installMarketPersistence() {
        if (window.__JND_MARKET_BRIDGE) return;
        const token = window.__JND_REPORT_TOKEN;
        if (!token) return;
        const runtimeVersion = String(window.__JND_RUNTIME_OWNER?.version || window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || '');
        const api = window.__JND?.plugins;
        if (!api || typeof api.list !== 'function' || typeof api.get !== 'function' ||
            typeof api.install !== 'function' || typeof api.uninstall !== 'function' || typeof api.subscribe !== 'function') {
            const attempts = (window.__JND_MARKET_WAIT || 0) + 1;
            window.__JND_MARKET_WAIT = attempts;
            if (attempts <= 120) {
                const timer = setTimeout(installMarketPersistence,250);
                window.addEventListener('pagehide',()=>clearTimeout(timer),{once:true});
            }
            return;
        }
        // Capabilities are checked above so a future API version can keep working.
        const runtimeIds = api.list().map(plugin => plugin.id);
        const revision = String(window.__JND_HOST_BACKGROUND?.architecture?.contract?.MODULE_REVISION || '');
        const v30 = runtimeIds.includes('background-ol') || revision.includes('v30');
        const hostId = id => v30 && id === 'background-ol' ? 'background' : id;
        const runtimeId = id => v30 && id === 'background' ? 'background-ol' : id;
        const bridge = window.__JND_MARKET_BRIDGE = { pending: new Map(), sequence: 0, revision: -1, flags: {} };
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
            for (const entry of api.list()) {
                if (!installed.has(entry.id)) installed.set(entry.id,!!entry.installed);
                const desired=bridge.flags[hostId(entry.id)];
                if (typeof desired === 'boolean' && !bridge.synchronizing && !bridge.pending.size && !!entry.installed !== desired) {
                    bridge.synchronizing=true;
                    try { if(desired)api.install(entry.id);else api.uninstall(entry.id); installed.set(entry.id,desired); }
                    finally { bridge.synchronizing=false; }
                }
            }
            catalog();
        };
        const receive = event => {
            const msg = event.data;
            if (msg?.type === 'jnd-market-sync' && msg.documentToken === token) {
                if (typeof msg.revision === 'number' && msg.revision < bridge.revision) return;
                bridge.revision = msg.revision ?? bridge.revision;
                bridge.flags=msg.flags||{};
                bridge.synchronizing=true;
                try {
                    for (const [key,value] of Object.entries(msg.flags||{})) {
                        const id=runtimeId(key);
                        const p=api.get(id);if(p&&!!p.installed!==value){if(value)api.install(id);else api.uninstall(id);installed.set(id,!!value);}
                    }
                } finally { bridge.synchronizing=false; catalog(); }
                return;
            }
            if (msg?.type !== 'jnd-market-result' || msg.documentToken !== token) return;
            const change = bridge.pending.get(msg.requestId);
            if (!change) return;
            bridge.pending.delete(msg.requestId);
            if (!msg.error) { bridge.flags[hostId(change.id)]=change.installed; return; }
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
        window.chrome.webview.postMessage({type:'jnd-market', documentToken:token, operation:'sync'});
        window.addEventListener('pagehide',event=>{ if(event.persisted) return; unsubscribe?.(); window.chrome.webview.removeEventListener?.('message',receive); },{once:true});
    })();
    """;
}
