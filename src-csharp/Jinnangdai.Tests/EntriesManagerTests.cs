using System;
using System.Linq;
using Jinnangdai.Core.Entries;
using Xunit;

namespace Jinnangdai.Tests;

public class EntriesManagerTests
{
    [Fact]
    public void TestEntriesDefinition()
    {
        var entries = EntriesManager.Entries;
        Assert.Equal(5, entries.Count);
        Assert.Equal(new[] { "guanfu", "4399", "qqgame", "baidu", "360" }, entries.Select(e => e.Id));
        Assert.Single(EntriesManager.RetiredEntries);
        Assert.Equal("7k7k", EntriesManager.RetiredEntries[0].Id);

        var guanfu = EntriesManager.GetEntryById("guanfu");
        Assert.NotNull(guanfu);
        Assert.True(guanfu.Verified);

        var baidu = EntriesManager.GetEntryById("baidu");
        Assert.NotNull(baidu);
        Assert.False(baidu.Verified);

        var k7k = EntriesManager.GetEntryById("7k7k");
        Assert.NotNull(k7k);
    }

    [Fact]
    public void TestProvidersDefinition()
    {
        var providers = EntriesManager.Providers;
        Assert.Equal(9, providers.Count);
        Assert.Equal(new[] { "qq", "wx", "bilibili", "steam", "oppo", "xiaomi", "vivo", "huawei", "honor" },
            providers.Select(p => p.Id));

        var bili = EntriesManager.GetProviderById("bilibili");
        Assert.NotNull(bili);
        Assert.Equal("bilibili 扫码登录", bili.Label);
        Assert.Equal("哔哩哔哩", bili.ChipLabel);
    }

    [Fact]
    public void TestUrlMatching()
    {
        Assert.True(EntriesManager.MatchesEntry("guanfu", new Uri("https://web.sanguosha.com/10/pc/index.php")));
        Assert.True(EntriesManager.MatchesEntry("4399", new Uri("https://game.4399iw2.com/yxxsgs/pc/index.php")));
        Assert.True(EntriesManager.MatchesEntry("qqgame", new Uri("https://example.qqopenapp.com/pc/qqLobby_index.php")));
        Assert.True(EntriesManager.MatchesEntry("7k7k", new Uri("https://play.7k7k.com/index.html")));
        Assert.True(EntriesManager.MatchesEntry("baidu", new Uri("https://wan.baidu.com/game?gameId=19793616")));
        Assert.True(EntriesManager.MatchesEntry("360", new Uri("https://sgsszn.wan.360.cn/game_login.php")));

        Assert.False(EntriesManager.MatchesEntry("guanfu", new Uri("https://other.com/game")));
    }
}
