using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Jinnangdai.Core.Models;

public record QrStepsResult(
    string[] Steps,
    string[] States, // "wait", "cur", "done", "busy"
    string FooterText
);

public static class QrCopyHelper
{
    private static readonly Dictionary<string, string> QrAppMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["qq"] = "QQ",
        ["wx"] = "微信",
        ["WeGame"] = "QQ",
        ["WeGame - QQ"] = "QQ",
        ["WeGame - 微信"] = "微信",
        ["bilibili"] = "bilibili",
        ["bilibili 扫码登录"] = "bilibili",
        ["steam"] = "Steam",
        ["Steam 扫码登录"] = "Steam",
        ["oppo"] = "OPPO",
        ["OPPO 扫码登录"] = "OPPO",
        ["xiaomi"] = "小米",
        ["小米扫码登录"] = "小米",
        ["vivo"] = "VIVO",
        ["VIVO 扫码登录"] = "VIVO",
        ["huawei"] = "华为",
        ["华为扫码登录"] = "华为",
        ["honor"] = "荣耀",
        ["荣耀扫码登录"] = "荣耀"
    };

    private static readonly Dictionary<string, string> ReasonMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["QR_EXPIRED"] = "二维码已过期",
        ["ATTEMPT_EXPIRED"] = "二维码已过期",
        ["OPPO_QR_CANCELED"] = "手机端已取消登录",
        ["LOGIN_CANCELLED"] = "手机端已取消登录",
        ["QQ_REJECTED_68"] = "手机端已取消登录",
        ["WX_REJECTED_403"] = "手机端已取消登录",
        ["REQUEST_TIMEOUT"] = "连接超时",
        ["NETWORK_ERROR"] = "网络连接失败",
        ["OPPO_TE_UNAVAILABLE"] = "登录环境校验失败",
        ["OPPO_IDENTIFY_TIMEOUT"] = "安全验证超时",
        ["OPPO_CAPTCHA_TIMEOUT"] = "安全验证超时",
        ["OPPO_IDENTIFY_CLOSED"] = "已关闭安全验证",
        ["OPPO_CAPTCHA_CANCELLED"] = "已关闭安全验证",
        ["OPPO_CAPTCHA_LOADFAIL"] = "安全验证加载失败",
        ["OPPO_CAPTCHA_SDK_UNAVAILABLE"] = "安全验证加载失败",
        ["OPPO_IDENTIFY_NO_TICKET"] = "安全验证加载失败",
        ["VIVO_REAL_NAME_REQUIRED"] = "账号未实名认证",
        ["VIVO_NATIVE_CONFIRMATION_REQUIRED"] = "需在官方应用中确认",
        ["NATIVE_CONFIRMATION_REQUIRED"] = "需在官方应用中确认",
        ["OPPO_GAME_ACCOUNT_CONFIRMATION_REQUIRED"] = "需在官方应用中确认",
        ["OPPO_COMPLETION_REQUIRED"] = "需在官方应用中确认",
        ["HUAWEI_SCOPE_CONFIRMATION_REQUIRED"] = "需在官方应用中确认",
        ["STEAM_AGREEMENT_REQUIRED"] = "需在官方应用中确认",
        ["XIAOMI_ACCOUNT_BINDING_REQUIRED"] = "需在官方应用中确认",
        ["VIVO_ACCOUNT_SELECTION_REQUIRED"] = "请使用 vivo 网页登录选择游戏账号",
        ["OPPO_GAME_ACCOUNT_SELECTION_REQUIRED"] = "暂不支持多个游戏账号",
        ["VIVO_ACCOUNT_UNAVAILABLE"] = "账号已冻结或受限",
        ["BILI_ACCOUNT_RESTRICTED"] = "账号已冻结或受限",
        ["ACCOUNT_MISMATCH"] = "扫码账号与原账号不同",
        ["QR_ENCODING_FAILED"] = "二维码显示失败",
        ["BRIDGE_TIMEOUT"] = "扫码组件连接超时",
        ["LOGIN_CANCEL_TIMEOUT"] = "旧登录请求未结束，请重新打开此标签页",
        ["WX_QR_CAPABILITY_UNAVAILABLE"] = "微信授权页暂不可用，请重试并检查网络",
        ["WX_QR_IMAGE_INVALID"] = "微信二维码加载失败，请重新获取",
        ["VIVO_CIPHER_INVALID"] = "vivo 登录接口响应异常，请重试或使用网页登录",
        ["NETWORK_ERROR"] = "网络连接失败"
    };

    private static readonly Regex QrExpiredRegex = new(@"_QR_EXPIRED$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex NetworkRegex = new(@"^ERR_|NETWORK", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Http5xxRegex = new(@"^HTTP_5\d\d$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex RejectedRegex = new(@"^HTTP_4\d\d$|_REJECTED|^STEAM_RESULT_|^OPPO_QR_STATUS_", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex BrokenRegex = new(@"_CHANGED$|_UNAVAILABLE$|_INVALID$|_INVALID_JSON$|_MISMATCH$|_MISSING$|_DENIED$|_ENCODING_FAILED$|^INVALID_JSON$|^REDIRECT_|_TOO_LARGE$|^WEB_LOCK", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string ResolveReason(string? code, string? provider = null)
    {
        if (string.IsNullOrWhiteSpace(code)) return "登录未完成";
        string c = code.Trim();

        if (string.Equals(provider, "steam", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(provider, "Steam 扫码登录", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(provider, "Steam 网页登录", StringComparison.OrdinalIgnoreCase))
        {
            if (c.Equals("NETWORK_ERROR", StringComparison.OrdinalIgnoreCase) ||
                c.Equals("REQUEST_TIMEOUT", StringComparison.OrdinalIgnoreCase) ||
                NetworkRegex.IsMatch(c))
            {
                return "无法连接 Steam";
            }
        }

        if (ReasonMap.TryGetValue(c, out var text)) return text;

        if (QrExpiredRegex.IsMatch(c)) return ReasonMap["QR_EXPIRED"];
        if (NetworkRegex.IsMatch(c)) return ReasonMap["NETWORK_ERROR"];
        if (Http5xxRegex.IsMatch(c)) return "平台服务器繁忙";
        if (RejectedRegex.IsMatch(c)) return "平台拒绝了本次登录";
        if (BrokenRegex.IsMatch(c)) return "该方式暂时不可用";

        return "登录未完成";
    }

    public static QrStepsResult GetSteps(string? provider, string? stage, string? errorCode = null, int retry = 0)
    {
        string p = provider?.Trim() ?? "";
        string app = QrAppMap.TryGetValue(p, out var a) ? a : p.Replace(" 扫码登录", "").Replace("扫码登录", "").Trim();
        if (string.IsNullOrEmpty(app)) app = "手机";

        bool isOppo = string.Equals(p, "oppo", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(p, "OPPO 扫码登录", StringComparison.OrdinalIgnoreCase);

        string[] steps = isOppo
            ? ["打开 OPPO 应用商城", "“我的账号” - 扫一扫", "进入游戏"]
            : [$"用手机 {app} 扫码", "在手机上确认登录", "进入游戏"];

        string s = stage?.Trim().ToLowerInvariant() ?? "";

        return s switch
        {
            "loading" => new QrStepsResult(steps, ["wait", "wait", "wait"], "正在获取二维码"),
            "retrying" => new QrStepsResult(steps, ["wait", "wait", "wait"], retry > 0 ? $"网络连接失败，正在重试（{retry}/3）" : "网络连接失败，正在重试"),
            "scan" => new QrStepsResult(steps, ["cur", "wait", "wait"], ""),
            "confirm" => new QrStepsResult(steps, ["done", "cur", "wait"], "请在手机上确认登录"),
            "verify" => new QrStepsResult(steps, ["done", "done", "busy"], "正在风控校验中"),
            "exchanging" => new QrStepsResult(steps, ["done", "done", "busy"], "已收到授权结果，账号校验中"),
            "entering" or "ready" => new QrStepsResult(steps, ["done", "done", "busy"], "正在进入游戏"),
            "error" => new QrStepsResult(steps, ["cur", "wait", "wait"], ResolveReason(errorCode, provider)),
            _ => new QrStepsResult(steps, ["wait", "wait", "wait"], "")
        };
    }
}
