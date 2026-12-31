using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Models;
using Jinnangdai.Core;
using Jinnangdai.Core.Caching;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private sealed class BackgroundDocument : IDisposable
    {
        public string Payload { get; set; } = "";
        public long Revision { get; set; } = -1;
        public string LastState { get; set; } = "";
        public bool Closed { get; private set; }
        public bool Updating { get; set; }
        public bool RefreshPending { get; set; }
        public CancellationTokenSource Lifetime { get; } = new();
        public Dictionary<string, BackgroundMediaPublication> Assets { get; } = new(StringComparer.Ordinal);
        public void Dispose()
        {
            if (Closed) return;
            Closed = true;
            Lifetime.Cancel();
            foreach (var lease in Assets.Values) lease.Dispose();
            Assets.Clear();
            Lifetime.Dispose();
        }
    }

    private long _backgroundPreviewGeneration;
    private void OnBattleBackgroundChanged(BattleBackgroundSettings _) => DispatcherQueue.TryEnqueue(() => { _backgroundPreviewGeneration++; BroadcastBattleBackground(); });
    private void OnLobbyBackgroundChanged(LobbyBackgroundSettings _) => DispatcherQueue.TryEnqueue(BroadcastBattleBackground);

    private void BroadcastBattleBackground()
    {
        if (_closed || CoreApp.Current == null) return;
        foreach (var tab in _tabs.Concat(_popupTabs.Values).Where(t => !t.Closed && t.Initialized).ToArray())
        {
            if (tab.RuntimeReportToken is { } token) SendBattleBackground(tab, null, token);
            foreach (var target in tab.FrameReportTokens.ToArray())
                if (tab.Frames.IsCurrent(target.Key)) SendBattleBackground(tab, target.Key, target.Value);
        }
    }

    private void SendBattleBackground(TabModel tab, CoreWebView2Frame? frame, string token)
    {
        SendBackground(tab, frame, token, false);
        SendBackground(tab, frame, token, true);
    }

    private async void SendBackground(TabModel tab, CoreWebView2Frame? frame, string token, bool lobby)
    {
        if (_closed || tab.Closed || CoreApp.Current is not { } app || frame != null && !tab.Frames.IsCurrent(frame)) return;
        var core = tab.WebView.CoreWebView2;
        if (core == null) return;
        var publisher = tab.BackgroundPublisher;
        var viewStamp = tab.Context.Capture();
        var frameLifetime = frame == null ? null : tab.Frames.Find(frame);
        long frameStamp = frameLifetime?.Capture() ?? 0;
        string key = lobby ? "lobby:" + token : token;
        string purpose = lobby ? "lobby" : "battle";
        if (!tab.BackgroundDocuments.TryGetValue(key, out var document)) tab.BackgroundDocuments[key] = document = new();
        if (document.Closed) return;
        var cancellation = document.Lifetime.Token;
        bool Current() => !_closed && !tab.Closed && !document.Closed && tab.Context.IsCurrent(viewStamp) &&
            ReferenceEquals(tab.WebView.CoreWebView2, core) &&
            (frame == null ? tab.RuntimeReportToken == token : frameLifetime?.IsCurrentDocument(frameStamp) == true && tab.FrameReportTokens.GetValueOrDefault(frame) == token);
        if (document.Updating) { document.RefreshPending = true; return; }
        document.Updating = true;
        try
        {
            do
            {
                document.RefreshPending = false;
                await PublishAsync();
            }
            while (document.RefreshPending && Current());
        }
        finally { document.Updating = false; }

        async Task PublishAsync()
        {
            try
            {
                if (!Current()) return;
                var lobbySetting = _settings.Current.LobbyBackground;
                var setting = lobby ? new BattleBackgroundSettings(lobbySetting.Enabled, lobbySetting.AssetId, lobbySetting.Revision) : _settings.Current.BattleBackground;
                long CurrentRevision() => lobby ? _settings.Current.LobbyBackground.Revision : _settings.Current.BattleBackground.Revision;
                long revision = setting.Revision;
                BackgroundMediaAsset? asset = null;
                if (setting.Enabled)
                {
                    try { asset = await Task.Run(() => app.BackgroundMedia.Read(setting.AssetId), cancellation); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { if (Current()) app.BackgroundMedia.Report(token, PageId(tab), "资源不可用", ex.Message, purpose); }
                }
                if (!Current() || revision != CurrentRevision()) return;
                BackgroundMediaPublication? publication = null;
                if (asset != null && publisher == null)
                {
                    publisher = tab.BackgroundPublisher;
                    if (publisher == null)
                    {
                        AttachBackgroundResources(tab, core);
                        publisher = tab.BackgroundPublisher;
                    }
                }
                if (asset != null && publisher != null && !document.Assets.TryGetValue(asset.Id, out publication))
                {
                    publication = await publisher.PublishAsync(token, asset.Id, cancellation);
                    if (!Current() || revision != CurrentRevision()) { publication.Dispose(); return; }
                    document.Assets.Add(asset.Id, publication);
                }
                bool presented = tab.Parent == null ? _popups.Presented == null && ReferenceEquals(tab, _activeTab)
                    : ReferenceEquals(_popups.Presented?.ChildOwner, tab) && ReferenceEquals(RootTab(tab), _activeTab);
                string payload = JsonSerializer.Serialize(new
                {
                    type = lobby ? "jnd-lobby-background-config" : "jnd-background-config", documentToken = token, revision = setting.Revision,
                    previewGeneration = _backgroundPreviewGeneration,
                    enabled = setting.Enabled,
                    choice = setting.Choice == null ? null : new { kind = setting.Choice.Kind, staticItemId = setting.Choice.StaticItemId,
                        useDynamic = setting.Choice.UseDynamic, formIndex = setting.Choice.FormIndex },
                    visible = presented && !_minimized && WebSheetOverlay.Visibility != Visibility.Visible,
                    releaseHiddenVideo = _memoryPressureActive && _settings.Current.BackgroundMemoryOptimizationEnabled,
                    asset = asset == null ? null : new { id = asset.Id, kind = asset.Media.Kind, contentType = asset.Media.ContentType,
                        width = asset.Media.Width, height = asset.Media.Height, url = publication!.MediaUrl, poster = publication.PosterUrl }
                });
                if (document.Payload == payload) return;
                if (frame == null) tab.WebView.CoreWebView2?.PostWebMessageAsJson(payload);
                else frame.PostWebMessageAsJson(payload);
                document.Payload = payload;
                if (document.Revision != setting.Revision)
                {
                    document.Revision = setting.Revision;
                    document.LastState = "";
                    app.BackgroundMedia.Report(token, PageId(tab), lobby ? "等待大厅应用" : "等待游戏应用",
                        lobby ? "配置已发送，进入主大厅后应用。" : setting.Choice?.Kind == "custom" ?
                            "配置已发送，自定义背景将在牌局就绪时自动应用。" : "配置已发送，封面将立即同步到背景列表。", purpose);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (Current())
                {
                    DiagnosticLog.Write("background-config", ex.GetType().Name);
                    app.BackgroundMedia.Report(token, PageId(tab), "背景准备失败", "本地媒体未能发布，请重新选择素材或导出诊断。", purpose);
                }
            }
        }
    }

    private static void ForgetBackgroundDocument(TabModel tab, string token)
    {
        if (tab.BackgroundDocuments.Remove(token, out var document)) document.Dispose();
        if (tab.BackgroundDocuments.Remove("lobby:" + token, out var lobby)) lobby.Dispose();
        CoreApp.Current?.BackgroundMedia.Forget(token);
    }

    private void ReceiveBackgroundState(TabModel tab, JsonElement message, string token, bool lobby = false)
    {
        long revision = lobby ? _settings.Current.LobbyBackground.Revision : _settings.Current.BattleBackground.Revision;
        string? selected = lobby ? _settings.Current.LobbyBackground.AssetId : _settings.Current.BattleBackground.AssetId;
        if (message.GetProperty("revision").GetInt64() != revision ||
            !tab.BackgroundDocuments.TryGetValue(lobby ? "lobby:" + token : token, out var document)) return;
        string? active = message.TryGetProperty("assetId", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
        // Retain the displayed asset while its replacement prepares or fails.
        // The browser reports the actual active asset, not just the saved choice.
        foreach (string asset in document.Assets.Keys.Where(k => k != active && k != selected).ToArray())
        { document.Assets[asset].Dispose(); document.Assets.Remove(asset); }
        string state = message.GetProperty("state").GetString() ?? "";
        string detail = message.TryGetProperty("detail", out var explanation) ? explanation.GetString() ?? "" : "";
        string signature = state + ":" + detail;
        if (document.LastState != signature)
        {
            document.LastState = signature;
            DiagnosticLog.Write("background-state", $"{(lobby ? "大厅" : "牌局")} · slot={tab.Slot}; revision={document.Revision}; frame={token != tab.RuntimeReportToken}; state={state}; detail={detail}",
                level: state.Contains("失败") || state.Contains("不可用") || detail.Contains("失败") ? DiagnosticLevel.Warning : DiagnosticLevel.Info);
        }
        CoreApp.Current?.BackgroundMedia.Report(token, PageId(tab), state, detail, lobby ? "lobby" : "battle");
    }

    private void ReceiveBackgroundSelection(TabModel tab, JsonElement message, string token)
    {
        if (!tab.BackgroundDocuments.ContainsKey(token) || !message.TryGetProperty("choice", out var selected) ||
            !message.TryGetProperty("revision", out var revision) || !revision.TryGetInt64(out long expected)) return;
        string? kind = selected.GetProperty("kind").GetString();
        if (kind == null || !selected.GetProperty("staticItemId").TryGetInt32(out int item) ||
            !selected.GetProperty("formIndex").TryGetInt32(out int form)) return;
        var choice = new BattleBackgroundChoice(kind, item, selected.GetProperty("useDynamic").GetBoolean(), form);
        if (!choice.IsValid) return;
        if (!_settings.SetBattleBackgroundChoice(choice, expected))
        {
            CoreApp.Current?.BackgroundMedia.Report(token, PageId(tab), "选择未保存", _settings.LastPersistenceError ?? "选择已更新，请重试。");
            // Resend authoritative state, including on optimistic concurrency rejection.
        }
        tab.BackgroundDocuments[token].Payload = "";
        BroadcastBattleBackground();
    }

    private void AttachBackgroundResources(TabModel tab, CoreWebView2 core)
    {
        var publisher = new BackgroundMediaPublisher(CoreApp.Current!.BackgroundMedia);
        try
        {
            // Register before navigation. Every controller has its own unguessable
            // host and only validated leased media is published into this folder.
            core.SetVirtualHostNameToFolderMapping(publisher.Host, publisher.Folder, CoreWebView2HostResourceAccessKind.Allow);
            tab.BackgroundPublisher = publisher;
            tab.Subscriptions.Add(publisher.Dispose);
        }
        catch { publisher.Dispose(); throw; }
    }
}
