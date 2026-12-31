using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Jinnangdai.Assets;
using Jinnangdai.Common;
using Jinnangdai.Core.Entries;
using Xunit;

namespace Jinnangdai.Tests;

public class StaticAssetsTests
{
    [Fact]
    public void EmbeddedFaviconsMatchAcquiredOfficialSiteBytes()
    {
        using var manifest = typeof(StaticAssetsTests).Assembly.GetManifestResourceStream("UiAssets.site-icons.json");
        using var json = JsonDocument.Parse(manifest!);
        foreach (var record in json.RootElement.GetProperty("icons").EnumerateArray())
        {
            Assert.True(StaticAssets.TryOpenSiteIcon(record.GetProperty("key").GetString(), out var stream, out _));
            using (stream)
            {
                Assert.Equal(record.GetProperty("bytes").GetInt64(), stream!.Length);
                Assert.Equal(record.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant());
            }
        }
    }

    [Fact]
    public void AllRegisteredChannelsHaveEmbeddedSiteIconsAndUnknownPathsAreRejected()
    {
        var channels = EntriesManager.Entries.Select(e => e.Id)
            .Concat(EntriesManager.Providers.Select(p => p.ChipLabel))
            .Concat(EntriesManager.WebProviders.Select(p => p.ChipLabel));
        foreach (string channel in channels)
        {
            string key = Assert.IsType<string>(StaticAssets.GetSiteIconKey(channel));
            Assert.True(StaticAssets.TryOpenSiteIcon(key, out var stream, out var type));
            using (stream)
            {
                Assert.InRange(stream!.Length, 1, 262144);
                byte[] magic = new byte[8]; Assert.Equal(8, stream.Read(magic));
                if (type == "image/png") Assert.Equal(new byte[] { 137,80,78,71,13,10,26,10 }, magic);
                else { Assert.Equal("image/vnd.microsoft.icon", type); Assert.Equal(new byte[] { 0,0,1,0 }, magic[..4]); }
            }
        }
        foreach (string key in new[] { "../steam", "STEAM", "steam.ico", "https://example.org", "missing", "__proto__" })
        { Assert.False(StaticAssets.TryOpenSiteIcon(key, out var stream, out _)); Assert.Null(stream); }
        Assert.Null(StaticAssets.GetSiteIconKey("unknown-provider"));
    }

    [Fact]
    public void LoadingLogoPreservesOriginalHighResolutionPngWithoutEncryption()
    {
        using var stream = StaticAssets.OpenLoadingLogo();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        Assert.Equal(367325, bytes.Length);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        Assert.Equal(512u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(512u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4)));
        Assert.Equal("116C2BAD4805AA4F43AF41D782B9C42B7E609B0C3E027DE8C723FE76F75431C7", Convert.ToHexString(SHA256.HashData(bytes)));
    }

    [Fact]
    public void StaticAssetDllUsesGlobalVersionAndHasNoEncryptedPayloadDependency()
    {
        var assembly = typeof(StaticAssets).Assembly;
        Assert.Equal("Jinnangdai.Assets", assembly.GetName().Name);
        Assert.Equal(ClientVersionInfo.RawVersion, assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "JinnangdaiClientVersion").Value);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => reference.Name is "Jinnangdai.Resources" or "Jinnangdai.Core");
    }
}
