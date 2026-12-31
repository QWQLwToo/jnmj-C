using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private static bool _scriptDiagnosticsEnabled;
    private static event Action? ScriptDiagnosticsChanged;
    internal static bool ScriptDiagnosticsEnabled => _scriptDiagnosticsEnabled;

    internal static void SetScriptDiagnostics(bool enabled)
    {
        if (_scriptDiagnosticsEnabled == enabled) return;
        _scriptDiagnosticsEnabled = enabled;
        ScriptDiagnosticsChanged?.Invoke();
    }

    private static string BuildScriptDiagnosticsPolicy() =>
        $"window.__JND_SCRIPT_DIAGNOSTICS = {(_scriptDiagnosticsEnabled ? "true" : "false")};";

    private async void SyncScriptDiagnostics()
    {
        foreach (var tab in _tabs.Concat(_popupTabs.Values).ToArray())
        {
            if (_closed || tab.Closed || tab.WebView.CoreWebView2 is not { } core) continue;
            var view = tab.WebView;
            bool custom = tab.ScriptPlugins.Count > 0;
            try
            {
                if (custom) await RefreshStorageRegistrationAsync(tab);
                if (!_closed && !tab.Closed && view == tab.WebView && (custom || tab.RuntimeReportToken != null))
                    await core.ExecuteScriptAsync(BuildScriptDiagnosticsPolicy());
            }
            catch (Exception ex) { DiagnosticLog.Write("script-diagnostics-sync", ex.GetType().Name); }
            var frames = custom ? tab.FrameUrls.Keys.ToArray() : tab.FrameReportTokens.Keys.ToArray();
            foreach (var frame in frames)
            {
                if (_closed || tab.Closed || view != tab.WebView) break;
                if (!tab.Frames.IsCurrent(frame)) continue;
                try { await frame.ExecuteScriptAsync(BuildScriptDiagnosticsPolicy()); }
                catch (Exception ex) { DiagnosticLog.Write("script-diagnostics-sync", ex.GetType().Name); }
            }
        }
    }

    private static void ReportScriptDiagnostic(TabModel tab, JsonElement message, OperationSource source, string label = "")
    {
        if (!_scriptDiagnosticsEnabled || !message.TryGetProperty("level", out var severity) || severity.ValueKind != JsonValueKind.String ||
            !message.TryGetProperty("text", out var detail) || detail.ValueKind != JsonValueKind.String) return;
        string? level = severity.GetString(), text = detail.GetString();
        if (level is not ("warn" or "error") || text is not { Length: > 0 and <= 320 }) return;
        var owner = RootTab(tab) ?? tab;
        long second = Environment.TickCount64 / 1000;
        if (owner.ScriptDiagnosticSecond != second) { owner.ScriptDiagnosticSecond = second; owner.ScriptDiagnosticCount = 0; }
        if (owner.ScriptDiagnosticCount >= 12) return;
        owner.ScriptDiagnosticCount++;
        DiagnosticLog.RecordScriptDiagnostic(source, owner.DisplaySlot, level, label, text);
    }

    private static void EndScriptReporting(TabModel tab, CoreWebView2Frame? frame)
    {
        tab.StartedCustomScripts.RemoveWhere(key => ReferenceEquals(key.Frame, frame));
        foreach (var key in tab.RunningScripts.Keys.Where(key => ReferenceEquals(key.Frame, frame)).ToArray())
        {
            var entry = tab.RunningScripts[key];
            tab.RunningScripts.Remove(key);
            DiagnosticLog.RecordOperation(entry.Source, "script.exit", OperationResult.Success,
                entry.Label + "已随游戏文档退出", (RootTab(tab) ?? tab).DisplaySlot, count: false);
        }
    }
}
