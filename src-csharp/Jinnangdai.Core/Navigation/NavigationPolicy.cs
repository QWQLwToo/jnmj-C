using System;
using Jinnangdai.Core.Entries;

namespace Jinnangdai.Core.Navigation;

internal enum AppNavigationActionKind
{
    Minimize,
    ExitGame,
    DeleteCache,
    OpenUrls,
    LoadGame
}

internal sealed record AppNavigationAction(AppNavigationActionKind Kind, Uri? Target = null);

internal static class NavigationPolicy
{
    public static bool IsGameUrl(string entryId, Uri uri)
    {
        return EntriesManager.MatchesEntry(entryId, uri);
    }

    public static bool TryParseAppAction(string rawUrl, out AppNavigationAction? action)
    {
        action = null;
        if (string.IsNullOrWhiteSpace(rawUrl) ||
            !rawUrl.StartsWith("app://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string value = rawUrl[6..];
        int separator = value.IndexOf('|');
        string name = (separator >= 0 ? value[..separator] : value).Trim().ToLowerInvariant();
        string? targetText = separator >= 0 ? value[(separator + 1)..].Trim() : null;

        AppNavigationActionKind kind;
        switch (name)
        {
            case "minimize":
                kind = AppNavigationActionKind.Minimize;
                break;
            case "exitgame":
                kind = AppNavigationActionKind.ExitGame;
                break;
            case "delcache":
                kind = AppNavigationActionKind.DeleteCache;
                break;
            case "openurls":
                kind = AppNavigationActionKind.OpenUrls;
                break;
            default:
                if (name.StartsWith("loadgame:", StringComparison.OrdinalIgnoreCase))
                {
                    kind = AppNavigationActionKind.LoadGame;
                    break;
                }
                return false;
        }

        if (kind is AppNavigationActionKind.OpenUrls or AppNavigationActionKind.LoadGame)
        {
            if (string.IsNullOrWhiteSpace(targetText) ||
                !Uri.TryCreate(targetText, UriKind.Absolute, out var target) ||
                !IsSafeHttpUri(target))
            {
                return false;
            }

            action = new AppNavigationAction(kind, target);
            return true;
        }

        if (separator >= 0 && !string.IsNullOrWhiteSpace(targetText)) return false;
        action = new AppNavigationAction(kind);
        return true;
    }

    public static bool IsSafeHttpUri(Uri uri)
    {
        return uri.IsAbsoluteUri &&
            (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) &&
            !string.IsNullOrWhiteSpace(uri.Host);
    }
}
