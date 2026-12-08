using System.Globalization;

namespace Jinnangdai.Core.Caching;

public sealed record BackgroundMediaResponse(int Status, string Reason, string Headers, Stream? Content) : IDisposable
{
    public void Dispose() => Content?.Dispose();

    public static bool IsMediaUri(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == BackgroundMediaStore.Host;
    public static BackgroundMediaResponse Open(BackgroundMediaStore store, string address, string method, string? range,
        Func<string, bool> documentAuthorized, string? origin)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !IsMediaUri(address) || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return Error(403);
        string[] parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !BackgroundMediaStore.ValidId(parts[0]) || !documentAuthorized(parts[0]) ||
            !BackgroundMediaStore.ValidId(parts[1]) || parts[2] is not ("media" or "poster")) return Error(403);
        if (uri.AbsolutePath != $"/{parts[0]}/{parts[1]}/{parts[2]}") return Error(403);
        if (method is not ("GET" or "HEAD")) return Error(405);
        string cors = Uri.TryCreate(origin, UriKind.Absolute, out var allowed) && allowed.Scheme is "http" or "https" && string.IsNullOrEmpty(allowed.UserInfo)
            ? "\r\nAccess-Control-Allow-Origin: " + allowed.GetLeftPart(UriPartial.Authority) + "\r\nVary: Origin" : "";
        Stream? stream = null;
        try
        {
            var opened = store.Open(parts[1], parts[2] == "poster"); stream = opened.Stream;
            long start = 0, end = opened.Length - 1;
            bool partial = !string.IsNullOrEmpty(range);
            if (partial && !TryRange(range!, opened.Length, out start, out end))
            { stream.Dispose(); return new(416, "Range Not Satisfiable", $"Content-Range: bytes */{opened.Length}\r\nContent-Length: 0\r\nCache-Control: no-store" + cors, null); }
            long count = end - start + 1;
            string headers = $"Content-Type: {opened.ContentType}\r\nContent-Length: {count}\r\nAccept-Ranges: bytes\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff";
            if (partial) headers += $"\r\nContent-Range: bytes {start}-{end}/{opened.Length}";
            headers += cors;
            if (method == "HEAD") { stream.Dispose(); stream = null; }
            else { stream.Position = start; stream = new RangeStream(stream, start, count); }
            return new(partial ? 206 : 200, partial ? "Partial Content" : "OK", headers, stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { stream?.Dispose(); return Error(404); }
    }
    private static BackgroundMediaResponse Error(int status) => new(status, status switch { 403 => "Forbidden", 405 => "Method Not Allowed", _ => "Not Found" }, "Content-Length: 0\r\nCache-Control: no-store", null);
    public static bool TryRange(string value, long length, out long start, out long end)
    {
        start = 0; end = length - 1;
        if (length <= 0 || !value.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return false;
        string[] parts = value[6..].Split('-');
        if (parts.Length != 2 || parts.Any(p => p.Length > 19) || parts.All(p => p.Length == 0)) return false;
        bool Parse(string s, out long n) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        if (parts[0].Length == 0)
        {
            if (!Parse(parts[1], out long suffix) || suffix <= 0) return false;
            start = Math.Max(0, length - suffix); return true;
        }
        if (!Parse(parts[0], out start) || start >= length) return false;
        if (parts[1].Length != 0) { if (!Parse(parts[1], out end) || end < start) return false; end = Math.Min(end, length - 1); }
        return true;
    }
    private sealed class RangeStream(Stream inner, long start, long length) : Stream
    {
        private long _position;
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _position; set => Seek(value, SeekOrigin.Begin); }
        public override int Read(byte[] buffer, int offset, int count) { int n = inner.Read(buffer, offset, (int)Math.Min(count, length - _position)); _position += n; return n; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { int n = await inner.ReadAsync(buffer[..(int)Math.Min(buffer.Length, length - _position)], cancellationToken); _position += n; return n; }
        public override long Seek(long offset, SeekOrigin origin)
        {
            long next = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => checked(_position + offset), SeekOrigin.End => checked(length + offset), _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
            if (next < 0 || next > length) throw new IOException("超出媒体分段范围。");
            inner.Position = start + next; return _position = next;
        }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
