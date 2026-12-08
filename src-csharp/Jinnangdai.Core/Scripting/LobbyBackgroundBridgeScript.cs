namespace Jinnangdai.Core.Scripting;

public static class LobbyBackgroundBridgeScript
{
    private static readonly Lazy<string> Script = new(() =>
    {
        using var resource = typeof(LobbyBackgroundBridgeScript).Assembly.GetManifestResourceStream("Jinnangdai.Core.Scripting.LobbyBackground.js")
            ?? throw new InvalidOperationException("大厅背景资源缺失。");
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    });
    public static string Install => Script.Value;
}
