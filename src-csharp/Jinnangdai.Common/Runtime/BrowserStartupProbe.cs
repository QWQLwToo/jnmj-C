using System.Diagnostics;

namespace Jinnangdai.Common.Runtime;

internal static class BrowserStartupProbe
{
    internal const string Argument = "--browser-startup-probe";
    internal const int InitializationFailed = 20;
    internal const int GpuExited = 21;
    internal const int RendererExited = 22;
    internal const int BrowserExited = 23;
    internal const int NavigationFailed = 24;
    internal const int TimedOut = 25;
    internal const string BrowserArguments = "--disable-background-networking --disable-component-update --proxy-server=127.0.0.1:9 --proxy-bypass-list=<-loopback>";
    internal const string Page = "<canvas width='32' height='32'></canvas><script>const canvas=document.querySelector('canvas');const ctx=canvas.getContext('2d');ctx.fillStyle='#826c38';ctx.fillRect(0,0,32,32);requestAnimationFrame(()=>requestAnimationFrame(()=>chrome.webview.postMessage('painted')));</script>";

    internal static int FailureCode(string kind) => kind switch
    {
        "GpuProcessExited" => GpuExited,
        "RenderProcessExited" or "RenderProcessUnresponsive" => RendererExited,
        "BrowserProcessExited" => BrowserExited,
        _ => 0
    };

    internal static int Run(string executable, bool gpu, Action<string> log, string? dotNetRoot = null, bool disableIntrinsics = false)
    {
        int result = -1;
        string profile = Path.Combine(Path.GetTempPath(), "Jinnangdai-probe-" + Guid.NewGuid().ToString("N"));
        var elapsed = Stopwatch.StartNew();
        try
        {
            var start = new ProcessStartInfo(executable, $"{Argument} \"{profile}\"" + (gpu ? "" : " --gpu-fallback"))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(executable))!
            };
            if (dotNetRoot != null) start.EnvironmentVariables["DOTNET_ROOT_X64"] = dotNetRoot;
            if (disableIntrinsics) start.EnvironmentVariables["DOTNET_EnableHWIntrinsic"] = "0";
            using var child = Process.Start(start) ?? throw new InvalidOperationException("Probe process could not start.");
            if (child.WaitForExit(12000)) result = child.ExitCode;
            else
            {
                result = TimedOut;
                StopProcessTree(child);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            log($"host={error.GetType().Name}; hresult=0x{error.HResult:X8}");
        }
        finally
        {
            try { Directory.Delete(profile, recursive: true); }
            catch (DirectoryNotFoundException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { log($"profileCleanup={error.GetType().Name}; hresult=0x{error.HResult:X8}"); }
            log($"gpuRequested={gpu}; result=0x{result:X8}; elapsedMs={elapsed.ElapsedMilliseconds}");
        }
        return result;
    }

    internal static void StopProcessTree(Process child)
    {
        if (child.HasExited) return;
#if NETFRAMEWORK
        try
        {
            using var tree = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), $"/PID {child.Id} /T /F")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (tree != null && !tree.WaitForExit(5000)) tree.Kill();
        }
        catch (System.ComponentModel.Win32Exception) { }
        if (!child.HasExited) child.Kill();
#else
        child.Kill(entireProcessTree: true);
#endif
        if (!child.WaitForExit(2000)) throw new InvalidOperationException("The startup process did not exit after termination.");
    }
}
