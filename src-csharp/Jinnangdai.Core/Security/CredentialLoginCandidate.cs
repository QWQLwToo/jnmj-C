using System.Security.Cryptography;
using System.Text.Json;

namespace Jinnangdai.Core.Security;

/// <summary>A short lived, encrypted submission. Only a new game document can verify it.</summary>
internal sealed class CredentialLoginCandidate : IDisposable
{
    private sealed record Payload(string Account, string? Password, JsonElement? Authorization);
    private byte[]? _encrypted;
    internal string Entry { get; }
    internal string? Provider { get; }
    internal long View { get; }
    internal long Flow { get; }
    internal long GameSequence { get; }
    internal DateTimeOffset ExpiresAt { get; }
    private CredentialLoginCandidate(string entry, string? provider, long view, long flow, long gameSequence, DateTimeOffset now, Payload payload)
    {
        Entry = entry; Provider = provider; View = view; Flow = flow; GameSequence = gameSequence; ExpiresAt = now.AddMinutes(10);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(payload);
        try { _encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    internal static CredentialLoginCandidate? Password(string entry, string? provider, long view, long flow, long gameSequence,
        DateTimeOffset now, string account, string password) => string.IsNullOrWhiteSpace(account) || account.Length > 256 ||
        string.IsNullOrEmpty(password) || password.Length > 4096 ? null : new(entry, provider, view, flow, gameSequence, now, new(account, password, null));
    internal static CredentialLoginCandidate? Authorization(string entry, string? provider, long view, long flow, long gameSequence,
        DateTimeOffset now, JsonElement session)
    {
        if (session.ValueKind != JsonValueKind.Object || session.GetRawText().Length > 65536 ||
            !session.TryGetProperty("provider", out var p) || p.ValueKind != JsonValueKind.String || p.GetString() != provider ||
            !session.TryGetProperty("account", out var a) || a.ValueKind is not (JsonValueKind.String or JsonValueKind.Number) ||
            string.IsNullOrWhiteSpace(a.ToString()) || a.ToString().Length > 256 || Entries.EntriesManager.GetProviderById(provider ?? "") == null) return null;
        return new(entry, provider, view, flow, gameSequence, now, new("authorization:" + provider + ":" + a, null, session));
    }
    internal bool CanVerify(string entry, string? provider, long view, long flow, long gameSequence,
        DateTimeOffset now, string nickname, string uid) =>
        _encrypted != null && now < ExpiresAt && Entry == entry && Provider == provider && View == view && Flow == flow &&
        gameSequence > GameSequence && !string.IsNullOrWhiteSpace(nickname) && !string.IsNullOrWhiteSpace(uid);
    internal bool TryVerify(CredentialStore store, string entry, string? provider, long view, long flow, long gameSequence,
        DateTimeOffset now, string nickname, string uid, out string? account)
    {
        account = null;
        if (!CanVerify(entry, provider, view, flow, gameSequence, now, nickname, uid)) return false;
        byte[] plain = ProtectedData.Unprotect(_encrypted!, null, DataProtectionScope.CurrentUser);
        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(plain)!;
            // A known account cannot silently acquire a different game's identity.
            var existing = store.ListSummaries(entry).FirstOrDefault(x => x.Account.Equals(payload.Account, StringComparison.OrdinalIgnoreCase));
            if (existing is { Uid.Length: > 0 } && existing.Uid != uid) return false;
            bool saved = payload.Authorization is { } authorization
                ? store.SetAuthorization(entry, authorization, nickname, uid, verified: true)
                : store.Set(entry, payload.Account, payload.Password!, nickname, uid, verified: true);
            account = payload.Account; Dispose(); return saved;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    public void Dispose()
    {
        if (_encrypted == null) return;
        CryptographicOperations.ZeroMemory(_encrypted); _encrypted = null;
    }
}
