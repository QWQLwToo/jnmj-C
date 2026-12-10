using System;
using System.IO;

namespace Jinnangdai.Core.Services;

/// <summary>
/// Builds a URL for the public GH-Proxy release download gateway. The gateway is
/// used only for this application's public release assets, never for API metadata,
/// private repositories, Steam traffic, or arbitrary GitHub URLs.
/// </summary>
public static class PublicGithubReleaseMirror
{
    public const string Host = "gh-proxy.org";
    private const string Owner = GitHubUpdateService.DefaultOwner;
    private const string Repository = GitHubUpdateService.DefaultRepo;

    public static bool TryCreate(Uri officialReleaseAsset, out Uri mirrorUri)
    {
        mirrorUri = null!;
        if (!GitHubUpdateService.IsDownloadUri(officialReleaseAsset) ||
            !officialReleaseAsset.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            !officialReleaseAsset.Query.Equals(string.Empty, StringComparison.Ordinal) ||
            !officialReleaseAsset.Fragment.Equals(string.Empty, StringComparison.Ordinal)) return false;

        string[] segments = officialReleaseAsset.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 6 || !segments[0].Equals(Owner, StringComparison.OrdinalIgnoreCase) ||
            !segments[1].Equals(Repository, StringComparison.OrdinalIgnoreCase) ||
            !segments[2].Equals("releases", StringComparison.OrdinalIgnoreCase) ||
            !segments[3].Equals("download", StringComparison.OrdinalIgnoreCase) ||
            Array.Exists(segments, string.IsNullOrWhiteSpace)) return false;

        mirrorUri = new Uri($"https://{Host}/{officialReleaseAsset.AbsoluteUri}", UriKind.Absolute);
        return true;
    }

    public static bool IsGatewayUri(Uri uri)
    {
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || uri.Port != 443 ||
            !uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;

        string path = Uri.UnescapeDataString(uri.AbsolutePath);
        const string prefix = "/https://";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(path[1..], UriKind.Absolute, out var upstream)) return false;
        return TryCreate(upstream, out _);
    }
}
