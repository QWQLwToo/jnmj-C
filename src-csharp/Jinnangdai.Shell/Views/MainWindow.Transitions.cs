using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private readonly Dictionary<FrameworkElement, Storyboard> _loginOverlayTransitions = new();

    private void SetLoginOverlayVisibility(Grid overlay, bool visible)
    {
        // Native grids are only backing state while HeroUI is active. Never
        // delay the visible React transition by animating an invisible grid.
        if (_heroStatesEnabled)
        {
            if (_loginOverlayTransitions.Remove(overlay, out var backing)) backing.Stop();
            overlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            overlay.IsHitTestVisible = false;
            overlay.Opacity = 1;
            return;
        }
        if (!_loginOverlayTransitions.ContainsKey(overlay) &&
            (overlay.Visibility == Visibility.Visible) == visible) return;
        bool wasHidden = overlay.Visibility != Visibility.Visible;
        if (_loginOverlayTransitions.Remove(overlay, out var previous)) previous.Stop();
        overlay.IsHitTestVisible = visible;

        if (!Helpers.UiMotionPolicy.AnimationsEnabled)
        {
            overlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            overlay.Opacity = 1;
            return;
        }

        if (visible)
        {
            if (wasHidden) overlay.Opacity = 0;
            overlay.Visibility = Visibility.Visible;
        }

        var animation = new DoubleAnimation
        {
            From = overlay.Opacity,
            To = visible ? 1 : 0,
            Duration = new Duration(TimeSpan.FromMilliseconds(160)),
            EnableDependentAnimation = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(animation, overlay);
        Storyboard.SetTargetProperty(animation, "Opacity");
        var transition = new Storyboard();
        transition.Children.Add(animation);
        transition.Completed += (_, _) =>
        {
            if (!_loginOverlayTransitions.TryGetValue(overlay, out var current) || !ReferenceEquals(current, transition)) return;
            _loginOverlayTransitions.Remove(overlay);
            if (!visible)
            {
                overlay.Visibility = Visibility.Collapsed;
                overlay.Opacity = 1;
            }
        };
        _loginOverlayTransitions[overlay] = transition;
        transition.Begin();
    }

    private void StopLoginOverlayTransitions()
    {
        foreach (var transition in _loginOverlayTransitions.Values) transition.Stop();
        _loginOverlayTransitions.Clear();
    }
}
