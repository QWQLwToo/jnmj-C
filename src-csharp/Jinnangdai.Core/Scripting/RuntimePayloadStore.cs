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
    private static readonly object Gate = new();
    private readonly string _directory;
    private string? _fingerprint;
    private JsonElement? _snapshot;
    private string? _compatibleFingerprint;
    private JsonElement? _compatibleSnapshot;
    private string Fingerprint()
    {
        try { return string.Join("|", Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories).Order().Select(path => { var f = new FileInfo(path); return $"{path}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"; })); }
        catch { return "missing"; }
    }
    public RuntimePayloadStore(string? directory = null) => _directory = directory ?? Path.Combine(
        Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "runtime-cache");

    internal static bool IsNewer(string candidate, string current)
    {
        var pattern = @"^v?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?$";
        var a = Regex.Match(candidate, pattern); var b = Regex.Match(current, pattern);
        if (!a.Success || !b.Success) return false;
        for (int i = 1; i <= 3; i++)
        {
            if (!long.TryParse(a.Groups[i].Value, out var x) || !long.TryParse(b.Groups[i].Value, out var y)) return false;
            if (x != y) return x > y;
        }
        if (a.Groups[4].Value == b.Groups[4].Value) return false;
        if (a.Groups[4].Value.Length == 0) return true;
        if (b.Groups[4].Value.Length == 0) return false;
        var left = a.Groups[4].Value.Split('.'); var right = b.Groups[4].Value.Split('.');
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
                Regex.IsMatch(version, @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$") &&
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
            string fingerprint = Fingerprint();
            if (accept == null && _fingerprint == fingerprint) return _snapshot;
            if (accept != null && _compatibleFingerprint == fingerprint) return _compatibleSnapshot;
            JsonElement? selected = null;
            foreach (string name in new[] { "current.json", "last-known-good.json" })
            {
                try
                {
                    string path = Path.Combine(_directory, name);
                    if (new FileInfo(path).Length > 150 * 1024 * 1024) continue;
                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    var record = doc.RootElement;
                    if (Verify(record) && (accept == null || accept(record)) &&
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

    public void Commit(JsonElement record)
    {
        if (!Verify(record)) throw new InvalidDataException("锦囊袋缓存未通过字节数或 SHA-256 校验");
        lock (Gate)
        {
            Directory.CreateDirectory(_directory);
            var previous = Load();
            if (previous != null && IsNewer(previous.Value.GetProperty("version").GetString()!, record.GetProperty("version").GetString()!)) return;
            if (previous != null) AtomicWrite("last-known-good.json", previous.Value.GetRawText());
            AtomicWrite("current.json", record.GetRawText());
            _fingerprint = null;
            _compatibleFingerprint = null;
        }
    }

    private void AtomicWrite(string name, string contents)
    {
        string path = Path.Combine(_directory, name), temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, contents, new UTF8Encoding(false)); File.Move(temporary, path, true); }
        finally { try { File.Delete(temporary); } catch { } }
    }
}
