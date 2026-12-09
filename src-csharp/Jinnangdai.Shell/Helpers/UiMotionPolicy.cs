using System.Runtime.InteropServices;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Shell.Helpers;

internal static class UiMotionPolicy
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfo(uint action, uint parameter, out bool value, uint update);

    internal static bool AnimationsEnabled
    {
        get
        {
            if (!SettingsService.Instance.Current.UiAnimationsEnabled) return false;
            return !SystemParametersInfo(SpiGetClientAreaAnimation, 0, out bool enabled, 0) || enabled;
        }
    }
}
