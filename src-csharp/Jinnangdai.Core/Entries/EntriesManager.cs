using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Jinnangdai.Common.Models;

namespace Jinnangdai.Core.Entries;

public static class EntriesManager
{
    private static readonly Regex OfficialHostRegex = new(@"((^|\.)sanguosha\.com)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex OfficialPathRegex = new(@"\/(?:x|10|10th)\/pc(?:\/|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex FourThreeNineNineHostRegex = new(@"((^|\.)(?:4399iw\d*|iwan4399)\.com)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FourThreeNineNinePathRegex = new(@"\/yxxsgs(?:\/|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex QqGameHostRegex = new(@"((^|\.)qqopenapp\.com)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex QqGamePathRegex = new(@"\/pc\/qqLobby_index\.php", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SevenKSevenKHostRegex = new(@"((^|\.)7k7k\.com)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BaiduHostRegex = new(@"((^|\.)wan\.baidu\.com)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ThreeSixZeroHostRegex = new(@"((^|\.)sgsszn\.wan\.360\.cn)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static readonly IReadOnlyList<ChannelEntry> Entries = new List<ChannelEntry>
    {
        new("guanfu", "官服", "https://web.sanguosha.com/login/x/index", true, "official-new", false),
        new("4399", "4399", "https://my.4399.com/yxsgs/", true, "4399-new", true),
        new("qqgame", "QQ 大厅", "https://qqgame.qq.com/webappframe/?appid=10951", false, null, false),
        new("baidu", "百度", "https://wan.baidu.com/gamedetail?gameId=19793616", false, null, false),
        new("360", "360", "https://sgsszn.wan.360.cn/game_login.php", false, null, false),
    }.AsReadOnly();

    public static readonly IReadOnlyList<ChannelEntry> RetiredEntries = new List<ChannelEntry>
    {
        new("7k7k", "7K7K", "https://h5.7k7k.com/game/960982bec2f555de44ea43ca8a7ef418", false, null, false),
    }.AsReadOnly();

    public static readonly IReadOnlyList<ProviderEntry> Providers = new List<ProviderEntry>
    {
        new("qq", "WeGame - QQ", "WeGame"),
        new("wx", "WeGame - 微信", "WeGame"),
        new("bilibili", "bilibili 扫码登录", "哔哩哔哩"),
        new("steam", "Steam 扫码登录", "Steam"),
        new("oppo", "OPPO 扫码登录", "OPPO"),
        new("xiaomi", "小米扫码登录", "小米"),
        new("vivo", "VIVO 扫码登录", "VIVO"),
        new("huawei", "华为扫码登录", "华为"),
        new("honor", "荣耀扫码登录", "荣耀"),
    }.AsReadOnly();

    public static readonly IReadOnlyList<ProviderEntry> WebProviders = new List<ProviderEntry>
    {
        new("steam", "Steam 网页登录", "Steam"),
        new("qq", "QQ 网页登录", "QQ"),
        new("oppo", "OPPO 网页登录", "OPPO"),
        new("vivo", "vivo 网页登录", "vivo"),
        new("xiaomi", "小米网页登录", "小米"),
        new("huawei", "华为网页登录", "华为"),
        new("honor", "荣耀网页登录", "荣耀"),
    }.AsReadOnly();

    private static readonly Dictionary<string, string> LandingTrimCssMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["web.sanguosha.com"] = ".down-banner,.game12-tips{display:none!important}html:has(#sgsBgVideo){height:100%}body:has(#sgsBgVideo){min-height:100%;background-size:cover!important;background-position:center!important}",
        ["my.4399.com"] = ".wg-ad{display:none!important}"
    };

    public static string GetLandingTrimCss(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return string.Empty;
        string h = host!.Trim().ToLowerInvariant();
        return LandingTrimCssMap.TryGetValue(h, out var css) ? css : string.Empty;
    }

    public static bool IsOfficial(Uri url)
    {
        return OfficialHostRegex.IsMatch(url.Host) && OfficialPathRegex.IsMatch(url.AbsolutePath);
    }

    public static bool MatchesEntry(string entryId, Uri url)
    {
        return entryId switch
        {
            "guanfu" => IsOfficial(url),
            "4399" => (FourThreeNineNineHostRegex.IsMatch(url.Host) && FourThreeNineNinePathRegex.IsMatch(url.AbsolutePath)) || IsOfficial(url),
            "qqgame" => QqGameHostRegex.IsMatch(url.Host) && QqGamePathRegex.IsMatch(url.AbsolutePath),
            "7k7k" => (SevenKSevenKHostRegex.IsMatch(url.Host) && !url.AbsolutePath.StartsWith("/game", StringComparison.OrdinalIgnoreCase)) || IsOfficial(url),
            "baidu" => (BaiduHostRegex.IsMatch(url.Host) && url.AbsolutePath == "/game" && url.Query.Contains("gameId=19793616")) || IsOfficial(url),
            "360" => (ThreeSixZeroHostRegex.IsMatch(url.Host) && url.AbsolutePath == "/game_login.php") || IsOfficial(url),
            _ => false
        };
    }

    public static bool MatchesAnyEntry(Uri url)
    {
        // Retired entries remain addressable for restoring old tab metadata, but
        // Electron's active entry matcher intentionally excludes them. Keeping
        // them out here prevents the runtime from mounting on a retired portal.
        foreach (var entry in Entries)
        {
            try
            {
                if (MatchesEntry(entry.Id, url)) return true;
            }
            catch { /* ignored */ }
        }
        return false;
    }

    public static ChannelEntry? GetEntryById(string id)
    {
        return Entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? RetiredEntries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public static ChannelEntry? GetEntryByLabel(string label)
    {
        return Entries.FirstOrDefault(e => string.Equals(e.Label, label, StringComparison.OrdinalIgnoreCase))
            ?? RetiredEntries.FirstOrDefault(e => string.Equals(e.Label, label, StringComparison.OrdinalIgnoreCase));
    }

    public static ProviderEntry? GetProviderById(string id)
    {
        return Providers.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? WebProviders.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public static string GetChipLabel(string entryId, string? providerId = null)
    {
        if (!string.IsNullOrEmpty(providerId))
        {
            var p = GetProviderById(providerId!);
            if (p != null) return p.Label;
        }

        var entry = GetEntryById(entryId);
        return entry?.Label ?? "官服";
    }
}
