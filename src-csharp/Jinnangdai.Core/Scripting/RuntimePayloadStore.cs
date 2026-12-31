using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jinnangdai.Core.Scripting;

// The same verified current/last-known-good contract used by Electron.
internal sealed class RuntimePayloadStore
{
    private const long MaximumRecordBytes = 150 * 1024 * 1024;
    private static readonly string[] RecordNames = ["current.json", "last-known-good.json"];
    private static readonly object Gate = new();
    private readonly string _directory;
    private readonly ComponentActivation _activation;
    internal bool IsRejected(string hash) { lock (Gate) return _activation.Rejected(hash); }
    internal bool Confirm(string hash, string version, bool success)
    {
        lock (Gate) return _activation.Complete(hash, version, success);
    }
    private string? _fingerprint;
    private JsonElement? _snapshot;
    private string? _compatibleFingerprint;
    private JsonElement? _compatibleSnapshot;
    private string Fingerprint()
    {
        try
        {
            return string.Join("|", RecordNames.Select(name =>
            {
                var file = new FileInfo(Path.Combine(_directory, name));
                return file.Exists ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}" : "missing";
            }));
        }
        catch { return "missing|missing"; }
    }
    public RuntimePayloadStore(string? directory = null)
    {
        string dataRoot = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
        _directory = directory ?? Path.Combine(dataRoot, ".tmp", "runtime-cache");
        _activation = new(_directory);
        if (directory == null) MigrateLegacyCache(Path.Combine(dataRoot, "runtime-cache"));
    }

    internal RuntimePayloadStore(string directory, string legacyDirectory)
    {
        _directory = directory;
        _activation = new(_directory);
        MigrateLegacyCache(legacyDirectory);
    }

    private void MigrateLegacyCache(string legacyDirectory)
    {
        if (!Directory.Exists(legacyDirectory)) return;
        lock (Gate)
        foreach (string name in RecordNames)
        {
            try
            {
                string source = Path.Combine(legacyDirectory, name);
                string target = Path.Combine(_directory, name);
                if (File.Exists(target)) continue;
                using var stream = File.OpenRead(source);
                if (stream.Length > MaximumRecordBytes) continue;
                using var document = JsonDocument.Parse(stream);
                if (!Verify(document.RootElement)) continue;
                Directory.CreateDirectory(_directory);
                AtomicWrite(name, document.RootElement, overwrite: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
    }

    internal static bool IsNewer(string candidate, string current)
    {
        var pattern = @"^v?(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?$";
        var a = Regex.Match(candidate, pattern); var b = Regex.Match(current, pattern);
        if (!a.Success || !b.Success) return false;
        for (int i = 1; i <= 3; i++)
        {
            if (!long.TryParse(a.Groups[i].Value, out var x) || !long.TryParse(b.Groups[i].Value, out var y)) return false;
            if (x != y) return x > y;
        }
        if (!long.TryParse(a.Groups[4].Success ? a.Groups[4].Value : "0", out var revisionA) ||
            !long.TryParse(b.Groups[4].Success ? b.Groups[4].Value : "0", out var revisionB)) return false;
        if (revisionA != revisionB) return revisionA > revisionB;
        if (a.Groups[5].Value == b.Groups[5].Value) return false;
        if (a.Groups[5].Value.Length == 0) return true;
        if (b.Groups[5].Value.Length == 0) return false;
        var left = a.Groups[5].Value.Split('.'); var right = b.Groups[5].Value.Split('.');
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            bool numericLeft = ulong.TryParse(left[i], out ulong x), numericRight = ulong.TryParse(right[i], out ulong y);
            int comparison = numericLeft && numericRight ? x.CompareTo(y) : numericLeft != numericRight ? (numericLeft ? -1 : 1) : StringComparer.Ordinal.Compare(left[i], right[i]);
            if (comparison != 0) return comparison > 0;
        }
        return left.Length > right.Length;
    }

    private static bool Verify(JsonElement record)
    {
        try
        {
            string code = record.GetProperty("code").GetString()!;
            string version = record.GetProperty("version").GetString()!;
            string hash = record.GetProperty("sha256").GetString()!;
            byte[] bytes = Encoding.UTF8.GetBytes(code);
            return record.GetProperty("schema").GetInt32() == 1 &&
                Regex.IsMatch(version, @"^\d+\.\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?$") &&
                bytes.Length is > 0 and <= 24 * 1024 * 1024 &&
                bytes.Length == record.GetProperty("bytes").GetInt32() &&
                Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public JsonElement? Load(Func<JsonElement, bool>? accept = null)
    {
        lock (Gate)
        {
            string fingerprint = Fingerprint() + _activation.Fingerprint;
            if (accept == null && _fingerprint == fingerprint) return _snapshot;
            if (accept != null && _compatibleFingerprint == fingerprint) return _compatibleSnapshot;
            JsonElement? selected = null;
            foreach (string name in RecordNames)
            {
                try
                {
                    string path = Path.Combine(_directory, name);
                    using var stream = File.OpenRead(path);
                    if (stream.Length > MaximumRecordBytes) continue;
                    using var doc = JsonDocument.Parse(stream);
                    var record = doc.RootElement;
                    if (Verify(record) && HasValidMinimumMetadata(record) &&
                        !_activation.Rejected(record.GetProperty("sha256").GetString()!) && (accept == null || accept(record)) &&
                        (selected == null || IsNewer(record.GetProperty("version").GetString()!, selected.Value.GetProperty("version").GetString()!)))
                        selected = record.Clone();
                }
                catch { /* An invalid cache falls back to the other record or bundled seed. */ }
            }
            if (accept == null) { _snapshot = selected; _fingerprint = fingerprint; }
            else { _compatibleSnapshot = selected; _compatibleFingerprint = fingerprint; }
            return selected;
        }
    }

    private static bool HasValidMinimumMetadata(JsonElement record)
    {
        if (!record.TryGetProperty("minimum", out var minimum) || minimum.ValueKind != JsonValueKind.Object ||
            !minimum.TryGetProperty("shell", out var shell) || shell.ValueKind == JsonValueKind.Null) return true;
        if (shell.ValueKind != JsonValueKind.String) return false;
        string required = shell.GetString() ?? "";
        return required.Length == 0 || Regex.IsMatch(required, @"^\d+\.\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?$");
    }

    public void Commit(JsonElement record, bool stage = false)
    {
        if (!Verify(record)) throw new InvalidDataException("锦囊袋缓存未通过字节数或 SHA-256 校验");
        lock (Gate)
        {
            Directory.CreateDirectory(_directory);
            var previous = Load();
            if (previous != null && IsNewer(previous.Value.GetProperty("version").GetString()!, record.GetProperty("version").GetString()!)) return;
            if (previous != null && _activation.KnownGood(previous.Value.GetProperty("sha256").GetString()!))
                AtomicWrite("last-known-good.json", previous.Value);
            if (stage) _activation.Stage(record.GetProperty("sha256").GetString()!, record.GetProperty("version").GetString()!);
            AtomicWrite("current.json", record);
            _fingerprint = null;
            _compatibleFingerprint = null;
        }
    }

    private void AtomicWrite(string name, JsonElement record, bool overwrite = true)
    {
        string path = Path.Combine(_directory, name), temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var writer = new Utf8JsonWriter(stream);
                record.WriteTo(writer);
                writer.Flush();
                if (stream.Length > MaximumRecordBytes) throw new InvalidDataException("锦囊袋缓存记录超过大小上限");
            }
            File.Move(temporary, path, overwrite);
        }
        finally { try { File.Delete(temporary); } catch { } }
    }
}
