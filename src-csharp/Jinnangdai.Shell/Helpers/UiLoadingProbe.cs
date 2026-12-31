#if DEBUG
using System.Text.Json;

namespace Jinnangdai.Shell.Helpers;

// Frame geometry only: this is not physical-input-to-presentation timing.
internal static class UiLoadingProbe
{
    internal static async Task<JsonElement> SampleAsync(HeroWebSurface surface, Action? changeText = null)
    {
        var core = surface.Core!;
        await core.ExecuteScriptAsync("""
            (() => {
              const spinner = document.querySelector('.loading-indicator-slot > .spinner');
              if (!spinner) throw Error('Actual page loading indicator is missing');
              const points = [], started = performance.now(); window.__loadingProbe = null;
              function frame() {
                const elapsed = performance.now()-started;
                if (points.length && elapsed-points.at(-1).elapsed<15) { requestAnimationFrame(frame); return; }
                const r = spinner.querySelector('svg').getBoundingClientRect(), box=spinner.getBoundingClientRect(), css = getComputedStyle(spinner), m = new DOMMatrix(css.transform);
                points.push({elapsed,x:r.x+r.width/2,y:r.y+r.height/2,offset:Math.hypot(r.x+r.width/2-box.x-box.width/2,r.y+r.height/2-box.y-box.height/2),tx:m.e,ty:m.f,a:m.a,b:m.b,animation:css.animationName});
                if (elapsed < 1100) requestAnimationFrame(frame);
                else window.__loadingProbe = {motion:document.documentElement.dataset.motion,reduced:document.documentElement.dataset.reduceMotion,
                  dx:Math.max(...points.map(p=>p.x))-Math.min(...points.map(p=>p.x)),dy:Math.max(...points.map(p=>p.y))-Math.min(...points.map(p=>p.y)),
                  offset:Math.max(...points.map(p=>p.offset)),durationMs:elapsed,
                  translation:Math.max(...points.map(p=>Math.abs(p.tx)+Math.abs(p.ty))),
                  angles:new Set(points.map(p=>Math.atan2(p.b,p.a).toFixed(2))).size,points};
              }
              requestAnimationFrame(frame);
            })()
            """);
        await Task.Delay(250); changeText?.Invoke();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (await core.ExecuteScriptAsync("Boolean(window.__loadingProbe)") != "true")
        { if (clock.Elapsed.TotalSeconds > 10) throw new TimeoutException("Loading frame probe"); await Task.Delay(25); }
        using var result = JsonDocument.Parse(await core.ExecuteScriptAsync("window.__loadingProbe"));
        return result.RootElement.Clone();
    }

    internal static void Verify(JsonElement sample, bool animations)
    {
        bool spinning = animations && sample.GetProperty("reduced").GetString() != "true";
        if (sample.GetProperty("durationMs").GetDouble() < 1100 || sample.GetProperty("offset").GetDouble() > .5 ||
            sample.GetProperty("dx").GetDouble() > .5 || sample.GetProperty("dy").GetDouble() > .5 || sample.GetProperty("translation").GetDouble() > .01)
            throw new InvalidOperationException("Loading indicator moved: " + sample);
        int angles = sample.GetProperty("angles").GetInt32();
        if (spinning ? angles < 8 : angles != 1) throw new InvalidOperationException("Loading motion preference mismatch: " + sample);
    }
}
#endif
