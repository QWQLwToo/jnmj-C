using System;
using System.Linq;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class QrLoginAndGmRequestTests
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Theory]
    [InlineData("qq")]
    [InlineData("wx")]
    [InlineData("wegame")]
    [InlineData("bilibili")]
    [InlineData("steam")]
    [InlineData("oppo")]
    [InlineData("xiaomi")]
    [InlineData("vivo")]
    [InlineData("huawei")]
    [InlineData("honor")]
    public void TestBrandIconProvider_ReturnsValidPngForKnownProviders(string providerId)
    {
        string? b64 = BrandIconProvider.GetBrandIconBase64(providerId);
        Assert.NotNull(b64);
        Assert.NotEmpty(b64);

        byte[]? bytes = BrandIconProvider.GetBrandIconBytes(providerId);
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 8);
        Assert.True(bytes.Take(8).SequenceEqual(PngHeader));
    }

    [Fact]
    public void TestBrandIconProvider_ReturnsNullForUnknownProvider()
    {
        Assert.Null(BrandIconProvider.GetBrandIconBase64("unknown_channel_xyz"));
        Assert.Null(BrandIconProvider.GetBrandIconBytes(""));
        Assert.Null(BrandIconProvider.GetBrandIconBytes(null));
    }

    [Fact]
    public void TestGmRequestHost_AllowsAllUnifiedLoginDomains()
    {
        string[] requiredDomains =
        [
            "openmobile.qq.com",
            "ssl.ptlogin2.qq.com",
            "passport.bilibili.com",
            "api.steampowered.com",
            "steamcommunity.com",
            "id.heytapmobi.com",
            "account.xiaomi.com",
            "passport.vivo.com.cn",
            "oauth-login.cloud.huawei.com",
            "oauth-login.cloud.honor.com",
            "web.sanguosha.com",
            "passport.dobest.cn"
        ];

        foreach (var domain in requiredDomains)
        {
            Assert.True(GmRequestHost.HostAllowed(domain, Array.Empty<string>()), $"Domain {domain} should be allowed by GmRequestHost default whitelist.");
        }

        Assert.False(GmRequestHost.HostAllowed("malicious-phishing.com", Array.Empty<string>()));
    }

    [Fact]
    public void TestScriptInjector_BootstrapContainsGmXmlHttpRequestWithCookieAndRedirect()
    {
        var injector = new ScriptInjector(AppDomain.CurrentDomain.BaseDirectory, null, null, true);
        string bootstrap = injector.BuildBootstrapScript(1, "login-entry", Array.Empty<PluginMeta>(), "bilibili");
        Assert.Contains("cookie: details.cookie", bootstrap);
        Assert.Contains("redirect: details.redirect", bootstrap);
        Assert.Contains("anonymous: Boolean(details.anonymous)", bootstrap);
        Assert.Contains("__JND_PENDING_LOGIN_PROVIDER", bootstrap);
        Assert.Contains("connectUnifiedLoginBridge", bootstrap);
    }
}
