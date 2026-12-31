using System.Text.Json;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Shell.Helpers;

// A projection gate, not a second login state machine. Call only for the current
// top-level trusted login document; the caller owns document/lifetime checks.
internal sealed class AuthSessionProjection
{
    private (string Scope, int Request, string Provider, int Document)? _identity;
    internal AuthSessionSnapshot? Snapshot { get; private set; }

    internal bool TryAccept(JsonElement envelope, int slot, int request, string? provider, int document, string scope = "login")
    {
        bool Number(string name, int expected) => envelope.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number == expected;
        if (request <= 0 || scope is not ("web" or "login") ||
            !envelope.TryGetProperty("requestScope", out var scopeValue) || scopeValue.ValueKind != JsonValueKind.String || scopeValue.GetString() != scope ||
            !AuthSessionSnapshot.IsProvider(provider) || !Number("slot", slot) ||
            !Number("requestId", request) || !Number("documentGeneration", document) ||
            !envelope.TryGetProperty("requestProvider", out var source) || source.ValueKind != JsonValueKind.String || source.GetString() != provider ||
            !envelope.TryGetProperty("session", out var value) || !AuthSessionSnapshot.TryParse(value, out var session) ||
            session!.ProviderId != provider) return false;
        var identity = (scope, request, provider!, document);
        if (_identity == identity && Snapshot is { } previous && session.Generation < previous.Generation) return false;
        _identity = identity;
        Snapshot = session;
        return true;
    }

    internal AuthSessionSnapshot? Current(int request, string? provider, int document, string scope = "login") =>
        request > 0 && _identity == (scope, request, provider ?? "", document) ? Snapshot : null;
}
