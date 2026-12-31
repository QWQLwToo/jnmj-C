using System.Net.Http;
using System.Web.Script.Serialization;
using Jinnangdai.Common;
using Jinnangdai.Core.Models;

namespace Jinnangdai.Win7;

internal static class Win7Updates
{
    private const string Repository = "Clarrycy/jinnangmiaoji";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024 };

    internal static async Task<(AppVersion Version, Uri Download)?> CheckAsync()
    {
        var current = AppVersion.Parse(ClientVersionInfo.RawVersion);
        (AppVersion Version, Uri Download)? latest = null;
        var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        for (int page = 1; page <= 5; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases?per_page=30&page={page}");
            request.Headers.UserAgent.ParseAdd($"Jinnangdai-Win7/{ClientVersionInfo.RawVersion}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Client.SendAsync(request).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var releases = json.Deserialize<Release[]>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            foreach (var release in releases)
            {
                if (release.draft || !AppVersion.TryParse(release.tag_name, out var version) || !current.CanUpdateTo(version) ||
                    release.prerelease != version.IsPreRelease || latest is { } found && version <= found.Version) continue;
                string name = $"Jinnangdai_Win7_Setup_{version}.exe";
                string expected = $"https://github.com/{Repository}/releases/download/{Uri.EscapeDataString(release.tag_name!)}/{name}";
                if (release.assets?.Any(asset => asset.name == name && asset.size > 0 && asset.browser_download_url == expected) == true)
                    latest = (version, new Uri(expected));
            }
            if (releases.Length < 30) break;
        }
        return latest;
    }

    public sealed class Release
    {
        public string? tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public Asset[]? assets { get; set; }
    }

    public sealed class Asset
    {
        public string? name { get; set; }
        public string? browser_download_url { get; set; }
        public long size { get; set; }
    }
}
