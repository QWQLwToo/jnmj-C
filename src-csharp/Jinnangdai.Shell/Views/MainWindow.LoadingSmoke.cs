#if DEBUG
using System.Text.Json;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    internal async Task VerifyHeroLoadingMotionAsync(SettingsService settings, IList<string> report, string output)
    {
        var surface = _heroTabs!;
        await surface.FirstPaint.WaitAsync(TimeSpan.FromSeconds(20));
        var samples = new List<object>();
        async Task Wait(string code)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (await surface.Core!.ExecuteScriptAsync(code) != "true")
            { if (clock.Elapsed.TotalSeconds > 10) throw new TimeoutException(code); await Task.Delay(25); }
        }
        foreach (bool animations in new[] { true, false })
        {
            settings.Update(s => s.UiAnimationsEnabled = animations);
            foreach (string kind in new[] { "loading", "qr", "web", "popup" })
            {
                AppWindow.ResizeClient(new(480, 680));
                if (kind == "qr") OpenQrLoginModal(_activeTab!, "qq");
                else if (kind == "web") ShowWebSheetLoading(_activeTab!, "qq");
                else if (kind == "popup") await _popups.OpenAsync(_activeTab!, surface.Core!, "loading-motion-fixture", true,
                    popup => { popup.HasContent = true; popup.Surface.BeginLoad(); return Task.CompletedTask; }, CancellationToken.None);
                else ShowLoadingOverlay("隔离加载页面", "正在连接…");
                await Wait("Boolean(document.querySelector('.loading-indicator-slot > .spinner'))");
                await Wait("document.documentElement.dataset.motion === " + JsonSerializer.Serialize(animations ? "on" : "off"));
                // Entrance is opacity-only; frame geometry remains fixed even while
                // native state projection sends longer status text mid-animation.
                var sample = await UiLoadingProbe.SampleAsync(surface, () =>
                {
                    string text = string.Concat(Enumerable.Repeat("正在连接渠道并获取登录状态，请稍候。", 12));
                    if (kind == "qr") { TxtQrStage.Text = "正在获取新的二维码及登录状态，请稍候。"; TxtQrSubStage.Text = text; }
                    else if (kind == "web") TxtWebSheetLoadingMsg.Text = text;
                    else if (kind == "loading") TxtLoadingStage.Text = text;
                });
                samples.Add(new { kind, animations, width = 480, height = 680, sample });
                File.WriteAllText(Path.Combine(output, "loading-frames.json"), JsonSerializer.Serialize(samples, new JsonSerializerOptions { WriteIndented = true }));
                UiLoadingProbe.Verify(sample, animations);
                using (var file = File.Create(Path.Combine(output, $"loading-{kind}-{animations}.png")))
                using (var stream = file.AsRandomAccessStream()) await surface.Core!.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
                LoadingOverlay.Visibility = Visibility.Collapsed;
                if (kind == "qr") BtnCancelQr_Click(BtnCancelQr, new());
                if (kind == "web") CloseWebSheet();
                if (kind == "popup") _popups.Presented!.Surface.CloseRequested?.Invoke();
                await Wait("!document.querySelector('.loading-indicator-slot > .spinner')");
            }
        }
        RestoreNativeMainStates();
        foreach (bool animations in new[] { false, true })
        {
            settings.Update(s => s.UiAnimationsEnabled = animations);
            ApplyNativeLoadingMotion();
            bool expected = UiMotionPolicy.AnimationsEnabled;
            if (LoadingRing.IsActive != expected || WebSheetProgressBar.IsIndeterminate != expected ||
                QrLoadingPanel.Children.Concat(WebSheetLoadingPanel.Children).OfType<Microsoft.UI.Xaml.Controls.ProgressRing>().Any(ring => ring.IsActive != expected))
                throw new InvalidOperationException("Native fallback ignored motion policy");
        }
        report.Add("NATIVE_FALLBACK motion on/off uses UiMotionPolicy (including OS preference); fixed-size platform ProgressRing, no custom translation/rotation; flags checked, not frame-level OS visual certification");
        report.Add("LOADING_FRAMES_PASSED: >=1100ms each actual WinUI/WebView main/QR/web/popup presentation, motion on/off; main/QR/web native text projection changes mid-sample; visible SVG centre range and SVG-to-wrapper offset <=0.5 CSS px; rotation only, disabled motion still; not physical input/multi-DPI");
    }
}
#endif
