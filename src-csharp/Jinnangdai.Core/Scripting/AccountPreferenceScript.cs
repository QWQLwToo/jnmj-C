using System.Security.Cryptography;
using System.Text;

namespace Jinnangdai.Core.Scripting;

internal static class AccountPreferenceScript
{
    private const string SmallHash = "1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6";
    private static readonly Lazy<string> Bridge = new(() => Read("AccountPreferences.js"));
    public static string Install => Bridge.Value;

    private static string Read(string name)
    {
        using var resource = typeof(AccountPreferenceScript).Assembly.GetManifestResourceStream("Jinnangdai.Core.Scripting." + name)
            ?? throw new InvalidOperationException("缺少账号偏好脚本：" + name);
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    }

    public static string AdaptSmall(string code, string version, string hash)
    {
        if (version != "1.21.0" || hash != SmallHash ||
            !Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).Equals(hash, StringComparison.OrdinalIgnoreCase))
            return code;

        // Match only the locked upstream source. A new upstream revision must
        // be checked against its own event and storage contracts before use.
        int start = code.IndexOf("function ml(e){", StringComparison.Ordinal);
        int end = code.IndexOf("const gl=[", start, StringComparison.Ordinal);
        code = code[..start] + Read("DaxiaochaoAdapter.js") + "\nfunction ml(){__dxcCheckSettlement();}" + code[end..];
        return code
            .Replace("r?JSON.parse(r):t}async function l", "r?__dxcParse(r,t):t}function __dxcParse(raw,fallback){try{return JSON.parse(raw)}catch{return fallback}}async function l")
            .Replace("e[t]=n,\"padding\"==t", "e[t]=n,__dxcChanged(t,n),\"padding\"==t")
            .Replace("return !!St.autoReceiveSwitch&&function(e)", "return __jndPrefs.claim&&!!St.autoReceiveSwitch&&function(e)")
            .Replace("function Ze(){St.autoReceiveSwitch", "function Ze(){__jndPrefs.claim&&St.autoReceiveSwitch")
            .Replace("function Qe(){const e=Ye;", "function Qe(){if(!__jndPrefs.claim||!St.autoReceiveSwitch)return Xe();const e=Ye;")
            .Replace("if(!e||!e.started)return;const t=Se(e.claimGateAt)", "if(!e||!e.started||!__jndPrefs.claim||!St.autoReceiveSwitch||e.userID!==__jndPrefs.uid)return;const t=Se(e.claimGateAt)")
            .Replace("function Ne(e){const t=String(e||(null==De?void 0:De.userID)||\"\");if(!t)return De;",
                "function Ne(e){const t=String(e||__jndPrefs.uid||(null==De?void 0:De.userID)||vt.userID||\"\");if(!t||t===\"0\"||__jndPrefs.uid&&t!==__jndPrefs.uid)return null;")
            .Replace("if(!vt.userID&&e.userID&&Le&&", "if(e.userID&&Le&&(!vt.userID||G===\"CRespLogin\"||G===\"ClientLoginRep\")&&")
            .Replace("W.size&&te(e);for(const n of Y)", "W.size&&te(e);if(De?.started)Le();for(const n of Y)")
            .Replace("else if(ue())return e.weekSent", "else if(__dxcOnce('week',ue))return e.weekSent")
            .Replace("else if(fe())return e.monthSent", "else if(__dxcOnce('month',fe))return e.monthSent")
            .Replace("else if(pe())return e.rankSent", "else if(__dxcOnce('rank',pe))return e.rankSent")
            .Replace("else if(he())return e.rankMonthSent", "else if(__dxcOnce('rankMonth',he))return e.rankMonthSent")
            .Replace("else if(me())return e.sealSent", "else if(__dxcOnce('seal',me))return e.sealSent")
            .Replace("!e.rewardAttempted&&ce(t.day)", "!e.rewardAttempted&&__dxcOnce('reward:'+t.day,()=>ce(t.day))")
            .Replace("!e.signAttempted&&de(t.day)", "!e.signAttempted&&__dxcOnce('sign:'+t.day,()=>de(t.day))");
    }
}
