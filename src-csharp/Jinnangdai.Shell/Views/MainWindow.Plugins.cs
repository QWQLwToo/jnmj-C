using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Models;
using Jinnangdai.Core;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private void OnMarketplaceStateChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_closed) return;
        try
        {
            var snapshot = CoreApp.Current!.Marketplace.Read();
            var flags = MarketplaceBridgeScript.InstallationFlags(snapshot);
            foreach (var tab in _tabs.Concat(_popupTabs.Values).Where(t => !t.Closed && t.Initialized))
            {
                string Message(string token) => JsonSerializer.Serialize(new { type = "jnd-market-sync", documentToken = token, flags, revision = snapshot.Revision });
                if (tab.RuntimeReportToken is { } token) tab.WebView.CoreWebView2.PostWebMessageAsJson(Message(token));
                foreach (var target in tab.FrameReportTokens.ToArray()) if (tab.Frames.IsCurrent(target.Key)) target.Key.PostWebMessageAsJson(Message(target.Value));
            }
        }
        catch (Exception ex) { DiagnosticLog.Write("market-sync", ex.GetType().Name); }
        BroadcastBattleBackground();
    });

    private string PageId(TabModel tab) => _sessionId + ":" + (RootTab(tab) ?? tab).Id;
    private void PublishPages()
    {
        foreach (var tab in _tabs.Where(t => !t.Closed))
            PluginWorkspace.Current.Register(PageId(tab), $"卡槽 {tab.DisplaySlot} · {(string.IsNullOrWhiteSpace(tab.Nick) ? "未登录" : tab.Nick)} · {Jinnangdai.Core.Entries.EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId)}", tab == _activeTab);
    }

    private void OnPluginCommand(PluginPageCommand command) => DispatcherQueue.TryEnqueue(async () =>
    {
        try
        {
        var tab = _tabs.FirstOrDefault(t => PageId(t) == command.PageId && !t.Closed);
        if (tab?.WebView.CoreWebView2 == null) return;
        if (command.Action == "reload")
        {
            await RunViewOperationAsync(tab, async () => { await CloseTabPagesAsync(tab); await RegisterBootstrapAsync(tab); if (!tab.Closed) tab.WebView.CoreWebView2?.Reload(); });
        }
        else if (command.Action == "menu")
        {
            tab = _tabs.Concat(_popupTabs.Values).FirstOrDefault(t => !t.Closed && PageId(t) == command.PageId && t.CustomMenus.ContainsKey(command.PluginId));
            if (tab == null) return;
            var target = tab.CustomMenus[command.PluginId];
            string message = JsonSerializer.Serialize(new { type = "jnd-custom-result", token = target.Token, id = command.PluginId, command = command.Argument });
            if (target.Frame != null && tab.Frames.IsCurrent(target.Frame)) target.Frame.PostWebMessageAsJson(message);
            else if (target.Frame == null) tab.WebView.CoreWebView2.PostWebMessageAsJson(message);
        }
        }
        catch (Exception ex) { if (!_closed) ShowStorageWarning("插件操作未完成，请重试：" + ex.Message); }
    });

    private async Task HandleCustomMessageAsync(TabModel tab, JsonElement message, string source, CoreWebView2Frame? frame)
    {
        if (tab.Closed || frame != null && !tab.Frames.IsCurrent(frame)) return;
        var stamp = tab.Context.Capture();
        var frameLifetime = frame == null ? null : tab.Frames.Find(frame);
        long frameDocument = frameLifetime?.Capture() ?? 0;
        using var documentCancellation = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(tab.Document.Token, frameLifetime?.DocumentToken ?? tab.Lifetime.Token);
        if (!Uri.TryCreate(source, UriKind.Absolute, out var origin) || origin.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(origin.UserInfo)) return;
        string token = message.GetProperty("token").GetString() ?? "";
        if (token.Length == 0 || token.Length > 160) return;
        ulong navigation = frame == null ? tab.NavigationId : tab.FrameNavigationIds.GetValueOrDefault(frame);
        var view = tab.WebView;
        string probe = "window.__JND_CUSTOM?.token === " + JsonSerializer.Serialize(token);
        string current = tab.CustomTokens.TryGetValue((frame, message.GetProperty("id").GetString() ?? ""), out var validated) && validated == token ? "true" :
            frame == null ? await view.CoreWebView2.ExecuteScriptAsync(probe) : await frame.ExecuteScriptAsync(probe);
        bool Current() => tab.Context.IsCurrent(stamp) && tab.WebView == view &&
            (frame == null ? tab.NavigationId == navigation : frameLifetime?.IsCurrentDocument(frameDocument) == true && tab.FrameNavigationIds.GetValueOrDefault(frame) == navigation);
        if (current != "true" || !Current()) return;
        string id = message.GetProperty("id").GetString() ?? "", version = message.GetProperty("version").GetString() ?? "";
        string revision = message.TryGetProperty("revision", out var revised) ? revised.ToString() : "";
        if (!tab.CustomVersions.TryGetValue(id + "@" + version + "@" + revision, out var plugin))
        {
            if (message.TryGetProperty("requestId", out var rejected) && rejected.TryGetInt32(out int rejectedId))
            {
                string rejection = JsonSerializer.Serialize(new { type = "jnd-custom-result", token, requestId = rejectedId, error = "插件授权已过期，请重新加载页面。" });
                if (frame == null) view.CoreWebView2.PostWebMessageAsJson(rejection); else frame.PostWebMessageAsJson(rejection);
            }
            return;
        }
        bool matched = plugin.Match.Count == 0 ? IsGameUrl(source) : PluginStore.MatchesUrl(plugin.Match, source);
        if ((!matched || PluginStore.MatchesUrl(plugin.Exclude, source) || plugin.NoFrames && frame != null) && message.GetProperty("action").GetString() != "state") return;
        tab.CustomTokens[(frame, id)] = token;
        string action = message.GetProperty("action").GetString() ?? "";
        int requestId = message.TryGetProperty("requestId", out var request) ? request.GetInt32() : 0;
        string? error = null; object? value = true;
        string nativeRequestId = $"custom:{token}:{id}:{requestId}";
        try
        {
            bool Has(string name) => plugin.Grants.Contains("GM_" + name) || plugin.Grants.Contains("GM." + (name == "xmlhttpRequest" ? "xmlHttpRequest" : name));
            string label = plugin.Name.Length <= 100 ? plugin.Name : plugin.Name[..100];
            int slot = (RootTab(tab) ?? tab).DisplaySlot;
            if (action == "diagnostic") { ReportScriptDiagnostic(tab, message, OperationSource.CustomPlugin, label + " · "); return; }
            if (action == "state")
            {
                var commands = message.GetProperty("commands").EnumerateArray().Take(50).Select(x => (x.GetString() ?? "")[..Math.Min(120, (x.GetString() ?? "").Length)]).ToArray();
                string state = message.GetProperty("state").GetString() ?? "";
                string detail = message.GetProperty("error").GetString() ?? "";
                PluginWorkspace.Current.Report(PageId(tab), new(id, version, state, detail, commands));
                var key = (frame, "custom:" + id);
                if (state == "等待运行时机" && tab.RunningScripts.TryAdd(key, (OperationSource.CustomPlugin, label)))
                    DiagnosticLog.RecordOperation(OperationSource.CustomPlugin, "script.load", OperationResult.Accepted, label + " 等待执行", slot);
                if (state == "正在运行" && tab.StartedCustomScripts.Add(key))
                    DiagnosticLog.RecordOperation(OperationSource.CustomPlugin, "script.start", OperationResult.Success, label + " 已启动", slot, count: false);
                if (state is "执行异常" or "存储故障" or "权限不支持" or "依赖失败")
                    DiagnosticLog.RecordOperation(OperationSource.CustomPlugin, "script.failure", OperationResult.Failure, label + " · " + state, slot, count: false);
                tab.CustomMenus[id] = (token, frame);
                return;
            }
            if (action == "xhr" && Has("xmlhttpRequest"))
            {
                if (!tab.CustomRequests.TryGetValue(id, out var host)) tab.CustomRequests[id] = host = new GmRequestHost();
                var connects = plugin.Connect.Select(p => p == "self" ? origin.Host : p).ToList();
                connects.Add(origin.Host);
                string result = await host.ExecuteRequestAsync(nativeRequestId, message.GetProperty("details").GetRawText(), connects, declaredOnly: true);
                value = JsonSerializer.Deserialize<JsonElement>(result);
            }
            else if (action == "abort" && Has("xmlhttpRequest")) { tab.CustomRequests.GetValueOrDefault(id)?.AbortRequest(nativeRequestId); return; }
            else if (action == "set" && Has("setValue")) await CoreApp.Current!.GmStorage.SetValueAsync(tab.Slot, "custom-" + id, message.GetProperty("key").GetString()!, message.GetProperty("value").Clone(), token, documentCancellation.Token);
            else if (action == "delete" && Has("deleteValue")) await CoreApp.Current!.GmStorage.DeleteValueAsync(tab.Slot, "custom-" + id, message.GetProperty("key").GetString()!, token, documentCancellation.Token);
            else if (action == "openTab" && Has("openInTab"))
            {
                string url = message.GetProperty("url").GetString() ?? "";
                if (!Uri.TryCreate(origin, url, out var target) || !Helpers.BrowserPopupManager.Allowed(target.AbsoluteUri)) throw new InvalidOperationException("不支持此网页地址");
                string handle = message.GetProperty("handle").GetString() ?? "";
                if (handle.Length is < 1 or > 100) throw new InvalidOperationException("无效窗口句柄");
                bool active = !message.TryGetProperty("active", out var activate) || activate.GetBoolean();
                // All pages remain owned by this account for cleanup, including
                // GM_openInTab({setParent:false}); no native OS window is created.
                var popup = await _popups.OpenAsync(tab, view.CoreWebView2, token + ":" + handle, active, p => ConfigurePopupAsync(tab, p), documentCancellation.Token);
                if (!Current()) { _popups.QueueClose(popup); return; }
                popup.View.CoreWebView2.Navigate(target.AbsoluteUri);
                tab.ScriptWindows[token + ":" + handle] = popup;
                if (tab.PendingScriptWindowCloses.Remove(token + ":" + handle)) _popups.QueueClose(popup);
                popup.ClosedCallbacks.Add(() =>
                {
                    tab.ScriptWindows.Remove(token + ":" + handle);
                    if (!Current()) return;
                    string closed = JsonSerializer.Serialize(new { type = "jnd-custom-result", token, closed = true, handle });
                    try { if (frame == null) view.CoreWebView2.PostWebMessageAsJson(closed); else if (tab.Frames.IsCurrent(frame)) frame.PostWebMessageAsJson(closed); } catch (Exception ex) { DiagnosticLog.Write("popup-result", ex.GetType().Name); }
                });
            }
            else if (action == "closeTab" && Has("openInTab"))
            {
                string key = token + ":" + message.GetProperty("handle").GetString();
                if (tab.ScriptWindows.TryGetValue(key, out var popup)) _popups.QueueClose(popup);
                else if (tab.PendingScriptWindowCloses.Count < 128) tab.PendingScriptWindowCloses.Add(key);
                return;
            }
            else if (action == "clipboard" && Has("setClipboard") && _settings.Current.PermClipboard)
            {
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(message.GetProperty("text").GetString() ?? "");
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            }
            else throw new InvalidOperationException("插件未声明此权限或该能力已关闭");
        }
        catch (Exception ex) { error = ex.Message; }
        if (!Current()) return;
        string response = JsonSerializer.Serialize(new { type = "jnd-custom-result", token, requestId, value, error });
        if (frame == null) view.CoreWebView2.PostWebMessageAsJson(response); else frame.PostWebMessageAsJson(response);
    }

    private async Task WatchNavigationAsync(TabModel tab, ulong navigation, System.Threading.CancellationToken token)
    {
        var started = Stopwatch.StartNew();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), token);
            if (!tab.Closed && tab.NavigationId == navigation && !tab.Loaded) ShowStorageWarning($"账号 {tab.Slot} 加载较慢，正在等待网络响应；游戏不会自动重载。");
            await Task.Delay(TimeSpan.FromSeconds(20), token);
            if (!tab.Closed && tab.NavigationId == navigation && !tab.Loaded) ShowStorageWarning($"卡槽 {tab.DisplaySlot} 已等待 30 秒。可继续等待、导出诊断，或从标签右键菜单手动重载。");
        }
        catch (OperationCanceledException) { }
        finally { DiagnosticLog.Write("navigation-time", $"slot={tab.Slot}; elapsedMs={started.ElapsedMilliseconds}; completed={tab.Loaded}"); }
    }
}
