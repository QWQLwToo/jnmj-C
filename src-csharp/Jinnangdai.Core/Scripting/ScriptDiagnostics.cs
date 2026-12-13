namespace Jinnangdai.Core.Scripting;

internal static class ScriptDiagnostics
{
    internal const string ConsoleFactory = """
        const scriptConsole = (publish) => {
            const native = window.console;
            if (!native) return undefined;
            const proxy = Object.create(native);
            let period = 0, count = 0;
            for (const level of ['warn', 'error']) {
                Object.defineProperty(proxy, level, { configurable: true, writable: true, value: (...args) => {
                    native[level](...args);
                    if (!window.__JND_SCRIPT_DIAGNOSTICS) return;
                    const current = Math.floor(Date.now() / 1000);
                    if (period !== current) { period = current; count = 0; }
                    if (++count > 4) return;
                    const first = args.find(value => typeof value === 'string');
                    try { publish(level, first?.slice(0, 320) || '脚本输出了一条诊断'); } catch (_) {}
                } });
            }
            return proxy;
        };
        """;
}
