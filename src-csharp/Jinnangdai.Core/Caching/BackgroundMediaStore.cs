using System.Text.Json;
using System.Text.RegularExpressions;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Core.Caching;

public sealed record BackgroundMediaInfo(string Kind, string ContentType, uint Width, uint Height, double Duration = 0);
public sealed record BackgroundMediaAsset(string Id, string Name, string FileName, long Bytes, BackgroundMediaInfo Media);
public sealed record BackgroundRuntimeReport(string Document, string Page, string State, string Detail, string Purpose = "battle");
public sealed class BackgroundMediaImport(BackgroundMediaAsset asset, IDisposable lease) : IDisposable
{
    public BackgroundMediaAsset Asset { get; } = asset;
    public void Dispose() => lease.Dispose();
}

// Only owned, validated media enters this directory. Readers pin assets until their
// response stream closes; a new import never replaces a file underneath Chromium.
public sealed class BackgroundMediaStore
{
    public const long VideoLimit = 300_000_000;
    public const long ImageLimit = 50_000_000;
    public const string Host = "jnd-background.invalid";
    private readonly string _root;
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _pins = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BackgroundRuntimeReport> _reports = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string? Selected, string? Previous)> _retained = new(StringComparer.Ordinal);
    public event Action? StateChanged;
    public BackgroundMediaStore(string? root = null) => _root = Path.GetFullPath(root ?? Path.Combine(ClientLaunchContext.Current.DataRoot, "background-media"));
    public static bool ValidId(string id) => Regex.IsMatch(id, "^[a-f0-9]{32}$", RegexOptions.CultureInvariant);
    public static string? ContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".webp" => "image/webp",
        ".bmp" => "image/bmp", ".gif" => "image/gif", ".mp4" => "video/mp4", ".webm" => "video/webm", _ => null
    };
    public static void ValidateHeader(string extension, ReadOnlySpan<byte> data)
    {
        bool valid = extension.ToLowerInvariant() switch
        {
            ".png" => data.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            ".jpg" or ".jpeg" => data.StartsWith(new byte[] { 255, 216, 255 }),
            ".gif" => data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8),
            ".bmp" => data.StartsWith("BM"u8),
            ".webp" => data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8),
            ".mp4" => data.Length >= 12 && data[4..].StartsWith("ftyp"u8),
            ".webm" => data.StartsWith(new byte[] { 26, 69, 223, 163 }),
            _ => false
        };
        if (!valid) throw new InvalidDataException("文件内容与扩展名不符，或媒体文件已损坏。");
    }

    // The platform probe writes bounded image pixels to display.png and a static
    // preview to poster.png. Video bytes remain unchanged (no transcoder).
    public async Task<BackgroundMediaImport> ImportAsync(string source,
        Func<string, string, CancellationToken, Task<BackgroundMediaInfo>> probe, CancellationToken cancellation = default)
    {
        string extension = Path.GetExtension(source).ToLowerInvariant();
        string type = ContentType(extension) ?? throw new InvalidDataException("请选择 JPG、PNG、WebP、BMP、GIF、MP4 或 WebM 文件。");
        long limit = type.StartsWith("video/", StringComparison.Ordinal) ? VideoLimit : ImageLimit;
        string id = Guid.NewGuid().ToString("N"), staging = Path.Combine(_root, ".import-" + id);
        Directory.CreateDirectory(staging);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(staging, ".owner"), Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellation);
            DiagnosticLog.Write("background-import", $"开始导入 · type={type}; id={id}");
            string inputPath = Path.Combine(staging, "media" + extension);
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                if (input.Length <= 0 || input.Length > limit) throw new InvalidDataException(type.StartsWith("video/", StringComparison.Ordinal) ? "视频不得超过 300 MB（300,000,000 字节）。" : "图片不得超过 50 MB。");
                byte[] header = new byte[16];
                int read = await input.ReadAsync(header, cancellation);
                ValidateHeader(extension, header.AsSpan(0, read));
                input.Position = 0;
                await using var output = new FileStream(inputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
                byte[] buffer = new byte[65536]; long total = 0;
                while ((read = await input.ReadAsync(buffer, cancellation)) != 0)
                {
                    total += read;
                    if (total > limit) throw new InvalidDataException("文件在导入期间变大，已取消导入。");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellation);
                }
            }
            DiagnosticLog.Write("background-import", "文件复制完成，开始解码验证并生成封面 · id=" + id);
            var media = await probe(inputPath, staging, cancellation);
            cancellation.ThrowIfCancellationRequested();
            string fileName = media.Kind == "image" ? "display.png" : "media" + extension;
            if (media.Kind != (type.StartsWith("video/", StringComparison.Ordinal) ? "video" : "image") ||
                media.Width == 0 || media.Height == 0 || !double.IsFinite(media.Duration) || media.Duration < 0 ||
                media.Kind == "video" && media.Duration <= 0 ||
                media.Kind == "image" && (media.Width > 2560 || media.Height > 1440) ||
                media.ContentType != (media.Kind == "image" ? "image/png" : type) ||
                !File.Exists(Path.Combine(staging, fileName)) || !File.Exists(Path.Combine(staging, "poster.png")))
                throw new InvalidDataException("媒体验证未完成，原背景已保留。");
            if (media.Kind == "image") File.Delete(inputPath);
            var asset = new BackgroundMediaAsset(id, Path.GetFileName(source), fileName, new FileInfo(Path.Combine(staging, fileName)).Length, media);
            if (asset.Bytes <= 0 || asset.Bytes > (media.Kind == "video" ? VideoLimit : ImageLimit) ||
                new FileInfo(Path.Combine(staging, "poster.png")).Length is <= 0 or > 2_000_000)
                throw new InvalidDataException("媒体或封面超出允许大小。");
            await File.WriteAllTextAsync(Path.Combine(staging, "asset.json"), JsonSerializer.Serialize(asset), cancellation);
            cancellation.ThrowIfCancellationRequested();
            lock (_gate)
            {
                File.Delete(Path.Combine(staging, ".owner"));
                Directory.Move(staging, Path.Combine(_root, id));
                DiagnosticLog.Write("background-import", $"媒体及封面已保存 · {media.Width}×{media.Height}; bytes={asset.Bytes}; id={id}", level: DiagnosticLevel.Success);
                return new(asset, Pin(id));
            }
        }
        catch (OperationCanceledException) { DiagnosticLog.Write("background-import", "导入已取消 · id=" + id, level: DiagnosticLevel.Warning); throw; }
        catch (Exception ex) { DiagnosticLog.Write("background-import", "导入失败 · " + ex.Message, level: DiagnosticLevel.Error); throw; }
        finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    public BackgroundMediaAsset? Read(string? id)
    {
        if (id == null || !ValidId(id)) return null;
        lock (_gate)
        {
            string folder = Path.Combine(_root, id), manifest = Path.Combine(folder, "asset.json");
            if (!File.Exists(manifest)) return null;
            if (new FileInfo(manifest).Length > 8192) throw new InvalidDataException("背景记录过大。");
            var asset = JsonSerializer.Deserialize<BackgroundMediaAsset>(File.ReadAllText(manifest));
            if (asset == null || asset.Id != id || asset.Media == null || asset.Media.Width == 0 || asset.Media.Height == 0 ||
                asset.FileName is not ("display.png" or "media.mp4" or "media.webm") || asset.Bytes <= 0 ||
                asset.Bytes > (asset.Media.Kind == "video" ? VideoLimit : ImageLimit) ||
                asset.Media.ContentType != ContentType(Path.GetExtension(asset.FileName)) ||
                asset.Media.Kind != (asset.FileName == "display.png" ? "image" : "video") ||
                !double.IsFinite(asset.Media.Duration) || asset.Media.Duration < 0 ||
                asset.Media.Kind == "video" && asset.Media.Duration <= 0 ||
                asset.Media.Kind == "image" && (asset.Media.Width > 2560 || asset.Media.Height > 1440) ||
                !File.Exists(Path.Combine(folder, asset.FileName)) || new FileInfo(Path.Combine(folder, asset.FileName)).Length != asset.Bytes ||
                !File.Exists(Path.Combine(folder, "poster.png")) || new FileInfo(Path.Combine(folder, "poster.png")).Length is <= 0 or > 2_000_000)
                throw new InvalidDataException("背景资源缺失或记录无效，请重新导入。");
            return asset;
        }
    }
    public string PosterPath(string id) => Read(id) != null ? Path.Combine(_root, id, "poster.png") : throw new FileNotFoundException("背景封面不存在。");
    internal string BrowserSessionsPath => Path.Combine(_root, ".browser-sessions");
    internal string MediaPath(string id) => Read(id) is { } asset ? Path.Combine(_root, id, asset.FileName) : throw new FileNotFoundException("背景媒体不存在。");
    public IDisposable Pin(string id)
    {
        if (!ValidId(id)) throw new ArgumentException("背景资源标识无效。");
        lock (_gate) _pins[id] = _pins.GetValueOrDefault(id) + 1;
        return new PinLease(this, id);
    }
    private sealed class PinLease(BackgroundMediaStore owner, string id) : IDisposable
    {
        private int _closed;
        public void Dispose() { if (Interlocked.Exchange(ref _closed, 1) != 0) return; lock (owner._gate) { if (--owner._pins[id] == 0) owner._pins.Remove(id); } }
    }
    internal (Stream Stream, long Length, string ContentType) Open(string id, bool poster)
    {
        lock (_gate)
        {
            var asset = Read(id) ?? throw new FileNotFoundException("背景资源不存在。");
            var pin = Pin(id);
            try
            {
                var file = new FileStream(Path.Combine(_root, id, poster ? "poster.png" : asset.FileName), FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
                return (new PinnedStream(file, pin), file.Length, poster ? "image/png" : asset.Media.ContentType);
            }
            catch { pin.Dispose(); throw; }
        }
    }
    public void Retain(string? current, string? previous = null) => RetainFor("battle", current, previous);
    public void RetainFor(string purpose, string? current, string? previous = null)
    {
        lock (_gate)
        {
            var old = _retained.GetValueOrDefault(purpose);
            if (old.Selected == current) return;
            _retained[purpose] = (current, previous ?? old.Selected);
        }
    }
    public void Cleanup(IEnumerable<string?>? additionalRetained = null)
    {
        if (!Directory.Exists(_root)) return;
        var protectedAssets = additionalRetained?.Where(id => id != null).ToHashSet(StringComparer.Ordinal);
        var deletion = new List<string>();
        foreach (string path in Directory.EnumerateDirectories(_root))
        {
            string id = Path.GetFileName(path);
            if (!ValidId(id)) continue;
            lock (_gate)
            {
                // Rename under the lease lock, then delete large media outside
                // it. UI readers never wait for recursive disk deletion.
                if (protectedAssets?.Contains(id) == true || _retained.Values.Any(pair => id == pair.Selected || id == pair.Previous) || _pins.ContainsKey(id)) continue;
                string retired = Path.Combine(_root, ".delete-" + id + "-" + Guid.NewGuid().ToString("N"));
                try { Directory.Move(path, retired); deletion.Add(retired); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        foreach (string path in deletion.Concat(Directory.EnumerateDirectories(_root, ".delete-*" )).Distinct())
            try { Directory.Delete(path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    public BackgroundRuntimeReport[] Reports { get { lock (_gate) return _reports.Values.ToArray(); } }
    public void Report(string document, string page, string state, string detail, string purpose = "battle")
    {
        if (purpose is not ("battle" or "lobby")) return;
        lock (_gate)
        {
            string key = purpose + ":" + document;
            if (!_reports.ContainsKey(key) && _reports.Values.Count(report => report.Purpose == purpose) >= 256) return;
            var next = new BackgroundRuntimeReport(document, page, state[..Math.Min(80, state.Length)], detail[..Math.Min(200, detail.Length)], purpose);
            if (_reports.GetValueOrDefault(key) == next) return;
            _reports[key] = next;
        }
        StateChanged?.Invoke();
    }
    public void Forget(string document)
    {
        bool removed = false;
        lock (_gate) foreach (var key in _reports.Where(p => p.Value.Document == document).Select(p => p.Key).ToArray()) removed |= _reports.Remove(key);
        if (removed) StateChanged?.Invoke();
    }

    private sealed class PinnedStream(Stream inner, IDisposable pin) : Stream
    {
        private int _closed;
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing && Interlocked.Exchange(ref _closed, 1) == 0) { try { inner.Dispose(); } finally { pin.Dispose(); } } base.Dispose(disposing); }
    }
}
