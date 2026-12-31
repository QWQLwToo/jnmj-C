namespace Jinnangdai.Common.Presentation;

// Platform-neutral design tokens shared by the WinUI shell and WPF installer.
public sealed record HeroPalette(string Background, string Surface, string Elevated, string Border,
    string Text, string Muted, string Accent, string AccentHover, string OnAccent, string AccentSoft,
    string Success, string Warning, string Danger);

public static class HeroThemeTokens
{
    public const double CardRadius = 14;
    public const double ControlRadius = 8;
    public const double ControlHeight = 36;
    public const double SectionSpacing = 20;
    public const double DisabledOpacity = 0.45;
    public static HeroPalette Light { get; } = new("#F5F3EF", "#FFFEFC", "#ECE8E1", "#DCD6CB",
        "#28251F", "#71695D", "#856018", "#6D4C10", "#FFFFFF", "#F1E5CA", "#21724B", "#8C5D0E", "#B83140");
    public static HeroPalette Dark { get; } = new("#171613", "#22201C", "#302D26", "#464035",
        "#F4F0E7", "#BDB4A5", "#D8B46A", "#E8C985", "#211A0E", "#3B301E", "#79D2A3", "#E6BD70", "#FF929C");
    public static HeroPalette For(bool dark) => dark ? Dark : Light;
}
