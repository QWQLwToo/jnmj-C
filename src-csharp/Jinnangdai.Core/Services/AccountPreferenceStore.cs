using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Common.Storage;
using Jinnangdai.Core.Plugins;

namespace Jinnangdai.Core.Services;

public sealed class AccountPreferenceStore
{
    public sealed record Snapshot(long Revision, Dictionary<string, JsonElement> Values);
    private sealed record Field(JsonElement Value, long Revision, long ImportedAt);
    private sealed record State(long Revision, Dictionary<string, Field> Fields, Dictionary<int, Dictionary<string, JsonElement>> Originals);
    private readonly string _directory;
    private readonly object _gate = new();
    private readonly Dictionary<string, State> _pending = new();

    public AccountPreferenceStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(ClientLaunchContext.Current.DataRoot, "account-preferences");
    }

    public static string AccountKey(string channel, string uid)
    {
        if (string.IsNullOrWhiteSpace(channel) || string.IsNullOrWhiteSpace(uid) || uid.Length > 128 || uid == "0")
            throw new InvalidDataException("账号身份尚未确认");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(channel + "\0" + uid)));
    }

    private static readonly HashSet<string> DxcKeys = new(StringComparer.Ordinal)
    {
        "GENERAL_SWITCH", "CARD_BACK_SWITCH", "SEAT_UI_SWITCH", "SEAT_RENDER_MODE_SWITCH", "DUIJU_ENEMY_CHAR_SWITCH",
        "DUIJU_SELF_ELO_SWITCH", "DOWNLOAD_ANONYMOUS_SWITCH", "AUTO_RECEIVE_SWITCH", "AUTO_SIGN_SKIP_SWITCH",
        "STREAK_OVERLAY_SWITCH", "AUTO_INVITE_SWITCH", "AUTO_DRUM_SWITCH", "AUTO_WUJIANG_SWITCH", "AUTO_KANSHU_SWITCH",
        "AUTO_YUEKA_SWITCH", "SKIP_WINDOW_SWITCH", "SKIP_AD_SWITCH", "SKIP_JIESUAN_SWITCH", "PADDING"
    };

    private static bool Valid(string key, JsonElement value)
    {
        if (key.StartsWith("dxc/", StringComparison.Ordinal))
            return DxcKeys.Contains(key[4..]) && (key == "dxc/PADDING"
                ? value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int padding) && padding is >= 0 and <= 232
                : value.ValueKind is JsonValueKind.True or JsonValueKind.False);
        if (key.StartsWith("pin/", StringComparison.Ordinal))
            return MarketplaceInstallStore.ValidId(key[4..]) && value.ValueKind is JsonValueKind.True or JsonValueKind.False;
        if (!key.StartsWith("jnd/", StringComparison.Ordinal) || !Regex.IsMatch(key, @"^jnd/[a-zA-Z][a-zA-Z0-9_-]{0,79}$") ||
            Regex.IsMatch(key, "account|token|session|cookie|credential|pass|login|auth|identity|user|secret|owner|uid|record|history|progress", RegexOptions.IgnoreCase))
            return false;
        // Only scalar UI preferences from jnd:settings. Owner maps and game records stay in the browser profile.
        return value.ValueKind is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number ||
            value.ValueKind == JsonValueKind.String && Regex.IsMatch(value.GetString()!, @"^[a-zA-Z0-9_#.-]{0,48}$");
    }

    private static State Parse(string json)
    {
        var state = JsonSerializer.Deserialize<State>(json);
        if (state is null || state.Revision < 0 || state.Fields is null || state.Originals is null ||
            state.Fields.Any(pair => pair.Value is null || pair.Value.Revision > state.Revision || !Valid(pair.Key, pair.Value.Value)) ||
            state.Originals.Values.Any(values => values is null || values.Any(pair => !Valid(pair.Key, pair.Value))))
            throw new InvalidDataException("账号偏好文件无效");
        return state;
    }

    public Snapshot Merge(string account, int slot, long confirmedAt, long? baseRevision, Dictionary<string, JsonElement> changes)
    {
        if (!Regex.IsMatch(account, "^[0-9A-F]{64}$") || slot <= 0 || changes.Count > 512)
            throw new InvalidDataException("账号偏好请求无效");
        lock (_gate)
        {
            var file = new DurableJsonFile<State>(Path.Combine(_directory, account + ".json"), Parse);
            var state = file.Read(() => new(0, new(), new()));
            if (file.Health == StorageHealth.Blocked) throw new IOException(file.Error);
            bool retry = _pending.TryGetValue(account, out var pending);
            if (retry && pending!.Revision > state.Revision) state = pending;
            bool import = baseRevision == null;
            var values = changes.Where(p => Valid(p.Key, p.Value)).ToDictionary(p => p.Key, p => p.Value.Clone());
            bool firstImport = import && values.Count > 0 && state.Originals.TryAdd(slot, values);
            bool dirty = firstImport;
            foreach (var (key, value) in values)
            {
                if (import && !firstImport) break;
                if (state.Fields.TryGetValue(key, out var existing))
                {
                    if (import && (existing.ImportedAt == 0 || confirmedAt <= existing.ImportedAt)) continue;
                    if (!import && existing.Revision > baseRevision) continue;
                    if (!import && existing.Value.GetRawText() == value.GetRawText()) continue;
                }
                state.Fields[key] = new(value, state.Revision + 1, import ? Math.Max(1, confirmedAt) : 0);
                dirty = true;
            }
            if (dirty) state = state with { Revision = checked(state.Revision + 1) };
            if (dirty || retry)
            {
                _pending[account] = state;
                file.Write(state);
                _pending.Remove(account);
            }
            return new(state.Revision, state.Fields.ToDictionary(pair => pair.Key, pair => pair.Value.Value));
        }
    }
}
