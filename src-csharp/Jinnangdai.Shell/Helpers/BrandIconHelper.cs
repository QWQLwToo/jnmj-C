using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Jinnangdai.Core.Models;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Jinnangdai.Shell.Helpers;

public static class BrandIconHelper
{
    public static BitmapImage? GetBrandIcon(string? providerId)
    {
        byte[]? bytes = BrandIconProvider.GetBrandIconBytes(providerId);
        if (bytes == null || bytes.Length == 0) return null;

        try
        {
            using var stream = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.SetSource(stream.AsRandomAccessStream());
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
