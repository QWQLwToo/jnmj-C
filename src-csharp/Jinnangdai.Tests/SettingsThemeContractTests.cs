using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class SettingsThemeContractTests
{
    [Fact]
    public void SettingsBrushLookupsResolveToDeclaredBrushResources()
    {
        var assembly = typeof(SettingsThemeContractTests).Assembly;
        using var resources = assembly.GetManifestResourceStream("ThemeContracts.App.xaml")!;
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var brushes = XDocument.Load(resources).Descendants()
            .Where(element => element.Name.LocalName.EndsWith("Brush", StringComparison.Ordinal))
            .Select(element => (string?)element.Attribute(xaml + "Key")).OfType<string>().ToHashSet();
        var sources = assembly.GetManifestResourceNames().Where(name => name.StartsWith("ThemeContracts.Settings", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(sources);
        int lookups = 0;
        foreach (string source in sources)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(source)!);
            foreach (Match lookup in Regex.Matches(reader.ReadToEnd(), "HeroTheme\\.Brush\\(\"([^\"]+)\"\\)"))
            {
                lookups++;
                Assert.True(brushes.Contains(lookup.Groups[1].Value), $"{source}: missing brush {lookup.Groups[1].Value}");
            }
        }
        Assert.True(lookups > 0, "Settings source resources must include brush lookups.");
    }
}
