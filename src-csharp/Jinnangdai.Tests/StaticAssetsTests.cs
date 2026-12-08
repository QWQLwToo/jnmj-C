using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using Jinnangdai.Assets;
using Jinnangdai.Common;
using Xunit;

namespace Jinnangdai.Tests;

public class StaticAssetsTests
{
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
