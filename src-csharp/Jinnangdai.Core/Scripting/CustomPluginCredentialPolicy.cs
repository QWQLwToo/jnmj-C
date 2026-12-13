using System.Text.RegularExpressions;

namespace Jinnangdai.Core.Scripting;

/// <summary>
/// Best-effort preflight for direct page scripts. It catches common static
/// credential reads; dynamic code generation and obfuscation can bypass it.
/// </summary>
public static class CustomPluginCredentialPolicy
{
    public const string BlockedNotePrefix = "安全检查已自动停用：";

    private static readonly (Regex Pattern, string Reason)[] Rules =
    [
        (Create(@"\bdocument\s*\.\s*cookie\b"), "网页 Cookie"),
        (Create(@"\b(?:window\s*\.\s*|globalThis\s*\.\s*|self\s*\.\s*)?sessionStorage\s*(?:\.|\[)"), "会话存储"),
        (Create(@"\b(?:window\s*\.\s*)?cookieStore\s*\.\s*(?:get|getAll)\s*\("), "Cookie 存储"),
        (Create(@"(?:\.\s*|\[\s*['""])(?:password|passwd|pwd|account|username|userName|userId|loginId|access[_-]?token|refresh[_-]?token|auth(?:orization)?|session(?:Id|Token)?|cookie)\b"), "账号或凭据字段"),
        (Create(@"\b(?:querySelector(?:All)?|getElementById|getElementsByName|namedItem)\s*\([^)]{0,512}(?:type\s*=\s*['""]?password|(?:name|id|autocomplete)\s*=\s*['""]?(?:account|username|userid|password|current-password|login))"), "登录表单字段"),
        (Create(@"\b(?:window\s*\.\s*)?localStorage\s*(?:\.\s*(?:getItem|setItem|removeItem)\s*\(\s*|\[\s*)['""][^'""]*(?:password|passwd|pwd|account|username|token|auth|session|cookie)[^'""]*['""]"), "凭据存储项"),
    ];

    public static string? FindCredentialAccess(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        foreach (var rule in Rules)
        {
            try { if (rule.Pattern.IsMatch(source)) return rule.Reason; }
            catch (RegexMatchTimeoutException) { return "复杂脚本（无法完成安全检查）"; }
        }
        return null;
    }

    public static string ExecutableBody(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        const string endMarker = "// ==/UserScript==";
        int end = source.IndexOf(endMarker, StringComparison.Ordinal);
        return end < 0 ? source : source[(end + endMarker.Length)..];
    }

    private static Regex Create(string pattern) => new(pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromSeconds(2));
}
