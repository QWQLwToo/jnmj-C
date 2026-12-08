namespace Jinnangdai.Core.Caching;

// WebView2 glob filters only decide which requests cross the native event bridge.
// SharedAssetCache and GameAdBlockPolicy still validate the full URI and headers.
public static class BrowserRequestFilters
{
    public static IReadOnlyList<string> StaticAssets { get; } = BuildAssets();
    public static IReadOnlyList<string> StartupAds { get; } = new[]
    {
        "*://*.doubleclick.net/*", "*://doubleclick.net/*",
        "*://*.googlesyndication.com/*", "*://googlesyndication.com/*",
        "*://*.googleadservices.com/*", "*://googleadservices.com/*",
        "*://pos.baidu.com/*", "*://cpro.baidu.com/*",
        "*://*sanguosha.com/ads/*", "*://*sanguosha.com/advertisement/*",
        "*://*4399iw2.com/ads/*", "*://*4399iw2.com/advertisement/*"
    };

    private static string[] BuildAssets()
    {
        string[] hosts = ["sanguosha.com", "yokaverse.com", "4399ytzg2.com", "4399iw*.com", "iwan4399.com"];
        string[] extensions = ["css", "png", "jpg", "jpeg", "webp", "gif", "svg", "atlas", "sgs", "bin", "wasm",
            "ttf", "otf", "woff", "woff2", "fnt", "ani", "sk", "skel", "plist", "lh", "ls", "lmat", "lm", "lani", "lav", "ltc", "lsani", "ktx", "pvr", "astc"];
        return hosts.SelectMany(host => extensions.Select(extension => $"*://*{host}/*.{extension}*")).ToArray();
    }
}
