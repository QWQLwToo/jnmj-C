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
        @"\Av?([0-9]+)\.([0-9]+)\.([0-9]+)(?:\.([0-9]+))?(?:[-_.]?(dev|beta)([0-9]*))?\z",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string Raw { get; }
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public int Revision { get; }
    public int RevisionDigits { get; }
    public ReleaseChannel Channel { get; }
    public int PreReleaseNumber { get; }

    public bool IsPreRelease => Channel != ReleaseChannel.Stable;

    public AppVersion(int major, int minor, int patch, ReleaseChannel channel = ReleaseChannel.Stable, int preReleaseNumber = 0, string? raw = null, int revision = 0, int revisionDigits = 0)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Revision = revision;
        RevisionDigits = revisionDigits;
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

        if (!TryParse(versionStr, out var version))
        {
            throw new FormatException($"版本号格式无效：{versionStr}");
        }
        return version;
    }

    public static bool TryParse(string? versionStr, out AppVersion version)
    {
        version = null!;
        if (string.IsNullOrWhiteSpace(versionStr)) return false;
        string clean = versionStr!.Trim();
        var match = VersionRegex.Match(clean);
        if (!match.Success ||
            !int.TryParse(match.Groups[1].Value, out int major) ||
            !int.TryParse(match.Groups[2].Value, out int minor) ||
            !int.TryParse(match.Groups[3].Value, out int patch) ||
            match.Groups[4].Length > 0 && !int.TryParse(match.Groups[4].Value, out _)) return false;

        int preNum = 0;
        int revision = match.Groups[4].Length > 0 ? int.Parse(match.Groups[4].Value) : 0;
        if (match.Groups[6].Length > 0 && !int.TryParse(match.Groups[6].Value, out preNum)) return false;
        ReleaseChannel channel = match.Groups[5].Value.ToLowerInvariant() switch
        {
            "dev" => ReleaseChannel.Dev,
            "beta" => ReleaseChannel.Beta,
            _ => ReleaseChannel.Stable
        };
        version = new AppVersion(major, minor, patch, channel, preNum, clean, revision, match.Groups[4].Length);
        return true;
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
        return CanUpdateTo(target, Channel);
    }

    public bool CanUpdateTo(AppVersion target, ReleaseChannel updateChannel)
    {
        if (target == null) return false;
        if (target.CompareTo(this) <= 0) return false;
        return target.Channel == updateChannel;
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

        c = Revision.CompareTo(other.Revision);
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
               Revision == other.Revision &&
               Channel == other.Channel &&
               PreReleaseNumber == other.PreReleaseNumber;
    }

    public override bool Equals(object? obj) => Equals(obj as AppVersion);

    public override int GetHashCode() => (Major, Minor, Patch, Revision, Channel, PreReleaseNumber).GetHashCode();

    public override string ToString()
    {
        string chStr = Channel switch
        {
            ReleaseChannel.Dev => PreReleaseNumber > 0 ? $"Dev{PreReleaseNumber}" : "Dev",
            ReleaseChannel.Beta => PreReleaseNumber > 0 ? $"Beta{PreReleaseNumber}" : "Beta",
            _ => ""
        };
        return $"v{Major}.{Minor}.{Patch}{(RevisionDigits > 0 ? $".{Revision.ToString().PadLeft(RevisionDigits, '0')}" : "")}{chStr}";
    }

    public static bool operator >(AppVersion left, AppVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(AppVersion left, AppVersion right) => left.CompareTo(right) < 0;
    public static bool operator >=(AppVersion left, AppVersion right) => left.CompareTo(right) >= 0;
    public static bool operator <=(AppVersion left, AppVersion right) => left.CompareTo(right) <= 0;
    public static bool operator ==(AppVersion? left, AppVersion? right) => Equals(left, right);
    public static bool operator !=(AppVersion? left, AppVersion? right) => !Equals(left, right);
}
