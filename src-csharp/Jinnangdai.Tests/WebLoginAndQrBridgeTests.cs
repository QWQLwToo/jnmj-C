using System;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class WebLoginAndQrBridgeTests
{
    [Fact]
    public void TestWebLoginOAuthHelper_SteamCallback()
    {
        string validSteam = "https://10th-ly-login.sanguosha.com/steam/oauth/callback.html#access_token=test_token_12345&expires_in=86400&state=steam_state_999";
        var res = WebLoginOAuthHelper.CheckCallback("steam", validSteam);

        Assert.NotNull(res);
        Assert.Equal(validSteam, res.Href);
        Assert.Null(res.Code);

        string invalidSteam = "https://10th-ly-login.sanguosha.com/steam/oauth/callback.html";
        Assert.Null(WebLoginOAuthHelper.CheckCallback("steam", invalidSteam));
    }

    [Fact]
    public void TestWebLoginOAuthHelper_QqCallback()
    {
        string proxyUrl = "https://imgcache.qq.com/open/connect/widget/mobile/login/proxy.htm?code=123";
        var resProxy = WebLoginOAuthHelper.CheckCallback("qq", proxyUrl);
        Assert.NotNull(resProxy);
        Assert.Equal(proxyUrl, resProxy.Href);

        string authUrl = "auth://tauth.qq.com/?#access_token=xyz&openid=abc";
        var resAuth = WebLoginOAuthHelper.CheckCallback("qq", authUrl);
        Assert.NotNull(resAuth);
        Assert.Equal(authUrl, resAuth.Href);

        string fakeUrl = "https://evil.qq.com/proxy.htm";
        Assert.Null(WebLoginOAuthHelper.CheckCallback("qq", fakeUrl));
    }

    [Fact]
    public void TestWebLoginOAuthHelper_HuaweiAndHonorCallback()
    {
        string huaweiUrl = "com.huawei.apps.111830943:/oauth2redirect?code=huawei_oauth_code_888&state=hw_state";
        var resHw = WebLoginOAuthHelper.CheckCallback("huawei", huaweiUrl);
        Assert.NotNull(resHw);
        Assert.Equal(huaweiUrl, resHw.Href);

        string honorUrl = "hms://redirect_url?code=honor_oauth_code_777&state=hn_state";
        var resHn = WebLoginOAuthHelper.CheckCallback("honor", honorUrl);
        Assert.NotNull(resHn);
        Assert.Equal(honorUrl, resHn.Href);
    }

    [Fact]
    public void TestWebLoginOAuthHelper_XiaomiCallback()
    {
        string xiaomiUrl = "http://game.xiaomi.com/oauthcallback/mioauth?code=mi_code_555&state=mi_state";
        var res = WebLoginOAuthHelper.CheckCallback("xiaomi", xiaomiUrl);
        Assert.NotNull(res);
        Assert.Equal(xiaomiUrl, res.Href);

        string miNoCode = "http://game.xiaomi.com/oauthcallback/mioauth";
        Assert.Null(WebLoginOAuthHelper.CheckCallback("xiaomi", miNoCode));
    }

    [Fact]
    public void TestWebLoginOAuthHelper_OppoCallback()
    {
        string oppoUrl = "https://game-login.heytap.com/game-union-h5/h5/client-login/?code=oppo_secret_code_abc123_xyz";
        var res = WebLoginOAuthHelper.CheckCallback("oppo", oppoUrl);
        Assert.NotNull(res);
        Assert.Equal("oppo_secret_code_abc123_xyz", res.Code);

        string oppoHashUrl = "https://game-login.heytap.com/game-union-h5/h5/client-login/#/?code=oppo_hash_code_987654";
        var resHash = WebLoginOAuthHelper.CheckCallback("oppo", oppoHashUrl);
        Assert.NotNull(resHash);
        Assert.Equal("oppo_hash_code_987654", resHash.Code);
    }

    [Fact]
    public void TestWebLoginOAuthHelper_DimensionsAndTitles()
    {
        Assert.Equal(880, WebLoginOAuthHelper.GetWidth("huawei"));
        Assert.Equal(880, WebLoginOAuthHelper.GetWidth("honor"));
        Assert.Equal(460, WebLoginOAuthHelper.GetWidth("steam"));
        Assert.Equal(460, WebLoginOAuthHelper.GetWidth("xiaomi"));
        Assert.Equal(460, WebLoginOAuthHelper.GetWidth("oppo"));
        Assert.Equal(460, WebLoginOAuthHelper.GetWidth("vivo"));
        Assert.Equal(460, WebLoginOAuthHelper.GetWidth("qq"));

        Assert.Equal("Steam 账号登录", WebLoginOAuthHelper.GetTitle("steam"));
        Assert.Equal("OPPO 账号登录", WebLoginOAuthHelper.GetTitle("oppo"));
        Assert.Equal("vivo 账号登录", WebLoginOAuthHelper.GetTitle("vivo"));
        Assert.Equal("小米账号登录", WebLoginOAuthHelper.GetTitle("xiaomi"));
        Assert.Equal("QQ 账号登录", WebLoginOAuthHelper.GetTitle("qq"));
        Assert.Equal("华为账号登录", WebLoginOAuthHelper.GetTitle("huawei"));
        Assert.Equal("荣耀账号登录", WebLoginOAuthHelper.GetTitle("honor"));
    }

    [Fact]
    public void TestWebCallbackPayload_ToSerializableObject()
    {
        var vivoPayload = new WebCallbackPayload { SubOpenId = "v_sub_1", OpenToken = "v_token_2" };
        string jsonVivo = JsonSerializer.Serialize(vivoPayload.ToSerializableObject());
        Assert.Contains("\"subOpenId\":\"v_sub_1\"", jsonVivo);
        Assert.Contains("\"openToken\":\"v_token_2\"", jsonVivo);

        var oppoPayload = new WebCallbackPayload { Code = "code_12345" };
        string jsonOppo = JsonSerializer.Serialize(oppoPayload.ToSerializableObject());
        Assert.Contains("\"code\":\"code_12345\"", jsonOppo);

        var hrefPayload = new WebCallbackPayload { Href = "https://example.com/oauth" };
        string jsonHref = JsonSerializer.Serialize(hrefPayload.ToSerializableObject());
        Assert.Contains("\"href\":\"https://example.com/oauth\"", jsonHref);
    }

    [Fact]
    public void TestScriptInjector_ContainsQrPipelineAndBridgeReady()
    {
        var injector = new ScriptInjector(AppDomain.CurrentDomain.BaseDirectory, null, null, true);
        string script = injector.BuildBootstrapScript(1, "guanfu", Array.Empty<PluginMeta>(), "qq");

        Assert.Contains("__JND_LAST_QR_DATA_URL", script);
        Assert.Contains("jnd-login-bridge-ready", script);
        Assert.Contains("jnd-login-web-url", script);
        Assert.Contains("jnd-login-web-finish", script);
        Assert.Contains("type: 'jnd-login-state'", script);
        Assert.Contains("stage: cloned.stage || ''", script);
        Assert.Contains("bridge.subscribe(function(state)", script);
    }
}
