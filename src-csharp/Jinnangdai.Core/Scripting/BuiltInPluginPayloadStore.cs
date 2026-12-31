using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jinnangdai.Core.Scripting;

internal sealed record BuiltInPluginPayload(string Component, string Version, string Source, string Sha256, string Code);

internal sealed class BuiltInPluginPayloadStore
{
    private static readonly object Gate = new();
    private readonly string _directory;
    private readonly ComponentActivation _activation;
    internal bool IsRejected(string hash) { lock (Gate) return _activation.Rejected(hash); }
    internal bool Confirm(string hash, string version, bool success)
    {
        lock (Gate) return _activation.Complete(hash, version, success);
    }
    private string? _fingerprint;
    private BuiltInPluginPayload? _snapshot;
    private string Fingerprint()
    {
        try { return string.Join("|", Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories).Order().Select(path => { var f = new FileInfo(path); return $"{path}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"; })); }
        catch { return "missing"; }
    }

    public BuiltInPluginPayloadStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "builtin-plugins");
        _activation = new(Path.Combine(_directory, "daxiaochao"));
    }

    public BuiltInPluginPayload? LoadNewest(string component)
    {
        if (!IsSupportedComponent(component)) return null;
        lock (Gate)
        {
            string fingerprint = Fingerprint() + _activation.Fingerprint;
            if (_fingerprint == fingerprint) return _snapshot;
            BuiltInPluginPayload? selected = null;
            foreach (string pointer in new[] { "current.json", "last-known-good.json" })
            {
                try
                {
                    string manifestPath = Path.Combine(_directory, component, pointer);
                    using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath, Encoding.UTF8));
                    JsonElement root = manifest.RootElement;
                    if (root.GetProperty("schema").GetInt32() != 1 ||
                        !root.GetProperty("component").GetString()!.Equals(component, StringComparison.Ordinal)) continue;
                    string version = root.GetProperty("version").GetString()!;
                    string source = root.GetProperty("source").GetString()!;
                    string sha256 = root.GetProperty("sha256").GetString()!;
                    string fileName = root.GetProperty("file").GetString()!;
                    int expectedBytes = root.GetProperty("bytes").GetInt32();
                    if (!IsValidVersion(version) || !IsAllowedSource(component, source) ||
                        Path.GetFileName(fileName) != fileName || !Regex.IsMatch(sha256, "^[0-9a-f]{64}$") ||
                        expectedBytes is <= 0 or > 24 * 1024 * 1024) continue;

                    string payloadPath = Path.Combine(_directory, component, fileName);
                    var info = new FileInfo(payloadPath);
                    if (!info.Exists || info.Length != expectedBytes) continue;
                    using var stream = File.OpenRead(payloadPath);
                    string actualHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                    if (!actualHash.Equals(sha256, StringComparison.Ordinal) || _activation.Rejected(sha256)) continue;
                    string code = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(payloadPath));
                    var candidate = new BuiltInPluginPayload(component, version, source, sha256, code);
                    if (selected == null || RuntimePayloadStore.IsNewer(candidate.Version, selected.Version)) selected = candidate;
                }
                catch { /* Invalid staged data falls back to the other pointer or bundled payload. */ }
            }
            _snapshot = selected;
            _fingerprint = fingerprint;
            return selected;
        }
    }

    public void Commit(string component, string version, string source, byte[] bytes, string? expectedSha256 = null, bool stage = false)
    {
        if (!IsSupportedComponent(component)) throw new InvalidDataException("不支持的内置插件");
        if (!IsValidVersion(version)) throw new InvalidDataException("插件版本格式无效");
        if (!IsAllowedSource(component, source)) throw new InvalidDataException("插件来源不受信任");
        if (bytes.Length is <= 0 or > 24 * 1024 * 1024) throw new InvalidDataException("插件文件长度无效");
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (expectedSha256 != null && !hash.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("插件 SHA-256 校验失败");

        lock (Gate)
        {
            var validPrevious = LoadNewest(component);
            if (validPrevious != null && RuntimePayloadStore.IsNewer(validPrevious.Version, version)) return;
            string folder = Path.Combine(_directory, component);
            Directory.CreateDirectory(folder);
            string fileName = $"{version}-{hash}.user.js";
            string payloadPath = Path.Combine(folder, fileName);
            if (!File.Exists(payloadPath)) AtomicWriteBytes(payloadPath, bytes);

            var previous = validPrevious == null ? null : new PayloadManifest(1, component, validPrevious.Version, validPrevious.Source,
                Encoding.UTF8.GetByteCount(validPrevious.Code), validPrevious.Sha256, $"{validPrevious.Version}-{validPrevious.Sha256}.user.js");
            if (previous != null && _activation.KnownGood(previous.Sha256))
                AtomicWriteText(Path.Combine(folder, "last-known-good.json"), JsonSerializer.Serialize(previous, JsonOptions));
            if (stage) _activation.Stage(hash, version);
            _fingerprint = null;
            var manifest = new PayloadManifest(1, component, version, source, bytes.Length, hash, fileName);
            AtomicWriteText(Path.Combine(folder, "current.json"), JsonSerializer.Serialize(manifest, JsonOptions));

            try
            {
                string? fallback = ReadPointer(folder, "last-known-good.json")?.File;
                var retained = new[] { manifest.File, fallback }.Where(x => x != null).ToHashSet(StringComparer.Ordinal);
                foreach (string candidate in Directory.EnumerateFiles(folder, "*.user.js"))
                    if (!retained.Contains(Path.GetFileName(candidate))) File.Delete(candidate);
            }
            catch { /* Cleanup is best-effort; committed pointers remain authoritative. */ }
        }
    }

    internal static bool IsAllowedSource(string component, string source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (!component.Equals("daxiaochao", StringComparison.Ordinal)) return false;
        return (uri.Host.Equals("cdn.jsdelivr.net", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.Equals("fastly.jsdelivr.net", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.Equals("gcore.jsdelivr.net", StringComparison.OrdinalIgnoreCase)) &&
            uri.AbsolutePath.StartsWith("/gh/lkfun/lkfun.github.io@main/script/", StringComparison.Ordinal);
    }

    private PayloadManifest? ReadPointer(string folder, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, name), Encoding.UTF8));
            JsonElement root = doc.RootElement;
            if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("component").GetString() is not { } component ||
                !IsSupportedComponent(component) || root.GetProperty("file").GetString() is not { } file || Path.GetFileName(file) != file) return null;
            return new PayloadManifest(1, component, root.GetProperty("version").GetString()!, root.GetProperty("source").GetString()!,
                root.GetProperty("bytes").GetInt32(), root.GetProperty("sha256").GetString()!, file);
        }
        catch { return null; }
    }

    private static bool IsSupportedComponent(string component) => component.Equals("daxiaochao", StringComparison.Ordinal);
    private static bool IsValidVersion(string version) => Regex.IsMatch(version, @"^\d+\.\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?$");
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static void AtomicWriteBytes(string path, byte[] bytes)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, path); }
        finally { try { File.Delete(temporary); } catch { } }
    }

    private static void AtomicWriteText(string path, string text)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, text, new UTF8Encoding(false)); File.Move(temporary, path, true); }
        finally { try { File.Delete(temporary); } catch { } }
    }

    private sealed record PayloadManifest(int Schema, string Component, string Version, string Source, int Bytes, string Sha256, string File);
}
