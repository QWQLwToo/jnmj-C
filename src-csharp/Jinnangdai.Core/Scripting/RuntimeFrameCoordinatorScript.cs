namespace Jinnangdai.Core.Scripting;

internal static class RuntimeFrameCoordinatorScript
{
    // The bundled panel elects one document through this protocol. Channel shells
    // no longer load the large runtime, but must still relay visibility to it.
    internal const string Install = """
    (function installRuntimeFrameCoordinator() {
        if (window.__JND_HOST_FRAME_COORDINATOR) return;
        const allowsOrigin = value => {
            try {
                const url = new URL(String(value));
                if (!['http:', 'https:'].includes(url.protocol) || url.username || url.password) return false;
                const h = url.hostname.toLowerCase();
                return h === 'sanguosha.com' || h.endsWith('.sanguosha.com') ||
                    /(^|\.)(?:4399iw\d*|iwan4399)\.com$/.test(h) || h === 'my.4399.com' ||
                    h === 'qqgame.qq.com' || h === 'app1107877410.qqopenapp.com' || h.endsWith('.app1107877410.qqopenapp.com') ||
                    h === 'wan.baidu.com' || h === 'sgsszn.wan.360.cn';
            } catch (_) { return false; }
        };
        const capability = window.__JND_HOST_FRAME_COORDINATOR = Object.freeze({ allowsOrigin });
        if (window.top !== window.self || !allowsOrigin(location.origin)) return;
        const candidates = new Map();
        let stopped = false;
        const connected = source => {
            if (source === window) return true;
            const pending = [window];
            for (let visited = 0; pending.length && visited < 128; visited++) {
                const current = pending.shift();
                try {
                    for (let i = 0; i < Math.min(current.frames.length, 64); i++) {
                        const child = current.frames[i];
                        if (child === source) return true;
                        if (pending.length < 128) pending.push(child);
                    }
                } catch (_) { }
            }
            return false;
        };
        const tell = (item, visible, winnerId) => {
            try { item.source.postMessage({ type:'jnd:dot-frame-visibility', instanceId:item.id, visible, winnerId }, item.origin); } catch (_) { }
        };
        const choose = () => {
            if (stopped) return;
            for (const [id, item] of candidates) if (!connected(item.source)) candidates.delete(id);
            const ordered = [...candidates.values()].sort((a,b) => b.score - a.score || a.order - b.order);
            const winnerId = ordered[0]?.id || '';
            for (const item of ordered) tell(item, item.id === winnerId, winnerId);
        };
        let sequence = 0;
        const upsert = (source, message, origin) => {
            if (stopped || !source || !allowsOrigin(origin) || !connected(source)) return;
            const id = typeof message?.instanceId === 'string' ? message.instanceId : '';
            if (!id || id.length > 128) return;
            const existing = candidates.get(id);
            if (existing && (existing.source !== source || existing.origin !== origin)) return;
            if (message.disposed === true) {
                if (existing) candidates.delete(id);
            } else {
                // One live document per WindowProxy; a new navigation replaces it.
                for (const [oldId,item] of candidates) if (item.source === source && oldId !== id) candidates.delete(oldId);
                if (!existing && candidates.size >= 64) return;
                const value = Number(message.score);
                candidates.set(id, {id,source,origin,score:Number.isFinite(value)?Math.max(-100,Math.min(200,value)):0,
                    order:existing?.order ?? ++sequence});
            }
            choose();
        };
        const receive = event => {
            if (event.data?.type === 'jnd:dot-frame-candidate') upsert(event.source,event.data,event.origin);
        };
        // Upstream sends a finite startup heartbeat. Do not expire a connected
        // winner when that heartbeat stops; its pagehide message ends the lease.
        const timer = setInterval(() => {
            if ([...candidates.values()].some(item => !connected(item.source))) choose();
        }, 2000);
        const dispose = event => {
            if (event?.persisted || stopped) return;
            stopped = true;
            clearInterval(timer);
            removeEventListener('message',receive);
            removeEventListener('pagehide',dispose);
            candidates.clear();
            if (window.__JND_DOT_FRAME_COORD === coordinator) delete window.__JND_DOT_FRAME_COORD;
            if (window.__JND_HOST_FRAME_COORDINATOR === capability) delete window.__JND_HOST_FRAME_COORDINATOR;
        };
        const coordinator = window.__JND_DOT_FRAME_COORD = {ready:true,candidates,choose,upsert,dispose};
        addEventListener('message',receive);
        addEventListener('pagehide',dispose);
    })();
    """;
}
