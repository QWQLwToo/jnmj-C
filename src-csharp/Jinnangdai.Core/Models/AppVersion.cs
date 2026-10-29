using System;
using System.Text.RegularExpressions;
using Jinnangdai.Common;

namespace Jinnangdai.Core.Models;

public enum ReleaseChannel
{
    Dev = 1,
    Beta = 2,
    Stable = 3
}

public class AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
{
    private static readonly Regex VersionRegex = new(
        @"^v?(\d+)\.(\d+)\.(\d+)(?:[-_.]?(dev|beta))?(\d*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string Raw { get; }
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public ReleaseChannel Channel { get; }
    public int PreReleaseNumber { get; }

    public bool IsPreRelease => Channel != ReleaseChannel.Stable;

    public AppVersion(int major, int minor, int patch, ReleaseChannel channel = ReleaseChannel.Stable, int preReleaseNumber = 0, string? raw = null)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Channel = channel;
        PreReleaseNumber = preReleaseNumber;
        Raw = raw ?? ToString();
    }

    public static AppVersion Parse(string? versionStr)
    {
        if (string.IsNullOrWhiteSpace(versionStr))
        {
            return FromConfiguredVersion();
        }

        string clean = versionStr.Trim();
        var match = VersionRegex.Match(clean);
        if (!match.Success)
        {
            // 简单按点号拆分兜底
            string digitsOnly = Regex.Replace(clean, @"[^\d.]", "");
            var parts = digitsOnly.Split('.', StringSplitOptions.RemoveEmptyEntries);
            int maj = parts.Length > 0 && int.TryParse(parts[0], out var p0) ? p0 : 1;
            int min = parts.Length > 1 && int.TryParse(parts[1], out var p1) ? p1 : 0;
            int pat = parts.Length > 2 && int.TryParse(parts[2], out var p2) ? p2 : 0;
            ReleaseChannel ch = clean.Contains("dev", StringComparison.OrdinalIgnoreCase) ? ReleaseChannel.Dev
                : clean.Contains("beta", StringComparison.OrdinalIgnoreCase) ? ReleaseChannel.Beta
                : ReleaseChannel.Stable;
            return new AppVersion(maj, min, pat, ch, 0, clean);
        }

        int major = int.Parse(match.Groups[1].Value);
        int minor = int.Parse(match.Groups[2].Value);
        int patch = int.Parse(match.Groups[3].Value);

        string channelTag = match.Groups[4].Value.ToLowerInvariant();
        ReleaseChannel channel = channelTag switch
        {
            "dev" => ReleaseChannel.Dev,
            "beta" => ReleaseChannel.Beta,
            _ => ReleaseChannel.Stable
        };

        int preNum = 0;
        if (match.Groups[5].Success && !string.IsNullOrEmpty(match.Groups[5].Value))
        {
            int.TryParse(match.Groups[5].Value, out preNum);
        }

        return new AppVersion(major, minor, patch, channel, preNum, clean);
    }

    public static bool TryParse(string? versionStr, out AppVersion version)
    {
        try
        {
            version = Parse(versionStr);
            return true;
        }
        catch
        {
            version = FromConfiguredVersion();
            return false;
        }
    }

    private static AppVersion FromConfiguredVersion()
    {
        string configuredVersion = ClientVersionInfo.RawVersion;
        var match = VersionRegex.Match(configuredVersion);
        if (!match.Success)
        {
            throw new InvalidOperationException("构建时配置的 C# 微端版本格式无效。");
        }

        return Parse(configuredVersion);
    }

    public bool CanUpdateTo(AppVersion target)
    {
        if (target == null) return false;
        if (target.CompareTo(this) <= 0) return false;

        // 渠道过滤规则：
        // 1. 稳定版(Stable)：仅接收稳定版(Stable)更新，不主动推送 Beta 或 Dev
        // 2. Beta 版：接收更高版本的 Beta 或正式稳定版(Stable)
        // 3. Dev 版：接收更高版本的 Dev、Beta 或正式稳定版(Stable)
        return Channel switch
        {
            ReleaseChannel.Stable => target.Channel == ReleaseChannel.Stable,
            ReleaseChannel.Beta => target.Channel == ReleaseChannel.Beta || target.Channel == ReleaseChannel.Stable,
            ReleaseChannel.Dev => true,
            _ => false
        };
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        if (ReferenceEquals(this, other)) return 0;

        int c = Major.CompareTo(other.Major);
        if (c != 0) return c;

        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;

        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;

        // 主次修正号相同时：Dev (1) < Beta (2) < Stable (3)
        c = Channel.CompareTo(other.Channel);
        if (c != 0) return c;

        return PreReleaseNumber.CompareTo(other.PreReleaseNumber);
    }

    public bool Equals(AppVersion? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Major == other.Major &&
               Minor == other.Minor &&
               Patch == other.Patch &&
               Channel == other.Channel &&
               PreReleaseNumber == other.PreReleaseNumber;
    }

    public override bool Equals(object? obj) => Equals(obj as AppVersion);

    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, (int)Channel, PreReleaseNumber);

    public override string ToString()
    {
        string chStr = Channel switch
        {
            ReleaseChannel.Dev => PreReleaseNumber > 0 ? $"Dev{PreReleaseNumber}" : "Dev",
            ReleaseChannel.Beta => PreReleaseNumber > 0 ? $"Beta{PreReleaseNumber}" : "Beta",
            _ => ""
        };
        return $"v{Major}.{Minor}.{Patch}{chStr}";
    }

    public static bool operator >(AppVersion left, AppVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(AppVersion left, AppVersion right) => left.CompareTo(right) < 0;
    public static bool operator >=(AppVersion left, AppVersion right) => left.CompareTo(right) >= 0;
    public static bool operator <=(AppVersion left, AppVersion right) => left.CompareTo(right) <= 0;
    public static bool operator ==(AppVersion? left, AppVersion? right) => Equals(left, right);
    public static bool operator !=(AppVersion? left, AppVersion? right) => !Equals(left, right);
}
