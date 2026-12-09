namespace Jinnangdai.Assets;

/// <summary>Unencrypted static UI assets, independent of the encrypted runtime payload.</summary>
public static class StaticAssets
{
    private static readonly IReadOnlyDictionary<string, string> SiteIcons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sanguosha"] = "sanguosha.ico", ["4399"] = "4399.ico", ["qqgame"] = "qqgame.ico", ["baidu"] = "baidu.png",
        ["360"] = "360.ico", ["wegame"] = "wegame.ico", ["bilibili"] = "bilibili.ico", ["steam"] = "steam.ico",
        ["qq"] = "qq.ico", ["oppo"] = "oppo.ico", ["xiaomi"] = "xiaomi.ico", ["vivo"] = "vivo.png",
        ["huawei"] = "huawei.png", ["honor"] = "honor.png",
    };
    private static readonly IReadOnlyDictionary<string, string> ChannelIcons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["guanfu"] = "sanguosha", ["4399"] = "4399", ["qqgame"] = "qqgame", ["baidu"] = "baidu", ["360"] = "360",
        ["WeGame"] = "wegame", ["QQ"] = "qq", ["哔哩哔哩"] = "bilibili", ["Steam"] = "steam", ["OPPO"] = "oppo",
        ["小米"] = "xiaomi", ["VIVO"] = "vivo", ["华为"] = "huawei", ["荣耀"] = "honor",
    };

    /// <summary>Returns an opaque asset key, never a caller-supplied path or URL.</summary>
    public static string? GetSiteIconKey(string? channelOrBrand) =>
        channelOrBrand is not null && ChannelIcons.TryGetValue(channelOrBrand, out string? key) ? key : null;

    /// <summary>Reads only the fixed embedded favicon whitelist. Caller owns the stream.</summary>
    public static bool TryOpenSiteIcon(string? key, out Stream? stream, out string contentType)
    {
        stream = null; contentType = "application/octet-stream";
        if (key is null || !SiteIcons.TryGetValue(key, out string? file)) return false;
        stream = typeof(StaticAssets).Assembly.GetManifestResourceStream("Jinnangdai.Assets.SiteIcons." + file);
        contentType = file.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/vnd.microsoft.icon";
        return stream is not null;
    }

    /// <summary>Opens the original 512px loading logo. The caller owns the stream.</summary>
    public static Stream OpenLoadingLogo() =>
        typeof(StaticAssets).Assembly.GetManifestResourceStream("Jinnangdai.Assets.LoadingLogo.png")
        ?? throw new InvalidDataException("Loading logo resource missing from Jinnangdai.Assets.dll.");
}
