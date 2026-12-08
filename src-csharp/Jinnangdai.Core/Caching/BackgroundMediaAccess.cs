namespace Jinnangdai.Core.Caching;

public static class BackgroundMediaAccess
{
    // The per-document nonce also works for image requests without an Origin
    // header. A supplied origin must belong to that very game document.
    public static bool AllowsOrigin(string source, string? origin) =>
        Uri.TryCreate(source, UriKind.Absolute, out var page) && page.Scheme is "http" or "https" && string.IsNullOrEmpty(page.UserInfo) &&
        (string.IsNullOrEmpty(origin) || Uri.TryCreate(origin, UriKind.Absolute, out var request) && string.IsNullOrEmpty(request.UserInfo) &&
            request.AbsolutePath == "/" && request.Query.Length == 0 && request.Fragment.Length == 0 &&
            string.Equals(page.GetLeftPart(UriPartial.Authority), request.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));
}
