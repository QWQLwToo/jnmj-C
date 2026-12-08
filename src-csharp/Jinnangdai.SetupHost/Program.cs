using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Launcher;

namespace Jinnangdai.SetupHost;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Result is always the last argument. No task can display an error box.
        if (args.Length < 2) return 2;
        string report = Path.GetFullPath(args[^1]);
        var result = new Dictionary<string, string> { ["status"] = "error", ["operation"] = args[0] };
        try
        {
            switch (args[0])
            {
                case "probe": return RunWorker(args, report, TimeSpan.FromSeconds(10));
                case "retire": return RunWorker(args, report, TimeSpan.FromSeconds(60));
                case "verify": return RunWorker(args, report, TimeSpan.FromSeconds(15));
                case "close-target": return RunWorker(args, report, TimeSpan.FromSeconds(20));
                case "check-target": return RunWorker(args, report, TimeSpan.FromSeconds(20));
                case "probe-worker":
                    Probe(args[1], result);
                    break;
                case "retire-worker":
                    InstallerMaintenance.RetireLegacyUiAssets(args[1], Path.Combine(args[1], "release-manifest.json"), args[3]);
                    result["retired"] = InstallerMaintenance.RetireLegacyAssets(args[1], args[2], args[3]).ToString();
                    result["status"] = "ok";
                    break;
                case "close-target-worker":
                case "check-target-worker":
                    InstallerMaintenance.VerifyLegacyUiAssets(args[1]);
                    result["processCount"] = SetupOperations.CloseTargetProcessesAsync(args[1], args[0] == "close-target-worker").GetAwaiter().GetResult().ToString();
                    result["status"] = "ok";
                    break;
                case "verify-worker":
                    SetupOperations.VerifyMicrosoftInstaller(args[1], args[2] == "-" ? "" : args[2]);
                    result["status"] = "ok";
                    break;
                case "download":
                    using (var cancellation = new CancellationTokenSource())
                    {
                        var monitor = Task.Run(async () =>
                        {
                            while (!cancellation.IsCancellationRequested)
                            {
                                if (File.Exists(report + ".cancel")) { cancellation.Cancel(); break; }
                                await Task.Delay(100);
                            }
                        });
                        try
                        {
                            var clock = Stopwatch.StartNew();
                            SetupOperations.WriteResult(report, new Dictionary<string, string> { ["status"] = "running" }, false);
                            SetupOperations.DownloadInstallerAsync(new Uri(args[1]), args[2], (received, total) =>
                            {
                                if (clock.ElapsedMilliseconds < 250 && received != total) return;
                                clock.Restart();
                                SetupOperations.WriteResult(report, new Dictionary<string, string> { ["status"] = "running",
                                    ["received"] = received.ToString(), ["total"] = total?.ToString() ?? "0" }, false);
                            }, cancellationToken: cancellation.Token).GetAwaiter().GetResult();
                            result["status"] = "ok";
                        }
                        finally { cancellation.Cancel(); monitor.GetAwaiter().GetResult(); }
                    }
                    break;
                case "install":
                    using (var lease = new FileStream(args[1], FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        // Keep the file immutable across the supervised native trust
                        // check and launch. Trust providers must never stall Setup.
                        string verificationReport = report + ".verification.ini";
                        if (RunWorker(new[] { "verify", args[1], args[2], verificationReport }, verificationReport,
                            TimeSpan.FromSeconds(15)) != 0)
                        {
                            if (File.Exists(verificationReport)) result["verification"] = File.ReadAllText(verificationReport);
                            throw new IOException("运行组件校验失败或超时，未打开安装向导。请查看安装日志。");
                        }
                        using var process = Process.Start(new ProcessStartInfo(args[1])
                        { UseShellExecute = true, Arguments = args[3] == "dotnet" ? "/install /norestart" : "" })
                            ?? throw new IOException("无法打开微软安装向导。");
                        WaitInstaller(process, result);
                    }
                    break;
                case "wait-installer":
                    try
                    {
                        using var process = Process.GetProcessById(int.Parse(args[1]));
                        if (process.StartTime.ToUniversalTime().Ticks != long.Parse(args[2])) result["status"] = "finished";
                        else WaitInstaller(process, result);
                    }
                    catch (ArgumentException) { result["status"] = "finished"; }
                    break;
                case "certificate":
                    using (var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "certutil.exe"))
                    { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "-user", "-addstore", "TrustedPublisher", args[1] } })
                        ?? throw new IOException("无法配置发布者证书。"))
                    {
                        int? code = SetupOperations.WaitForProcessAsync(process, TimeSpan.FromSeconds(15), true).GetAwaiter().GetResult();
                        result["status"] = code == 0 ? "ok" : "error";
                        result["message"] = "发布者证书配置" + (code == 0 ? "完成。" : "未完成，客户端文件已保留。");
                    }
                    break;
                default: throw new ArgumentException("未知安装维护操作。");
            }
        }
        catch (OperationCanceledException)
        {
            result["status"] = File.Exists(report + ".cancel") ? "cancel" : "error";
            result["message"] = result["status"] == "cancel" ? "已取消下载。" : "下载超过十五分钟，请检查网络后重试。";
        }
        catch (TimeoutException)
        {
            result["status"] = "error";
            result["message"] = "一分钟内没有收到下载数据，请检查网络后重试。";
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            result["status"] = "cancel";
            result["message"] = "已取消运行环境安装或管理员授权。";
        }
        catch (Exception ex)
        {
            result["status"] = "error";
            result["message"] = ex.GetBaseException().Message;
            result["detail"] = ex.ToString();
        }
        try { SetupOperations.WriteResult(report, result); }
        catch (IOException) { return 2; }
        catch (UnauthorizedAccessException) { return 2; }
        return result["status"] == "error" ? 1 : 0;
    }

    private static int RunWorker(string[] args, string report, TimeSpan timeout)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(args[0] + "-worker");
        foreach (string argument in args.Skip(1)) start.ArgumentList.Add(argument);
        using var worker = Process.Start(start) ?? throw new IOException("无法启动安装维护检查。");
        int? code = SetupOperations.WaitForProcessAsync(worker, timeout, true).GetAwaiter().GetResult();
        if (code != null) return code.Value;
        SetupOperations.WriteResult(report, new Dictionary<string, string>
        { ["status"] = "error", ["message"] = "安装维护操作超时，请重试或查看日志。", ["operation"] = args[0] });
        return 1;
    }

    private static void Probe(string directory, Dictionary<string, string> result)
    {
        // This process is launched as the original, unelevated user by Inno.
        result["localRoot"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro");
        string? root = RuntimeDiscovery.FindDotNet8X64(directory);
        result["dotnet"] = root != null ? "ready" : "missing";
        result["dotnetRoot"] = root ?? "";
        string? bundled = null;
        string bundledError = "";
        try { bundled = WebViewRuntimeSelection.ResolvePackagedFolder(directory); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or KeyNotFoundException)
        { bundledError = ex.Message; }
        // Do not skip an unusable bundle and then let the client select it again.
        if (bundledError.Length != 0) throw new InvalidDataException(bundledError);
        var browser = RuntimeDiscovery.ProbeWebView2(directory, bundled);
        result["webview"] = browser.Version == null ? "missing" : "ready";
        result["webviewSource"] = bundled == null ? "系统已安装" : "已内置";
        result["webviewSourceKind"] = bundled == null ? "system" : "bundled";
        result["webviewVersion"] = browser.Version ?? "";
        result["webviewPath"] = bundled ?? "系统 WebView2";
        result["status"] = "ok";
    }

    private static void WaitInstaller(Process process, Dictionary<string, string> result)
    {
        long ticks = process.StartTime.ToUniversalTime().Ticks;
        int? code = SetupOperations.WaitForProcessAsync(process, TimeSpan.FromMinutes(15), false).GetAwaiter().GetResult();
        result["status"] = code.HasValue ? InstallerMaintenance.DependencyExitStatus(code.Value) : "timeout";
        result["exitCode"] = code?.ToString() ?? "";
        result["pid"] = process.Id.ToString();
        result["creationTicks"] = ticks.ToString();
        result["message"] = result["status"] switch
        {
            "ok" => "微软安装向导已完成，正在重新检测。", "restart" => "运行环境安装完成，需要重启电脑。",
            "cancel" => "已取消运行环境安装或管理员授权。", "busy" => "其他安装正在进行，请完成后重试。",
            "timeout" => "微软安装向导仍在运行，可以继续等待或退出本次安装。", _ => $"运行环境安装返回 {code}，请查看安装日志。"
        };
    }
}
