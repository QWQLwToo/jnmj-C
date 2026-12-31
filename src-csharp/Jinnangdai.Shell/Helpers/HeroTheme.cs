using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Jinnangdai.Shell.Helpers;

internal static class HeroTheme
{
    internal static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
    internal static Style Style(string key) => (Style)Application.Current.Resources[key];
}
