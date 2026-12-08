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
    {
        lock (_gate)
        {
            if (_closed) { input.Dispose(); throw new ObjectDisposedException(nameof(ResponseStreamRegistry)); }
            var stream = new LeaseStream(input, this); _streams.Add(stream); return stream;
        }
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
            int read = _input?.Read(buffer, offset, count) ?? 0;
            if (read == 0 && count > 0) Dispose();
            return read;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            var stream = _input;
            int read = stream == null ? 0 : await stream.ReadAsync(buffer, token);
            if (read == 0 && buffer.Length > 0) Dispose();
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin) => _input?.Seek(offset, origin) ?? 0;
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Interlocked.Exchange(ref _input, null)?.Dispose(); owner.Release(this); }
            base.Dispose(disposing);
        }
    }
}
