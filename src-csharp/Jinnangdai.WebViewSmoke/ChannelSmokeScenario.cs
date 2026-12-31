using Jinnangdai.Core.Entries;

// Isolated documents use the same origin/path contracts as the five active
// channels. Requests are served locally; these URLs never reach the network.
internal sealed record ChannelSmokeScenario(string Id, Uri Portal, Uri Game)
{
    internal static ChannelSmokeScenario Resolve(string[] args)
    {
        string? channel = args.FirstOrDefault(x => x.StartsWith("--channel=", StringComparison.Ordinal))?[10..];
        string? portal = args.FirstOrDefault(x => x.StartsWith("--portal=", StringComparison.Ordinal))?[9..];
        var entry = channel != null ? EntriesManager.Entries.SingleOrDefault(e => e.Id == channel)
            : portal != null ? EntriesManager.Entries.SingleOrDefault(e => new Uri(e.EntryUrl).Host == portal)
            : EntriesManager.Entries.Single(e => e.Id == "guanfu");
        if (entry == null) throw new ArgumentException("Unsupported isolated channel fixture.");
        string game = entry.Id switch
        {
            "guanfu" => "https://web.sanguosha.com/10/pc/index.php",
            "4399" => "https://game.4399iw2.com/yxxsgs/pc/index.php",
            "qqgame" => "https://app1107877410.qqopenapp.com/pc/qqLobby_index.php",
            "baidu" => "https://wan.baidu.com/game?gameId=19793616",
            // Distinguish the local shell and game fixture at the same endpoint.
            "360" => "https://sgsszn.wan.360.cn/game_login.php?fixture=game",
            _ => throw new ArgumentException("Unsupported isolated channel fixture.")
        };
        var scenario = new ChannelSmokeScenario(entry.Id, new Uri(entry.EntryUrl), new Uri(game));
        if (!EntriesManager.MatchesAnyEntry(scenario.Game)) throw new InvalidOperationException("Fixture does not match the production game route.");
        return scenario;
    }
}
