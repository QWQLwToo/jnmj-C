namespace Jinnangdai.Core.Security;

public static class CredentialOriginPolicy
{
    public static string[] Hosts(string entry) => entry switch
    {
        "guanfu" => ["web.sanguosha.com"],
        "4399" => ["my.4399.com", "passport.4399.com", "ptlogin.4399.com", "sys.4399.com"],
        "qqgame" => ["xui.ptlogin2.qq.com", "ssl.ptlogin2.qq.com", "graph.qq.com", "qqgame.qq.com"],
        "baidu" => ["passport.baidu.com", "wappass.baidu.com", "wan.baidu.com"],
        "360" => ["i.360.cn", "login.360.cn", "sgsszn.wan.360.cn"],
        _ => []
    };
    public static bool CanUse(string entry, string? source) => Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && Hosts(entry).Contains(uri.Host, StringComparer.OrdinalIgnoreCase) &&
        (entry != "guanfu" || uri.AbsolutePath is "/login/x/index" or "/login/index.html");
}
