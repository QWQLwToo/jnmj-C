using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core;
using Jinnangdai.Core.Services;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private sealed record PreferenceDocument(MainWindow Window, TabModel Page, CoreWebView2Frame? Frame,
        string Token, string Account, string Uid, long ImportTime)
    {
        public AccountPreferenceStore.Snapshot? Snapshot { get; set; }
        public bool CanClaim { get; set; }
        public void Post(object message)
        {
            if (Page.Closed || Window._closed) return;
            try
            {
                string json = JsonSerializer.Serialize(message);
                if (Frame == null && Page.RuntimeReportToken == Token)
                    Page.WebView.CoreWebView2?.PostWebMessageAsJson(json);
                else if (Frame != null && Page.Frames.IsCurrent(Frame) && Page.FrameReportTokens.GetValueOrDefault(Frame) == Token)
                    Frame.PostWebMessageAsJson(json);
            }
            catch (Exception ex) { DiagnosticLog.Write("preference-bridge", ex.GetType().Name); }
        }
    }

    // All main windows share the WinUI dispatcher. The first ready game document
    // owns automatic claims for this account until its navigation or logout.
    private static readonly Dictionary<string, PreferenceDocument> PreferenceDocuments = new();
    private static readonly Dictionary<string, HashSet<string>> AccountClaims = new();

    private void BindPreferences(TabModel page, CoreWebView2Frame? frame, string token, string uid)
    {
        var root = RootTab(page) ?? page;
        if (!root.ConfirmedGameIdentity || root.IdentityUid != uid || string.IsNullOrWhiteSpace(uid) || uid.Length > 128) return;
        if (PreferenceDocuments.TryGetValue(token, out var previous) && previous.Uid == uid) return;
        if (root.PreferenceToken != null) UnbindPreferences(root);
        string account = AccountPreferenceStore.AccountKey(root.EntryId, uid);
        var document = new PreferenceDocument(this, page, frame, token, account, uid, root.PreviousConfirmedAt);
        root.PreferenceToken = token;
        PreferenceDocuments[token] = document;
        document.Post(new { type = "jnd-preferences-bind", documentToken = token, uid,
            import = root.PreviousUid == uid || string.IsNullOrEmpty(root.PreviousUid) });
    }

    private static void UnbindPreferences(TabModel page, string? token = null)
    {
        var root = RootTab(page) ?? page;
        if (root.PreferenceToken is not { } current || token != null && token != current ||
            !PreferenceDocuments.TryGetValue(current, out var doc) || (page != root && doc.Page != page)) return;
        root.PreferenceToken = null;
        PreferenceDocuments.Remove(current);
        doc.Post(new { type = "jnd-preferences-stop", documentToken = current });
        if (doc.CanClaim) PublishPreferences(doc.Account);
    }

    private void ReceivePreferences(TabModel page, CoreWebView2Frame? frame, string token, JsonElement message)
    {
        if (!PreferenceDocuments.TryGetValue(token, out var doc) || page != doc.Page || frame != doc.Frame ||
            message.GetProperty("uid").GetString() != doc.Uid) return;
        var root = RootTab(page) ?? page;
        if (!root.ConfirmedGameIdentity || root.IdentityUid != doc.Uid || root.PreferenceToken != token) return;
        string? operation = message.GetProperty("operation").GetString();
        if (operation == "leave") { UnbindPreferences(page, token); return; }
        if (operation == "claimed")
        {
            if (!doc.CanClaim || message.GetProperty("key").GetString() is not { Length: <= 40 } key) return;
            if (!AccountClaims.TryGetValue(doc.Account, out var claims))
                AccountClaims[doc.Account] = claims = new(StringComparer.Ordinal);
            if (claims.Count >= 64) claims.Clear();
            claims.Add(key);
            return;
        }
        if (operation is not ("import" or "change") || operation == "change" && doc.Snapshot == null) return;
        var values = message.GetProperty("values").Deserialize<Dictionary<string, JsonElement>>() ?? new();
        long? revision = operation == "import" ? null : message.GetProperty("revision").GetInt64();
        if (revision < 0 || revision > doc.Snapshot?.Revision || operation == "import" && doc.Snapshot != null) return;
        int requestId = message.GetProperty("requestId").GetInt32();
        if (operation == "import" && !string.IsNullOrEmpty(root.PreviousUid) && root.PreviousUid != doc.Uid) values.Clear();
        try
        {
            var snapshot = CoreApp.Current!.AccountPreferences.Merge(doc.Account, root.Slot, doc.ImportTime, revision, values);
            root.PreviousUid = doc.Uid;
            foreach (var target in PreferenceDocuments.Values.Where(d => d.Account == doc.Account && (d == doc || d.Snapshot != null)))
                target.Snapshot = snapshot;
            PublishPreferences(doc.Account, doc, requestId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            DiagnosticLog.Write("account-preferences", ex.GetType().Name, level: DiagnosticLevel.Warning);
            ShowStorageWarning("账号偏好保存失败，已保留修改并将自动重试。");
            doc.Post(new { type = "jnd-preferences-retry", documentToken = token, uid = doc.Uid });
        }
    }

    private static void PublishPreferences(string account, PreferenceDocument? sender = null, int requestId = 0)
    {
        var targets = PreferenceDocuments.Values.Where(d => d.Account == account && d.Snapshot != null).ToArray();
        var leader = targets.FirstOrDefault(d => d.CanClaim) ?? targets.FirstOrDefault();
        foreach (var doc in targets)
        {
            doc.CanClaim = doc == leader;
            doc.Post(new { type = "jnd-preferences-state", documentToken = doc.Token, uid = doc.Uid,
                revision = doc.Snapshot!.Revision, values = doc.Snapshot.Values, claim = doc.CanClaim,
                claims = AccountClaims.GetValueOrDefault(account),
                requestId = doc == sender ? requestId : 0 });
        }
    }
}
