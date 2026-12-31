using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Presentation;
using Jinnangdai.Core.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using Windows.UI;

namespace Jinnangdai.Shell.Helpers;

internal static class AppThemeService
{
    private static readonly List<WeakReference<Window>> Windows = new();
    private static readonly ConditionalWeakTable<Window, State> States = new();
    private static string _selection = string.Empty;
    private sealed class State { public bool Closed; public bool Transitioning; public CancellationTokenSource Lifetime = new(); }

    static AppThemeService() => SettingsService.Instance.SettingsChanged += settings =>
    {
        string selection = settings.UiThemeMode + ":" + settings.UiAnimationsEnabled;
        if (selection == _selection) return;
        _selection = selection;
        foreach (var weak in Windows.ToArray())
            if (weak.TryGetTarget(out var window)) window.DispatcherQueue.TryEnqueue(() => _ = RefreshAsync(window));
    };

    internal static void Register(Window window)
    {
        Windows.RemoveAll(w => !w.TryGetTarget(out _));
        if (!Windows.Any(w => w.TryGetTarget(out var current) && ReferenceEquals(current, window))) Windows.Add(new(window));
        States.GetValue(window, _ => new State());
        if (window.Content is FrameworkElement root)
        {
            root.Loaded += (_, _) => Refresh(window);
            root.ActualThemeChanged += (_, _) => Refresh(window);
        }
        window.Closed += (_, _) =>
        {
            var state = States.GetValue(window, _ => new State());
            state.Closed = true;
            state.Lifetime.Cancel();
            Windows.RemoveAll(w => !w.TryGetTarget(out var current) || ReferenceEquals(current, window));
        };
        Refresh(window);
    }

    internal static void Refresh(Window window)
    {
        if (States.TryGetValue(window, out var state) && state.Closed) return;
        try { Apply(window); }
        catch (Exception ex) { DiagnosticLog.Write("theme", ex.ToString()); }
    }

    private static async Task RefreshAsync(Window window)
    {
        if (!States.TryGetValue(window, out var state) || state.Closed) return;
        bool animate = SettingsService.Instance.Current.UiAnimationsEnabled;
        try { animate &= new Windows.UI.ViewManagement.UISettings().AnimationsEnabled; } catch { animate = false; }
        if (!animate || window.Content is not Grid root)
        {
            Refresh(window); return;
        }
        if (state.Transitioning) { Refresh(window); return; }
        state.Transitioning = true;
        var cover = new Border { Background = new SolidColorBrush(Parse(HeroThemeTokens.For(root.ActualTheme == ElementTheme.Dark).Background)), Opacity = 0, IsHitTestVisible = false };
        Grid.SetRowSpan(cover, Math.Max(1, root.RowDefinitions.Count)); Canvas.SetZIndex(cover, 10000); root.Children.Add(cover);
        try
        {
            await FadeAsync(cover, 1, state.Lifetime.Token);
            if (!state.Closed) Refresh(window);
            await FadeAsync(cover, 0, state.Lifetime.Token);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
        catch (OperationCanceledException) { }
        finally { if (!state.Closed) root.Children.Remove(cover); state.Transitioning = false; }
    }

    private static async Task FadeAsync(UIElement element, double target, CancellationToken token)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var storyboard = new Storyboard();
        var animation = new DoubleAnimation { To = target, Duration = TimeSpan.FromMilliseconds(150) };
        Storyboard.SetTarget(animation, element); Storyboard.SetTargetProperty(animation, "Opacity"); storyboard.Children.Add(animation);
        void Completed(object? sender, object e) => completion.TrySetResult();
        storyboard.Completed += Completed;
        try
        {
            storyboard.Begin();
            await completion.Task.WaitAsync(token);
        }
        finally { storyboard.Stop(); storyboard.Completed -= Completed; }
    }

    private static void Apply(Window window)
    {
        if (window.Content is not FrameworkElement root) return;
        var settings = SettingsService.Instance.Current;
        root.RequestedTheme = settings.UiThemeMode switch { "Light" => ElementTheme.Light, "Dark" => ElementTheme.Dark, _ => ElementTheme.Default };
        var palette = HeroThemeTokens.For(root.ActualTheme == ElementTheme.Dark);
        SetBrush("HeroBackground", palette.Background); SetBrush("HeroSurface", palette.Surface); SetBrush("HeroElevated", palette.Elevated);
        SetBrush("HeroCardBackground", palette.Surface);
        SetBrush("HeroBorder", palette.Border); SetBrush("HeroTextPrimary", palette.Text); SetBrush("HeroTextSecondary", palette.Muted);
        SetBrush("HeroPrimary", palette.Accent); SetBrush("HeroPrimaryHover", palette.AccentHover); SetBrush("HeroPrimaryBackground", palette.AccentSoft);
        SetBrush("HeroSuccess", palette.Success); SetBrush("HeroWarning", palette.Warning); SetBrush("HeroDanger", palette.Danger); SetBrush("HeroOnPrimary", palette.OnAccent);
        SetBrush("SystemControlHighlightAccentBrush", palette.Accent);
        SetBrush("SystemControlForegroundAccentBrush", palette.Accent);
        SetBrush("AccentFillColorDefaultBrush", palette.Accent);
        SetBrush("AccentFillColorSecondaryBrush", palette.AccentHover);
        SetBrush("AccentFillColorTertiaryBrush", palette.AccentHover);
        SetBrush("TextOnAccentFillColorPrimaryBrush", palette.OnAccent);
        SetBrush("HeroOnDanger", root.ActualTheme == ElementTheme.Dark ? "#211A0E" : "#FFFFFF");
        SetBrushGroup(palette.Accent, "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed", "ToggleSwitchStrokeOn", "ToggleSwitchStrokeOnPointerOver", "ToggleSwitchStrokeOnPressed", "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed", "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed", "NavigationViewSelectionIndicatorForeground", "ProgressRingForegroundThemeBrush", "ProgressBarForegroundThemeBrush", "ProgressBarIndeterminateForegroundThemeBrush");
        SetBrushGroup(palette.OnAccent, "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed", "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed");
        SetBrushGroup(palette.Surface, "MenuFlyoutPresenterBackground", "FlyoutPresenterBackground", "TabViewItemHeaderBackgroundSelected", "TabViewItemHeaderDragBackground");
        SetBrushGroup(palette.Border, "MenuFlyoutPresenterBorderBrush");
        SetBrushGroup(palette.Muted, "TabViewItemHeaderForeground", "TabViewItemHeaderForegroundPointerOver");
        SetBrushGroup(palette.Text, "TabViewItemHeaderForegroundSelected", "MenuFlyoutItemForeground", "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed");
        SetBrushGroup(palette.Elevated, "TabViewItemHeaderBackgroundPointerOver", "TabViewItemHeaderBackgroundPressed");
        try
        {
            window.AppWindow.TitleBar.BackgroundColor = Parse(palette.Background);
            window.AppWindow.TitleBar.ForegroundColor = Parse(palette.Text);
            window.AppWindow.TitleBar.ButtonBackgroundColor = Parse(palette.Background);
            window.AppWindow.TitleBar.ButtonForegroundColor = Parse(palette.Text);
        }
        catch { }
    }

    private static void SetBrushGroup(string value, params string[] keys)
    {
        foreach (string key in keys) SetBrush(key, value);
    }

    private static void SetBrush(string key, string value)
    {
        if (Application.Current.Resources.TryGetValue(key, out var resource) && resource is SolidColorBrush brush) brush.Color = Parse(value);
    }

    private static Color Parse(string hex)
    {
        hex = hex.TrimStart('#');
        return ColorHelper.FromArgb(255, Convert.ToByte(hex[..2], 16), Convert.ToByte(hex.Substring(2, 2), 16), Convert.ToByte(hex.Substring(4, 2), 16));
    }
}
