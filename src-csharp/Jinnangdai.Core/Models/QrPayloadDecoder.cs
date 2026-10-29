using System;
using System.IO;
using System.Text;

namespace Jinnangdai.Core.Models;

internal static class QrPayloadDecoder
{
    private const int MaxPayloadBytes = 8 * 1024 * 1024;

    public static bool TryDecode(string? payload, out byte[] bytes, out bool isSvg, out string error)
    {
        bytes = Array.Empty<byte>();
        isSvg = false;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(payload))
        {
            error = "二维码数据为空";
            return false;
        }

        string value = payload.Trim();
        try
        {
            if (value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = value.IndexOf(',');
                if (comma < 0)
                {
                    error = "二维码数据格式不完整";
                    return false;
                }

                string metadata = value[..comma];
                string body = value[(comma + 1)..];
                if (metadata.Contains(";base64", StringComparison.OrdinalIgnoreCase))
                {
                    bytes = Convert.FromBase64String(body);
                }
                else
                {
                    bytes = Encoding.UTF8.GetBytes(Uri.UnescapeDataString(body));
                }

                isSvg = metadata.Contains("svg", StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                bytes = Convert.FromBase64String(value);
            }

            if (bytes.Length == 0)
            {
                error = "二维码数据为空";
                return false;
            }
            if (bytes.Length > MaxPayloadBytes)
            {
                bytes = Array.Empty<byte>();
                error = "二维码数据过大";
                return false;
            }

            isSvg = isSvg || LooksLikeSvg(bytes);
            return true;
        }
        catch (FormatException)
        {
            bytes = Array.Empty<byte>();
            error = "二维码数据解码失败";
            return false;
        }
    }

    private static bool LooksLikeSvg(byte[] bytes)
    {
        int offset = 0;
        while (offset < bytes.Length && char.IsWhiteSpace((char)bytes[offset])) offset++;
        if (offset >= bytes.Length) return false;
        string prefix = Encoding.UTF8.GetString(bytes, offset, Math.Min(bytes.Length - offset, 256));
        return prefix.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
               prefix.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) ||
               prefix.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }
}
