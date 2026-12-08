namespace Jinnangdai.Core.Scripting;

public static class AuthenticationCleanupPolicy
{
    // Confirmed from the official 10th-client login page. Other keys, especially
    // jnd:plugins:v1, settings and remembered account names, are never enumerated.
    public const string PrepareLogoutScript = """
    (()=>{
        sessionStorage.removeItem('wegame.qq.tab.v1');
        let officialToken = null;
        if (location.origin === 'https://web.sanguosha.com') {
            officialToken = localStorage.getItem('$SGS_LOGIN_TOKEN');
            for (const key of ['SGS_USERINFO_KEY','$SGS_LOGIN_TOKEN','SGS_TICKET_FIRSTGET_TIME']) localStorage.removeItem(key);
        }
        return {officialToken};
    })()
    """;

    public static bool IsAuthenticationCookie(string domain, string name)
    {
        domain = domain.TrimStart('.').ToLowerInvariant();
        if (domain == "cas.dobest.cn") return true;
        // The 4399 shared login contract uses these two identity/authentication cookies.
        return (domain == "4399.com" || domain.EndsWith(".4399.com", StringComparison.Ordinal)) && name is "Pauth" or "Puser";
    }
}
