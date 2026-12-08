using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

internal sealed class RecoveryWindow : Window
{
    internal RecoveryWindow(string? detail = null)
    {
        Title = "锦囊妙计 · 启动恢复";
        var panel = new StackPanel { Spacing = 18, Padding = new Thickness(32), MaxWidth = 680,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock { Text = "启动恢复", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = detail ?? "兼容启动也未能正常结束，已暂停自动恢复账号页面。账号、插件和原设置均保留。可以导出诊断，或再次尝试兼容启动。", TextWrapping = TextWrapping.Wrap });
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var retry = new Button { Content = "重试兼容启动" };
        retry.Click += async (_, _) => { try { retry.IsEnabled = false; await ClientRestart.RestartAsync(false); } catch (Exception ex) { status.Text = ex.Message; retry.IsEnabled = true; } };
        panel.Children.Add(retry);
        var normal = new Button { Content = "恢复正常启动" };
        normal.Click += async (_, _) => { try { await ClientRestart.RestartAsync(true); } catch (Exception ex) { status.Text = ex.Message; } };
        panel.Children.Add(normal);
        var export = new Button { Content = "导出诊断" };
        export.Click += (_, _) => { try { status.Text = DiagnosticLog.Export(); } catch (Exception ex) { status.Text = ex.Message; } };
        panel.Children.Add(export); panel.Children.Add(status);
        Content = panel; AppWindow.Resize(new(760, 540));
        AppThemeService.Register(this);
    }
}
