using System;
using System.Text.Json;

namespace Jinnangdai.Core.Scripting;

internal static class LoginStatePolicy
{
    public static bool TryGetCurrent(JsonElement message, int slot, int requestId, int startedFor, string? provider, out JsonElement state)
    {
        state = default;
        if (message.ValueKind != JsonValueKind.Object || requestId <= 0 || startedFor != requestId || string.IsNullOrEmpty(provider)) return false;
        if (!message.TryGetProperty("slot", out var s) || !s.TryGetInt32(out var actualSlot) || actualSlot != slot ||
            !message.TryGetProperty("requestId", out var r) || !r.TryGetInt32(out var actualRequest) || actualRequest != requestId ||
            !message.TryGetProperty("requestProvider", out var p) || p.ValueKind != JsonValueKind.String ||
            !provider.Equals(p.GetString(), StringComparison.OrdinalIgnoreCase) ||
            !message.TryGetProperty("state", out state) || state.ValueKind != JsonValueKind.Object) return false;
        return !state.TryGetProperty("provider", out var stateProvider) || stateProvider.ValueKind == JsonValueKind.Null ||
            (stateProvider.ValueKind == JsonValueKind.String && (string.IsNullOrEmpty(stateProvider.GetString()) || provider.Equals(stateProvider.GetString(), StringComparison.OrdinalIgnoreCase)));
    }
}
