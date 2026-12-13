using System;
using System.IO;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class GmAndPluginTests
{
    [Fact]
    public void TestGmRequestHostAllowed()
    {
        Assert.True(GmRequestHost.HostAllowed("openmobile.qq.com", new[] { "qq.com" }));
        Assert.True(GmRequestHost.HostAllowed("qq.com", new[] { "qq.com" }));
        Assert.False(GmRequestHost.HostAllowed("evilqq.com", new[] { "qq.com" }));
        Assert.True(GmRequestHost.HostAllowed("web.sanguosha.com", Array.Empty<string>()));
        Assert.False(GmRequestHost.HostAllowed("example.com", Array.Empty<string>()));
    }

    [Fact]
    public void TestPluginStoreParseAndMatch()
    {
        string sampleScript = @"// ==UserScript==
// @name         斗地主助手
// @namespace    jnd
// @version      1.2.0
// @match        https://web.sanguosha.com/x/pc/*
// @include      https://*.4399iw2.com/yxxsgs/*
// @grant        GM_setValue
// @connect      sh-sgs.net
// @updateURL    https://example.com/ddz.meta.js
// ==/UserScript==
(function(){ window.__ddz = '1.2.0'; })();";

        var meta = PluginStore.ParseHeader(sampleScript);
        Assert.Equal("斗地主助手", meta.Name);
        Assert.Equal("1.2.0", meta.Version);
        Assert.True(meta.Gm);
        Assert.Equal("https://example.com/ddz.meta.js", meta.UpdateUrl);
        Assert.Contains("sh-sgs.net", meta.Connect);

        Assert.True(PluginStore.MatchesUrl(meta.Match, "https://web.sanguosha.com/x/pc/index.php?x=1"));
        Assert.True(PluginStore.MatchesUrl(meta.Match, "https://game.4399iw2.com/yxxsgs/index.php"));
        Assert.False(PluginStore.MatchesUrl(meta.Match, "https://web.sanguosha.com/login/x/index"));

        Assert.Equal("my-plugin", PluginStore.SlugOf(@"C:\Downloads\My Plugin.user.js"));
        Assert.Equal("ddz-assist", PluginStore.SlugOf("https://sh-sgs.net/ddz-assist.user.js?v=3"));
    }

    [Theory]
    [InlineData("document.cookie", "网页 Cookie")]
    [InlineData("window.sessionStorage.getItem('value')", "会话存储")]
    [InlineData("localStorage.getItem('access_token')", "凭据存储项")]
    [InlineData("document.querySelector('input[name=password]').value", "登录表单字段")]
    [InlineData("const profile = response.account;", "账号或凭据字段")]
    public void CredentialPreflightRejectsCommonStaticReads(string source, string expected) =>
        Assert.Equal(expected, CustomPluginCredentialPolicy.FindCredentialAccess(source));

    [Fact]
    public void CredentialPreflightIgnoresUserscriptMetadataAndOrdinaryGameCode()
    {
        string script = "// ==UserScript==\n// @name account helper\n// @description manage account settings\n// ==/UserScript==\nwindow.score = 1;";
        Assert.Null(CustomPluginCredentialPolicy.FindCredentialAccess(CustomPluginCredentialPolicy.ExecutableBody(script)));
        Assert.Null(CustomPluginCredentialPolicy.FindCredentialAccess("window.hand = 2; console.log('account settings');"));
    }
}
