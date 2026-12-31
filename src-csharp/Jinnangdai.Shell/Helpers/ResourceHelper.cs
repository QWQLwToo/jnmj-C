using System;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Helpers;

/// <summary>
/// 安全的 XAML 资源提取器，提供“托底”保护机制，杜绝因为资源键不存在而导致 COMException (0x80004005) 并崩溃整个进程
/// </summary>
public static class ResourceHelper
{
    public static T? TryGetResource<T>(string key, T? fallback = null) where T : class
    {
        if (string.IsNullOrEmpty(key)) return fallback;

        try
        {
            if (Application.Current?.Resources != null)
            {
                if (Application.Current.Resources.TryGetValue(key, out object? val))
                {
                    if (val is T targetVal)
                    {
                        return targetVal;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ResourceHelper] 资源提取异常 [{key}]: {ex.Message}");
        }

        return fallback;
    }

    public static Style? TryGetStyle(string key, Style? fallback = null)
    {
        return TryGetResource<Style>(key, fallback);
    }
}
