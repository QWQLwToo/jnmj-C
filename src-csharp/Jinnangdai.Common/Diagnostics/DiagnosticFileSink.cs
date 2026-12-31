using System.Text;
using System.Threading.Channels;

namespace Jinnangdai.Common.Diagnostics;

internal sealed class DiagnosticFileSink
{
    private sealed record Entry(string Line, bool Fatal);
    private readonly Channel<Entry> _queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(512)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false
    });
    private readonly Task _worker;
    private long _dropped;
    private long _pendingDropped;
    private long _failed;

    internal DiagnosticFileSink() => _worker = Task.Run(DrainAsync);
    internal DiagnosticFileSink(Task worker) => _worker = worker ?? throw new ArgumentNullException(nameof(worker));
    internal long Dropped => Interlocked.Read(ref _dropped);
    internal long Failed => Interlocked.Read(ref _failed);

    internal bool TryWrite(string line, bool fatal)
    {
        if (_queue.Writer.TryWrite(new(line, fatal))) return true;
        Interlocked.Increment(ref _dropped);
        Interlocked.Increment(ref _pendingDropped);
        return false;
    }

    internal async Task CompleteAsync(TimeSpan? timeout = null)
    {
        _queue.Writer.TryComplete();
        try { await _worker.WaitAsync(timeout ?? TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (TimeoutException) { }
    }

    private async Task DrainAsync()
    {
        var batch = new List<Entry>(64);
        await foreach (var first in _queue.Reader.ReadAllAsync())
        {
            batch.Clear(); batch.Add(first);
            while (batch.Count < 64 && _queue.Reader.TryRead(out var next)) batch.Add(next);
            try
            {
                string directory = DiagnosticLog.DirectoryPath;
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "client.log");
                var info = new FileInfo(path);
                if (info.Exists && info.Length + batch.Sum(entry => (long)Encoding.UTF8.GetByteCount(entry.Line)) > 2 * 1024 * 1024)
                {
                    File.Delete(path + ".4");
                    for (int index = 3; index >= 1; index--)
                        if (File.Exists(path + "." + index)) File.Move(path + "." + index, path + "." + (index + 1), true);
                    if (File.Exists(path)) File.Move(path, path + ".1", true);
                }
                await using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite,
                    32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    foreach (var entry in batch) await writer.WriteAsync(entry.Line.AsMemory());
                    await writer.FlushAsync();
                    await stream.FlushAsync();
                }
                foreach (var fatal in batch.Where(entry => entry.Fatal))
                    await File.WriteAllTextAsync(Path.Combine(directory, "last-failure.txt"), fatal.Line, Encoding.UTF8);
            }
            catch { Interlocked.Add(ref _failed, batch.Count); /* Never block the UI writer. */ }
            long dropped = Interlocked.Exchange(ref _pendingDropped, 0);
            if (dropped > 0)
            {
                try
                {
                    string line = $"{DateTimeOffset.UtcNow:O} [diagnostics] [pid={Environment.ProcessId}] [Warning] async-log-dropped={dropped}{Environment.NewLine}";
                    await File.AppendAllTextAsync(Path.Combine(DiagnosticLog.DirectoryPath, "client.log"), line, Encoding.UTF8);
                }
                catch { }
            }
        }
    }
}
