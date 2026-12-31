using System.Text.Json;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private static (int Request, string? Provider, int Document) AuthPresentationIdentity(TabModel tab, string scope) =>
        scope == "web" && tab.ActiveWebUrlRequestId > 0 && tab.WebUrlGeneration == tab.LoginHandshakeGeneration
            ? (tab.ActiveWebUrlRequestId, tab.ActiveWebUrlProvider, tab.WebUrlGeneration)
            : scope == "login" && tab.ActiveWebUrlRequestId <= 0 && tab.LoginStartedFor == tab.LoginRequest
                ? (tab.LoginRequest, tab.LoginRequestProvider, tab.LoginHandshakeGeneration)
                : (0, null, tab.LoginHandshakeGeneration);

    private void AcceptHeroAuthSession(TabModel tab, JsonElement envelope)
    {
        if (!envelope.TryGetProperty("requestScope", out var scopeValue) || scopeValue.ValueKind != JsonValueKind.String) return;
        string? scope = scopeValue.GetString();
        if (scope is not ("web" or "login")) return;
        var identity = AuthPresentationIdentity(tab, scope);
        if (tab.AuthPresentation.TryAccept(envelope, tab.Slot, identity.Request, identity.Provider, identity.Document, scope)) QueueHeroTabs();
    }

    private static object? HeroAuthSession(TabModel? tab)
    {
        if (tab == null || tab.Closed || !IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source)) return null;
        string scope = tab.ActiveWebUrlRequestId > 0 ? "web" : "login";
        var identity = AuthPresentationIdentity(tab, scope);
        var session = tab.AuthPresentation.Current(identity.Request, identity.Provider, identity.Document, scope);
        // Explicitly project fields. Raw JSON, QR, tokens and page prose never
        // cross into the local presentation document.
        return session == null ? null : new { schemaVersion = session.SchemaVersion, generation = session.Generation,
            providerId = session.ProviderId, phase = session.Phase, stage = session.Stage,
            progress = session.Progress, canCancel = session.CanCancel, canRetry = session.CanRetry,
            errorCode = session.ErrorCode, message = session.Message };
    }
}
