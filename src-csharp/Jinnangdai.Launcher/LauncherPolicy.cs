using System.Runtime.InteropServices;

namespace Jinnangdai.Launcher;

public enum DependencyKind { DotNet8X64, WebView2 }
public enum DependencyAction { Close, Download }
public sealed class ClientExitException(int exitCode) : Exception($"客户端异常退出（0x{exitCode:X8}）。下次启动将保留兼容策略，请导出诊断协助排查。")
{ public int ExitCode { get; } = exitCode; }
public sealed record DependencyPrompt(string Component, string Message, string DownloadUrl)
{
    public const string DownloadButton = "下载对应的依赖环境";
    public const string CloseButton = "关闭";
    public static DependencyPrompt For(DependencyKind kind) => kind switch
    {
        DependencyKind.DotNet8X64 => new(".NET 8 运行时（x64）",
            "运行锦囊妙计需要安装对应的依赖环境。当前未检测到 .NET 8 运行时（x64），请先下载安装后重新启动客户端。",
            "https://aka.ms/dotnet-core-applaunch?framework=Microsoft.NETCore.App&framework_version=8.0.0&arch=x64&rid=win-x64"),
        _ => new("Microsoft Edge WebView2 运行时（x64）",
            "运行锦囊妙计需要安装对应的依赖环境。当前未检测到 Microsoft Edge WebView2 运行时（x64），请先下载安装后重新启动客户端。",
            "https://go.microsoft.com/fwlink/p/?LinkId=2124703")
    };
}

public interface ILauncherEnvironment
{
    bool ClientExists { get; }
    bool HasDotNet8X64();
    bool HasWebView2();
    DependencyAction ShowDependency(DependencyPrompt prompt);
    void OpenDownload(string url);
    void StartClient(IReadOnlyList<string> args);
    void ShowError(string message);
}

public static class LauncherPolicy
{
    public const string PublicExecutable = "Jinnangdai.exe";
    public const string ClientExecutable = "Jinnangdai.Client.exe";
    public static int Run(ILauncherEnvironment environment, IReadOnlyList<string> args)
    {
        try
        {
            if (RuntimeInformation.OSArchitecture == Architecture.X86)
            {
                environment.ShowError("此版本仅支持 64 位 Windows。检测到 32 位操作系统，请使用 64 位 Windows 设备。");
                return 3;
            }
            if (!environment.ClientExists)
            {
                environment.ShowError("找不到客户端程序 Jinnangdai.Client.exe，请重新解压完整便携包或重新安装锦囊妙计。");
                return 2;
            }
            DependencyKind? missing = !environment.HasDotNet8X64() ? DependencyKind.DotNet8X64 :
                !environment.HasWebView2() ? DependencyKind.WebView2 : null;
            if (missing != null)
            {
                var prompt = DependencyPrompt.For(missing.Value);
                if (environment.ShowDependency(prompt) == DependencyAction.Download) environment.OpenDownload(prompt.DownloadUrl);
                return 1;
            }
            environment.StartClient(args);
            return 0;
        }
        catch (ClientExitException ex)
        {
            environment.ShowError(ex.Message);
            return ex.ExitCode;
        }
        catch (Exception ex)
        {
            environment.ShowError("客户端启动失败，请重新安装或检查运行环境。\n\n" + ex.Message);
            return 2;
        }
    }
}
