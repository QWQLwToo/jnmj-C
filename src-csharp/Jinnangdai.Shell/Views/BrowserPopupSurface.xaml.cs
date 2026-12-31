using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

public sealed partial class BrowserPopupSurface : UserControl
{
    internal Action? CloseRequested;
    internal Action? RetryRequested;
    internal Action? FeedbackChanged;
    internal bool IsLoading { get; private set; }
    internal string Failure { get; private set; } = "";
    internal bool HeroFeedback { get; set; }

    public BrowserPopupSurface() => InitializeComponent();

    internal void Attach(WebView2 view) => BrowserHost.Children.Add(view);
    internal void Detach(WebView2 view) => BrowserHost.Children.Remove(view);
    internal void BeginLoad()
    {
        IsLoading = true; Failure = ""; FeedbackChanged?.Invoke();
        SynchronizeFallback();
    }
    internal void CompleteLoad(bool success, string error)
    {
        IsLoading = false; Failure = success ? "" : error + "。可以重试，或返回游戏。";
        FeedbackChanged?.Invoke();
        SynchronizeFallback();
    }
    internal void SynchronizeFallback()
    {
        LoadingProgress.Visibility = IsLoading && !HeroFeedback ? Visibility.Visible : Visibility.Collapsed;
        LoadFailure.Message = Failure; LoadFailure.IsOpen = Failure.Length > 0 && !HeroFeedback;
    }
    private void Retry_Click(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();
}
