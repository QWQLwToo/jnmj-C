using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Core.Services;

/// <summary>Safe adapters into the shared bounded runtime event stream.</summary>
internal static class ChannelRuntimeEvents
{
    public static void RequestStarted(string operationId) => Publish(
        "channel.request", "request-start", "started", operationId, null, "渠道网络请求已开始");

    public static void RequestCompleted(string operationId, string result, string? errorCode) => Publish(
        "channel.request", "request-complete", result, operationId, errorCode, "渠道网络请求已完成");

    public static void DownloadStarted(string operationId) => Publish(
        "github.download", "download-start", "started", operationId, null, "GitHub 更新下载已开始");

    public static void DownloadCompleted(string operationId, string result, string? errorCode) => Publish(
        "github.download", "download-complete", result, operationId, errorCode, "GitHub 更新下载已完成");

    public static void PublicMirrorAttempt(string operationId, bool completed, string? errorCode) => Publish(
        "github.download", "public-mirror", completed ? (errorCode == null ? "success" : "failure") : "started",
        operationId, errorCode, completed ? "GitHub Release 公共备用下载已结束" : "GitHub Release 公共备用下载已开始");

    public static void RouteChanged(DirectedRouteSnapshot route)
    {
        string purpose = route.Purpose switch
        {
            DirectedTrafficPurpose.SteamAuthentication => "Steam 登录",
            DirectedTrafficPurpose.GitHubUpdate => "GitHub 更新",
            _ => "渠道登录"
        };
        (string result, string? errorCode, string description) = route.State switch
        {
            DirectedRouteState.Relaying => ("success", null, purpose + " 正在使用已批准的应用内转发"),
            DirectedRouteState.DirectFallback when route.ErrorCode == "cancelled" => ("cancelled", null, purpose + " 转发连接已取消"),
            DirectedRouteState.DirectFallback => ("failure", SafeError(route.ErrorCode), purpose + " 转发不可用，已回退直连"),
            DirectedRouteState.Offline => ("failure", SafeError(route.ErrorCode), purpose + " 网络连接不可用"),
            _ => ("success", null, purpose + " 正在直连")
        };
        Publish("channel.route", "route", result, Guid.NewGuid().ToString("N"), errorCode, description);
    }

    private static string SafeError(string? code) => code is not null && code.Length <= 64 &&
        code.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? code : "network_failed";

    private static void Publish(string action, string phase, string result, string operationId,
        string? errorCode, string description)
    {
        try
        {
            DiagnosticLog.PublishOperation("channel-protocol", action, phase, result, operationId,
                generation: 0, errorCode: result == "failure" ? errorCode ?? "request_failed" : null,
                displaySlot: null, description: description);
        }
        catch { /* Diagnostics must never change protocol, route or download behavior. */ }
    }
}
