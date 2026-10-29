using System.Text.Json;
using Jinnangdai.Core.Entries;

namespace Jinnangdai.Core.Navigation;

/// <summary>Explicit startup-ad rules. Never infer advertising from an "ad" substring.</summary>
public static class GameAdBlockPolicy
{
    public static readonly TimeSpan StartupDuration = TimeSpan.FromMinutes(2);
    private static readonly string[] AdHosts =
    [
        "doubleclick.net", "googlesyndication.com", "googleadservices.com",
        "pos.baidu.com", "cpro.baidu.com"
    ];
    private static readonly string[] AdPaths = ["/ads/", "/advertisement/"];
    private static readonly HashSet<string> OfficialLoginPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/login/index.html", "/login/x/index", "/10/pc/index.php", "/10/pc/bilibiliWD_index.php"
    };
    public const string AdSelectors = ".wg-ad,.down-banner,.game12-tips,#game-ad,.game-ad,[data-game-ad]";

    public static bool IsLoginDocument(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Host.Equals("web.sanguosha.com", StringComparison.OrdinalIgnoreCase) && OfficialLoginPaths.Contains(uri.AbsolutePath);

    public static bool IsGameDocument(string? url) => !IsLoginDocument(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == "https" || uri.Scheme == "http") && EntriesManager.MatchesAnyEntry(uri);

    public static bool ShouldBlock(string? url, bool startupActive, string? sourceDocumentUrl = null)
    {
        if (!startupActive || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && uri.Scheme != "http")) return false;
        if (IsLoginDocument(sourceDocumentUrl)) return false;
        // A game can navigate back to login while its startup window is still active.
        if (IsGameDocument(url) ||
            uri.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase) ||
            uri.AbsolutePath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return false;
        if (uri.Host.Equals("web-login-api.sanguosha.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Equals("web-login-apitest.sanguosha.com", StringComparison.OrdinalIgnoreCase)) return false;
        if (AdHosts.Any(host => IsHost(uri.Host, host))) return true;
        if (!IsHost(uri.Host, "sanguosha.com") && !IsHost(uri.Host, "4399iw2.com")) return false;
        return uri.AbsolutePath.Equals("/img/10th_tmp/yjcm_n_ban.png", StringComparison.OrdinalIgnoreCase) ||
            AdPaths.Any(path => uri.AbsolutePath.StartsWith(path, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsHost(string host, string expected) => host.Equals(expected, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + expected, StringComparison.OrdinalIgnoreCase);

    // Runs at document-created, before the game runtime; also included in enhancement retries.
    public static string BuildDocumentScript() => """
        (function installGameStartupAdBlock() {
            if (window.__JND_GAME_AD_BLOCK) return;
            let u; try { u = new URL(location.href); } catch (_) { return; }
            const host = u.hostname.toLowerCase(), path = u.pathname.toLowerCase();
            const at = name => host === name || host.endsWith('.' + name);
            if (host === 'web.sanguosha.com' && ['/login/index.html', '/login/x/index', '/10/pc/index.php', '/10/pc/bilibiliWD_index.php'].includes(path)) return;
            const game = (at('sanguosha.com') && /^\/(?:x|10|10th)\/pc(?:\/|$)/.test(path)) ||
                (/(^|\.)(?:4399iw\d*|iwan4399)\.com$/.test(host) && /\/yxxsgs(?:\/|$)/.test(path)) ||
                (at('qqopenapp.com') && /\/pc\/qqlobby_index\.php/.test(path)) || (at('wan.baidu.com') && path === '/game' && u.searchParams.get('gameId') === '19793616') ||
                (at('sgsszn.wan.360.cn') && path === '/game_login.php');
            if (!game) return;
            window.__JND_GAME_AD_BLOCK = true;
            const adHosts = __AD_HOSTS__;
            const blocked = raw => {
                try {
                    const url = new URL(raw, location.href), h = url.hostname.toLowerCase();
                    if (!['http:', 'https:'].includes(url.protocol)) return false;
                    if (/^\/(?:login|api)(?:\/|$)/i.test(url.pathname) || /^web-login-api(?:test)?\.sanguosha\.com$/.test(h)) return false;
                    if (adHosts.some(name => h === name || h.endsWith('.' + name))) return true;
                    return (h === 'sanguosha.com' || h.endsWith('.sanguosha.com') || h === '4399iw2.com' || h.endsWith('.4399iw2.com')) &&
                        (/^\/(?:ads|advertisement)\//i.test(url.pathname) || url.pathname.toLowerCase() === '/img/10th_tmp/yjcm_n_ban.png');
                } catch (_) { return false; }
            };
            const clean = () => {
                for (const node of document.querySelectorAll?.('__AD_SELECTORS__') || []) node.remove();
                for (const node of document.querySelectorAll?.('iframe[src],img[src]') || []) {
                    if (blocked(node.getAttribute('src'))) node.remove();
                }
            };
            const observer = new MutationObserver(clean);
            const mount = () => {
                if (!document.documentElement) return;
                observer.observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['src', 'class', 'id', 'data-game-ad'] });
                clean();
            };
            if (document.documentElement) mount(); else document.addEventListener('DOMContentLoaded', mount, { once: true });
            setTimeout(() => observer.disconnect(), 120000);
        })();
        """.Replace("__AD_HOSTS__", JsonSerializer.Serialize(AdHosts)).Replace("__AD_SELECTORS__", AdSelectors);
}

public sealed class GameAdBlockSession
{
    private DateTimeOffset _until;
    public bool IsActive(DateTimeOffset now) => now < _until;
    public void BeginDocument(string? url, DateTimeOffset now, bool topLevel)
    {
        if (GameAdBlockPolicy.IsGameDocument(url)) _until = now + GameAdBlockPolicy.StartupDuration;
        else if (topLevel) _until = default;
    }
}
