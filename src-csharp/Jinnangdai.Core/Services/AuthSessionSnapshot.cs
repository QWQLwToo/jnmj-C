using System.Text.Json;

namespace Jinnangdai.Core.Services;

// Safe projection only. Authorization/profile/QR data never belongs in this DTO.
public sealed record AuthSessionSnapshot(int SchemaVersion, long Generation, string? ProviderId,
    string Phase, string Stage, int? Progress, bool CanCancel, bool CanRetry, string? ErrorCode, string Message)
{
    public static bool IsProvider(string? value) => value is "qq" or "wx" or "steam" or "oppo" or "vivo" or "huawei" or "honor" or "xiaomi" or "bilibili";

    public static bool TryParse(JsonElement value, out AuthSessionSnapshot? snapshot)
    {
        snapshot = null;
        if (value.ValueKind != JsonValueKind.Object || value.GetRawText().Length > 2048) return false;
        string? Text(string key) => value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
        bool Flag(string key) => value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.True;
        if (!value.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version) || version != 1 ||
            !value.TryGetProperty("generation", out var generation) || generation.ValueKind != JsonValueKind.Number || !generation.TryGetInt64(out long number) || number < 0) return false;
        string? provider = Text("providerId"), phase = Text("phase"), stage = Text("stage"), error = Text("errorCode");
        if (provider != null && !IsProvider(provider) || phase is not ("idle" or "working" or "ready" or "failed") ||
            stage == null || stage.Length > 64 || stage.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not '_' and not '-') ||
            error != null && (error.Length is < 1 or > 80 || error.Any(c => !char.IsAsciiLetterUpper(c) && !char.IsAsciiDigit(c) && c is not '_' and not '-'))) return false;
        // Never trust page-provided prose; UI receives a static phase summary.
        // The QR/web surface already owns its concrete loading and scan stage.
        // A generic working phase can mean preparation or waiting for a scan,
        // so never label it as an active login exchange.
        string message = phase switch { "ready" => "登录成功", "failed" => "登录未完成，请重试", _ => "" };
        snapshot = new(1, number, provider, phase, stage, null, Flag("canCancel"), Flag("canRetry"), error, message);
        return true;
    }
}
