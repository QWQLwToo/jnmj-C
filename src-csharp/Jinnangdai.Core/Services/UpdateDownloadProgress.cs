namespace Jinnangdai.Core.Services;

public sealed record UpdateDownloadProgress(int Percent, long Bytes = 0, long? TotalBytes = null, double BytesPerSecond = 0)
{
    // Controlled fixtures can report percent against a 100-byte synthetic source.
    public static implicit operator UpdateDownloadProgress(int percent) => new(percent, Math.Max(0, percent), 100);
}
