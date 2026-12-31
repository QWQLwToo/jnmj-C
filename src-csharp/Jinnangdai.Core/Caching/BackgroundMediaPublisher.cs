using System.Runtime.InteropServices;

namespace Jinnangdai.Core.Caching;

public sealed class BackgroundMediaPublication(string mediaUrl, string posterUrl, Action release) : IDisposable
{
    private int _closed;
    public string MediaUrl { get; } = mediaUrl;
    public string PosterUrl { get; } = posterUrl;
    public void Dispose() { if (Interlocked.Exchange(ref _closed, 1) == 0) release(); }
}

// WebResourceRequested can miss subresources from nested cross-site documents.
// Map this controller's private directory before navigation instead. Only the
// validated media and poster are exposed; never map the store or user folder.
public sealed class BackgroundMediaPublisher : IDisposable, IAsyncDisposable
{
    private sealed class Entry(string folder, BackgroundMediaAsset asset, IDisposable pin)
    {
        internal readonly string Folder = folder;
        internal readonly BackgroundMediaAsset Asset = asset;
        internal readonly IDisposable Pin = pin;
        internal int References;
    }

    private readonly BackgroundMediaStore _store;
    private readonly bool _preferHardLinks;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _publicationGate = new(1, 1);
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly FileStream _active;
    private bool _closed;
    private Task _cleanup = Task.CompletedTask;
    public string Host { get; } = Guid.NewGuid().ToString("N") + ".jnd-background.invalid";
    public string Folder { get; }

    public BackgroundMediaPublisher(BackgroundMediaStore store) : this(store, true) { }
    internal BackgroundMediaPublisher(BackgroundMediaStore store, bool preferHardLinks)
    {
        _store = store;
        _preferHardLinks = preferHardLinks;
        Folder = Path.Combine(store.BrowserSessionsPath, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        _active = new FileStream(Path.Combine(Folder, ".active"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        _ = Task.Run(() => PruneAbandoned(store.BrowserSessionsPath));
    }

    public Task<BackgroundMediaPublication> PublishAsync(string document, string assetId, CancellationToken cancellation = default)
    {
        if (!BackgroundMediaStore.ValidId(document) || !BackgroundMediaStore.ValidId(assetId))
            throw new ArgumentException("背景文档或资源标识无效。");
        return Task.Run(async () =>
        {
            await _publicationGate.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                string key = document + "/" + assetId;
                lock (_sync)
                {
                    ObjectDisposedException.ThrowIf(_closed, this);
                    cancellation.ThrowIfCancellationRequested();
                    if (_entries.TryGetValue(key, out var existing)) return Lease(key, existing);
                }
                IDisposable? pin = _store.Pin(assetId);
                string staging = Path.Combine(Folder, ".prepare-" + Guid.NewGuid().ToString("N"));
                string destination = Path.Combine(Folder, document, assetId);
                try
                {
                    var asset = _store.Read(assetId) ?? throw new FileNotFoundException("背景资源不存在。");
                    Directory.CreateDirectory(staging);
                    await File.WriteAllTextAsync(Path.Combine(staging, ".owner"), Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellation).ConfigureAwait(false);
                    await LinkOrCopy(_store.MediaPath(assetId), Path.Combine(staging, asset.FileName), cancellation).ConfigureAwait(false);
                    await LinkOrCopy(_store.PosterPath(assetId), Path.Combine(staging, "poster.png"), cancellation).ConfigureAwait(false);
                    lock (_sync)
                    {
                        ObjectDisposedException.ThrowIf(_closed, this);
                        cancellation.ThrowIfCancellationRequested();
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        File.Delete(Path.Combine(staging, ".owner"));
                        Directory.Move(staging, destination);
                        var entry = new Entry(destination, asset, pin);
                        _entries.Add(key, entry);
                        pin = null;
                        return Lease(key, entry);
                    }
                }
                finally { DeleteOwnedDirectory(staging); pin?.Dispose(); }
            }
            finally { _publicationGate.Release(); }
        }, cancellation);
    }

    private BackgroundMediaPublication Lease(string key, Entry entry)
    {
        entry.References++;
        string prefix = $"https://{Host}/{key}/";
        return new(prefix + entry.Asset.FileName, prefix + "poster.png", () =>
        {
            lock (_sync)
            {
                if (!_entries.TryGetValue(key, out var current) || !ReferenceEquals(current, entry) || --entry.References != 0) return;
                _entries.Remove(key);
                // Revoke immediately without waiting for file deletion on the UI
                // thread. A stale URL must not be reused by another publication.
                string retired = Path.Combine(Folder, ".retired-" + Guid.NewGuid().ToString("N"));
                try { Directory.Move(entry.Folder, retired); }
                catch (IOException) { retired = entry.Folder; }
                catch (UnauthorizedAccessException) { retired = entry.Folder; }
                QueueCleanup(() => { DeleteOwnedDirectory(retired); entry.Pin.Dispose(); });
            }
        });
    }

    private async Task LinkOrCopy(string source, string target, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_preferHardLinks && OperatingSystem.IsWindows() && CreateHardLink(target, source, IntPtr.Zero)) return;
        // Non-NTFS volumes still work, using bounded asynchronous disk copying.
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
        await input.CopyToAsync(output, 65536, cancellation).ConfigureAwait(false);
    }

    private void QueueCleanup(Action action)
    {
        var next = Task.Run(action);
        _cleanup = _cleanup.IsCompleted ? next : Task.WhenAll(_cleanup, next);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_closed) return;
            _closed = true;
            var entries = _entries.Values.ToArray();
            _entries.Clear();
            // Wait for a pending copy before deleting its private workspace.
            var previous = _cleanup;
            _cleanup = Task.Run(async () =>
            {
                await _publicationGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await previous.ConfigureAwait(false);
                    _active.Dispose();
                    DeleteOwnedDirectory(Folder);
                    foreach (var entry in entries) entry.Pin.Dispose();
                }
                finally { _publicationGate.Release(); }
            });
        }
    }

    public async ValueTask DisposeAsync()
    {
        Dispose();
        Task cleanup;
        lock (_sync) cleanup = _cleanup;
        await cleanup.ConfigureAwait(false);
    }

    private static void DeleteOwnedDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void PruneAbandoned(string root)
    {
        try
        {
            foreach (string folder in Directory.EnumerateDirectories(root).Take(64))
            {
                if (!BackgroundMediaStore.ValidId(Path.GetFileName(folder)) || Directory.GetLastWriteTimeUtc(folder) > DateTime.UtcNow.AddDays(-1)) continue;
                try
                {
                    // A live controller keeps this handle exclusively open.
                    using (new FileStream(Path.Combine(folder, ".active"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    DeleteOwnedDirectory(folder);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);
}
