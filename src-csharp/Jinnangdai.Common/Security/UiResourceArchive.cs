using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Jinnangdai.Common.Security;

/// <summary>Authenticated, individually encrypted UI assets. Nothing is extracted to disk.</summary>
public sealed class UiResourceArchive : IDisposable
{
    private sealed record Entry(string Path, int Length, int PackedLength, int Offset, string Hash);
    private const int MaximumAsset = 8 * 1024 * 1024;
    private readonly byte[] _archive, _key;
    private readonly Dictionary<string, Entry> _entries;
    private readonly Dictionary<string, byte[]> _cache = new(StringComparer.Ordinal);
    private readonly Queue<string> _lru = new();
    private readonly object _gate = new();
    private readonly int _start;
    private int _cacheBytes;
    private bool _disposed;
    public int CachedBytes { get { lock (_gate) return _cacheBytes; } }
    private static bool ValidPath(string path) => path == "index.html" ||
        System.Text.RegularExpressions.Regex.IsMatch(path, @"\Aassets/[A-Za-z0-9_-]+\.(js|css|woff2|png|svg)\z");
    public UiResourceArchive(byte[] archive)
    {
        _archive = archive;
        _key = EncryptionHelper.DeriveKey("Jinnangdai-UI-v1");
        try
        {
        if (archive.Length < 8 || archive.Length > 64 * 1024 * 1024) throw new InvalidDataException("界面资源长度无效。");
        int size = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(archive);
        if (size < 1 || size > 1024 * 1024 || size > archive.Length - 4) throw new InvalidDataException("界面资源清单无效。");
        byte[] manifest = EncryptionHelper.Decrypt(archive.AsSpan(4, size).ToArray(), _key);
        try
        {
            var entries = JsonSerializer.Deserialize<Entry[]>(manifest) ?? throw new InvalidDataException("界面资源清单为空。");
            _start = 4 + size;
            if (entries.Length is < 1 or > 512 || entries.Any(e => e == null || e.Path == null || e.Hash == null || !ValidPath(e.Path) || e.Length is < 1 or > MaximumAsset ||
                e.PackedLength is < 1 or > MaximumAsset || e.Offset < 0 || (long)_start + e.Offset + e.PackedLength > archive.Length || e.Hash.Length != 64))
                throw new InvalidDataException("界面资源清单校验失败。");
            if (entries.Select(e => e.Path).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
                entries.OrderBy(e => e.Offset).Zip(entries.OrderBy(e => e.Offset).Skip(1), (a, b) => (long)a.Offset + a.PackedLength > b.Offset).Any(overlap => overlap))
                throw new InvalidDataException("界面资源包含重复或重叠项目。");
            _entries = entries.ToDictionary(e => e.Path, StringComparer.Ordinal);
            if (!_entries.ContainsKey("index.html")) throw new InvalidDataException("界面入口缺失。");
        }
        finally { CryptographicOperations.ZeroMemory(manifest); }
        }
        catch { CryptographicOperations.ZeroMemory(_key); throw; }
    }
    public static void Pack(string directory, string output)
    {
        byte[] key = EncryptionHelper.DeriveKey("Jinnangdai-UI-v1");
        try
        {
            using var body = new MemoryStream();
            var entries = new List<Entry>();
            var files = new List<string>();
            var pending = new Stack<string>(); pending.Push(Path.GetFullPath(directory));
            while (pending.TryPop(out var folder))
            {
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("界面目录不能包含链接。");
                foreach (var path in Directory.EnumerateFileSystemEntries(folder))
                {
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("界面资源不能包含链接。");
                    if ((attributes & FileAttributes.Directory) != 0) pending.Push(path); else files.Add(path);
                }
            }
            if (files.Count is < 1 or > 512) throw new InvalidDataException("界面资源数量无效。");
            foreach (string file in files.Order())
            {
                string path = Path.GetRelativePath(directory, file).Replace('\\', '/');
                if (!ValidPath(path) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("禁止的界面资源：" + path);
                byte[] plain = File.ReadAllBytes(file);
                if (plain.Length is < 1 or > MaximumAsset) throw new InvalidDataException("界面资源过大。");
                using var compressed = new MemoryStream();
                using (var brotli = new BrotliStream(compressed, CompressionLevel.Optimal, true)) brotli.Write(plain);
                byte[] encrypted = EncryptionHelper.Encrypt(compressed.ToArray(), key);
                entries.Add(new(path, plain.Length, encrypted.Length, checked((int)body.Position), Convert.ToHexString(SHA256.HashData(plain))));
                body.Write(encrypted); CryptographicOperations.ZeroMemory(plain);
            }
            if (!entries.Any(e => e.Path == "index.html") || body.Length > 63 * 1024 * 1024) throw new InvalidDataException("界面入口缺失或资源过大。");
            byte[] manifest = EncryptionHelper.Encrypt(JsonSerializer.SerializeToUtf8Bytes(entries), key);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            using var target = File.Create(output);
            using var writer = new BinaryWriter(target);
            writer.Write(manifest.Length); writer.Write(manifest); body.Position = 0; body.CopyTo(target);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
    public bool TryRead(string path, out byte[] bytes)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            bytes = [];
            if (!ValidPath(path) || !_entries.TryGetValue(path, out var entry)) return false;
            if (_cache.TryGetValue(path, out bytes!)) return true;
            byte[] compressed = EncryptionHelper.Decrypt(_archive.AsSpan(_start + entry.Offset, entry.PackedLength).ToArray(), _key);
            try
            {
                using var input = new MemoryStream(compressed, false);
                using var brotli = new BrotliStream(input, CompressionMode.Decompress);
                bytes = new byte[entry.Length]; brotli.ReadExactly(bytes);
                if (brotli.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) != entry.Hash) throw new InvalidDataException("界面资源完整性校验失败。");
                while (_cacheBytes + bytes.Length > MaximumAsset && _lru.TryDequeue(out var oldest))
                    if (_cache.Remove(oldest, out var removed)) _cacheBytes -= removed.Length;
                _cache.Add(path, bytes); _lru.Enqueue(path); _cacheBytes += bytes.Length;
                return true;
            }
            finally { CryptographicOperations.ZeroMemory(compressed); }
        }
    }
    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; _cache.Clear(); _lru.Clear(); _cacheBytes = 0; CryptographicOperations.ZeroMemory(_key); }
    }
}
