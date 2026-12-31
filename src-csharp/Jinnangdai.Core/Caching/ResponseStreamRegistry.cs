namespace Jinnangdai.Core.Caching;

// WebView2 consumes responses after WebResourceRequested returns. Keep their
// streams alive until EOF, navigation, or tab closure, with one explicit owner.
public sealed class ResponseStreamRegistry : IDisposable
{
    private readonly object _gate = new();
    private readonly HashSet<LeaseStream> _streams = new();
    private bool _closed;
    internal int Count { get { lock (_gate) return _streams.Count; } }

    public Stream Track(Stream input)
        => TryTrack(input, int.MaxValue) ?? throw new ObjectDisposedException(nameof(ResponseStreamRegistry));

    public Stream? TryTrack(Stream input, int maximumOpenStreams)
    {
        lock (_gate)
        {
            if (!_closed && _streams.Count < maximumOpenStreams)
            {
                var stream = new LeaseStream(input, this); _streams.Add(stream); return stream;
            }
        }
        input.Dispose();
        return null;
    }
    public void Clear()
    {
        lock (_gate) foreach (var stream in _streams.ToArray()) stream.Dispose();
    }
    public void Dispose() { lock (_gate) { _closed = true; Clear(); } }
    private void Release(LeaseStream stream) { lock (_gate) _streams.Remove(stream); }

    private sealed class LeaseStream(Stream input, ResponseStreamRegistry owner) : Stream
    {
        private Stream? _input = input;
        public override bool CanRead => _input?.CanRead == true;
        public override bool CanSeek => _input?.CanSeek == true;
        public override bool CanWrite => false;
        public override long Length => _input?.Length ?? 0;
        public override long Position { get => _input?.Position ?? 0; set { if (_input != null) _input.Position = value; } }
        public override int Read(byte[] buffer, int offset, int count)
        {
            try
            {
                int read = _input?.Read(buffer, offset, count) ?? 0;
                if (read == 0 && count > 0) Dispose();
                return read;
            }
            catch { Dispose(); throw; }
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            try
            {
                var stream = _input;
                int read = stream == null ? 0 : await stream.ReadAsync(buffer, token).ConfigureAwait(false);
                if (read == 0 && buffer.Length > 0) Dispose();
                return read;
            }
            catch { Dispose(); throw; }
        }
        public override long Seek(long offset, SeekOrigin origin) => _input?.Seek(offset, origin) ?? 0;
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { Interlocked.Exchange(ref _input, null)?.Dispose(); }
                finally { owner.Release(this); }
            }
            base.Dispose(disposing);
        }
    }
}
