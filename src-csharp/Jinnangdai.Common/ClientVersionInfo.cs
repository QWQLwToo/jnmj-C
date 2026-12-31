using System;
using System.Linq;
using System.Reflection;

namespace Jinnangdai.Common;

/// <summary>
/// The client version is stamped into each assembly from the repository-root
/// version.props file during MSBuild evaluation.
/// </summary>
public static class ClientVersionInfo
{
    private static readonly string Raw = ReadVersion();

    /// <summary>Version string used by update feeds and installer metadata.</summary>
    public static string RawVersion => Raw;

    /// <summary>Version string used by the existing client UI and public API.</summary>
    public static string DisplayVersion => $"V{Raw}";

    public static string RuntimeShellCompatibilityVersion => RawVersion;

    private static string ReadVersion()
    {
        var assembly = typeof(ClientVersionInfo).Assembly;
        string? version = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "JinnangdaiClientVersion")?.Value;

        if (string.IsNullOrWhiteSpace(version))
        {
            version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(version))
            {
                int metadataSeparator = version!.IndexOf('+');
                if (metadataSeparator >= 0) version = version.Substring(0, metadataSeparator);
            }
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException("C# 微端程序集缺少构建时写入的客户端版本元数据。");
        }

        return version!.Trim().TrimStart('v', 'V');
    }
}
