using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Jinnangdai.Core.Entries;

public class WebCallbackPayload
{
    public string? Href { get; set; }
    public string? Code { get; set; }
    public string? SubOpenId { get; set; }
    public string? OpenToken { get; set; }

    public object ToSerializableObject()
    {
        if (!string.IsNullOrEmpty(SubOpenId) && !string.IsNullOrEmpty(OpenToken))
        {
            return new { subOpenId = SubOpenId, openToken = OpenToken };
        }
        if (!string.IsNullOrEmpty(Code))
        {
            return new { code = Code };
        }
        return new { href = Href ?? "" };
    }
}

public static class WebLoginOAuthHelper
{
    private static readonly Dictionary<string, string> WebTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        { "steam", "Steam 账号登录" },
        { "oppo", "OPPO 账号登录" },
        { "vivo", "vivo 账号登录" },
        { "xiaomi", "小米账号登录" },
        { "qq", "QQ 账号登录" },
        { "huawei", "华为账号登录" },
        { "honor", "荣耀账号登录" }
    };

    public static string GetTitle(string provider)
    {
        return WebTitles.TryGetValue(provider, out var title) ? title : "官方网页登录";
    }

    public static int GetWidth(string provider)
    {
        return (provider.Equals("huawei", StringComparison.OrdinalIgnoreCase) ||
                provider.Equals("honor", StringComparison.OrdinalIgnoreCase))
            ? 880
            : 460;
    }

    public static int GetHeight(string provider)
    {
        return 620;
    }

    public static bool IsWebProvider(string provider)
    {
        return WebTitles.ContainsKey(provider);
    }

    /// <summary>
    /// 对标原版 webCallback(provider, rawUrl) 规则，监听导航并拦截第三方 OAuth 凭据重定向
    /// </summary>
    public static WebCallbackPayload? CheckCallback(string provider, string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;

        if (provider.Equals("steam", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) &&
                u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                u.Host.Equals("10th-ly-login.sanguosha.com", StringComparison.OrdinalIgnoreCase) &&
                u.AbsolutePath.Equals("/steam/oauth/callback.html", StringComparison.OrdinalIgnoreCase) &&
                u.Fragment.Contains("access_token="))
            {
                return new WebCallbackPayload { Href = rawUrl };
            }
        }
        else if (provider.Equals("qq", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u))
            {
                if (u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                    u.Host.Equals("imgcache.qq.com", StringComparison.OrdinalIgnoreCase) &&
                    u.AbsolutePath.Equals("/open/connect/widget/mobile/login/proxy.htm", StringComparison.OrdinalIgnoreCase))
                {
                    return new WebCallbackPayload { Href = rawUrl };
                }
                if (u.Scheme.Equals("auth", StringComparison.OrdinalIgnoreCase) &&
                    u.Host.Equals("tauth.qq.com", StringComparison.OrdinalIgnoreCase))
                {
                    return new WebCallbackPayload { Href = rawUrl };
                }
            }
        }
        else if (provider.Equals("huawei", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) &&
                u.Scheme.Equals("com.huawei.apps.111830943", StringComparison.OrdinalIgnoreCase) &&
                u.AbsolutePath.Equals("/oauth2redirect", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(u.Query, @"[?&]code="))
            {
                return new WebCallbackPayload { Href = rawUrl };
            }
        }
        else if (provider.Equals("honor", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) &&
                u.Scheme.Equals("hms", StringComparison.OrdinalIgnoreCase) &&
                u.Host.Equals("redirect_url", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(rawUrl, @"[?&]code="))
            {
                return new WebCallbackPayload { Href = rawUrl };
            }
        }
        else if (provider.Equals("xiaomi", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) &&
                (u.Host.Equals("game.xiaomi.com", StringComparison.OrdinalIgnoreCase) || u.Host.Equals("account.xiaomi.com", StringComparison.OrdinalIgnoreCase)) &&
                u.AbsolutePath.Equals("/oauthcallback/mioauth", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(GetQueryParam(u, "code")))
            {
                return new WebCallbackPayload { Href = rawUrl };
            }
        }
        else if (provider.Equals("oppo", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) &&
                u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                u.Host.Equals("game-login.heytap.com", StringComparison.OrdinalIgnoreCase) &&
                u.AbsolutePath.StartsWith("/game-union-h5/h5/client-login/", StringComparison.OrdinalIgnoreCase))
            {
                string code = ExtractOppoCode(u);
                if (Regex.IsMatch(code, @"^[A-Za-z0-9+/=_.~-]{8,4096}$"))
                {
                    return new WebCallbackPayload { Code = code };
                }
            }
        }

        return null;
    }

    private static string GetQueryParam(Uri uri, string paramName)
    {
        string query = uri.Query.TrimStart('?');
        foreach (var pair in query.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(new[] { '=' }, 2);
            if (parts.Length == 2 && parts[0].Equals(paramName, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }
        return string.Empty;
    }

    private static string ExtractOppoCode(Uri uri)
    {
        string code = GetQueryParam(uri, "code");
        if (!string.IsNullOrEmpty(code)) return code;

        string fragment = uri.Fragment.TrimStart('#');
        int qIdx = fragment.IndexOf('?');
        string fragmentQuery = qIdx >= 0 ? fragment.Substring(qIdx + 1) : fragment;

        foreach (var pair in fragmentQuery.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(new[] { '=' }, 2);
            if (parts.Length == 2 && parts[0].Equals("code", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }
        return string.Empty;
    }
}
