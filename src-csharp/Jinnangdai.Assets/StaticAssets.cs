namespace Jinnangdai.Assets;

/// <summary>Unencrypted static UI assets, independent of the encrypted runtime payload.</summary>
public static class StaticAssets
{
    /// <summary>Opens the original 512px loading logo. The caller owns the stream.</summary>
    public static Stream OpenLoadingLogo() =>
        typeof(StaticAssets).Assembly.GetManifestResourceStream("Jinnangdai.Assets.LoadingLogo.png")
        ?? throw new InvalidDataException("Loading logo resource missing from Jinnangdai.Assets.dll.");
}
