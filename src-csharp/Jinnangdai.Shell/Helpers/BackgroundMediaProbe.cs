using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Caching;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Jinnangdai.Shell.Helpers;

internal static class BackgroundMediaProbe
{
    internal static async Task<BackgroundMediaInfo> ProbeAsync(string input, string directory, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        var file = await StorageFile.GetFileFromPathAsync(input).AsTask(token);
        bool video = BackgroundMediaStore.ContentType(Path.GetExtension(input))!.StartsWith("video/", StringComparison.Ordinal);
        if (video)
        {
            var clip = await MediaClip.CreateFromFileAsync(file).AsTask(token);
            var properties = clip.GetVideoEncodingProperties();
            if (properties.Width == 0 || properties.Height == 0 || clip.OriginalDuration <= TimeSpan.Zero)
                throw new InvalidDataException("无法读取视频画面，请使用可解码的 MP4 或 WebM 文件。");
            var composition = new MediaComposition();
            composition.Clips.Add(clip);
            try
            {
                using var thumbnail = await composition.GetThumbnailAsync(TimeSpan.Zero, 640, 360, VideoFramePrecision.NearestFrame).AsTask(token);
                await WriteImageAsync(thumbnail, Path.Combine(directory, "poster.png"), 640, 360, token);
            }
            finally { composition.Clips.Clear(); }
            return new("video", BackgroundMediaStore.ContentType(Path.GetExtension(input))!, properties.Width, properties.Height, clip.OriginalDuration.TotalSeconds);
        }
        using (var stream = await file.OpenReadAsync().AsTask(token))
            await WriteImageAsync(stream, Path.Combine(directory, "display.png"), 2560, 1440, token);
        var normalized = await StorageFile.GetFileFromPathAsync(Path.Combine(directory, "display.png")).AsTask(token);
        using var display = await normalized.OpenReadAsync().AsTask(token);
        var dimensions = await BitmapDecoder.CreateAsync(display).AsTask(token);
        display.Seek(0);
        await WriteImageAsync(display, Path.Combine(directory, "poster.png"), 640, 360, token);
        return new("image", "image/png", dimensions.OrientedPixelWidth, dimensions.OrientedPixelHeight);
    }

    private static async Task WriteImageAsync(IRandomAccessStream input, string outputPath, uint maximumWidth, uint maximumHeight, CancellationToken token)
    {
        var decoder = await BitmapDecoder.CreateAsync(input).AsTask(token);
        if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0 || (ulong)decoder.PixelWidth * decoder.PixelHeight > 100_000_000)
            throw new InvalidDataException("图片尺寸无效或超过一亿像素，请先缩小图片。");
        double scale = Math.Min(1, Math.Min((double)maximumWidth / decoder.OrientedPixelWidth, (double)maximumHeight / decoder.OrientedPixelHeight));
        uint width = Math.Max(1, (uint)(decoder.OrientedPixelWidth * scale)), height = Math.Max(1, (uint)(decoder.OrientedPixelHeight * scale));
        // EXIF orientation is applied by the decoder; dimensions supplied to its
        // scale transform are in the original (unoriented) coordinate system.
        bool rotated = decoder.OrientedPixelWidth != decoder.PixelWidth;
        var transform = new BitmapTransform { ScaledWidth = rotated ? height : width, ScaledHeight = rotated ? width : height, InterpolationMode = BitmapInterpolationMode.Fant };
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb).AsTask(token);
        token.ThrowIfCancellationRequested();
        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(outputPath)!).AsTask(token);
        var file = await folder.CreateFileAsync(Path.GetFileName(outputPath), CreationCollisionOption.ReplaceExisting).AsTask(token);
        using var output = await file.OpenAsync(FileAccessMode.ReadWrite).AsTask(token);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output).AsTask(token);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, width, height, 96, 96, pixels.DetachPixelData());
        await encoder.FlushAsync().AsTask(token);
    }
}
