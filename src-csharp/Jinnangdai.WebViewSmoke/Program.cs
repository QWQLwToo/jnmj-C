using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Opt-in Windows smoke test. Uses a disposable browser profile; never reads the
// user's cookies and never confirms a login. Reports stages only, without QR/token data.
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var form = new Form { Width = 1200, Height = 800, ShowInTaskbar = false, Opacity = 0 };
        var web = new WebView2 { Dock = DockStyle.Fill };
        form.Controls.Add(web);
        form.Shown += async (_, _) =>
        {
            int exitCode = 0;
            try { await Run(web, args); }
            catch (Exception ex) { Console.WriteLine("SMOKE_FAILED " + ex.Message); exitCode = 1; }
            finally { web.Dispose(); form.Close(); Environment.ExitCode = exitCode; }
        };
        Application.Run(form);
    }

    private static async Task Run(WebView2 web, string[] args)
    {
        string root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
        string work = Path.Combine(Path.GetTempPath(), "jnd-webview-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(work, "site", "yxxsgs", "pc"));
        var injector = new ScriptInjector(root);
        var requests = new GmRequestHost();
        var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(work, "profile"));
        await web.EnsureCoreWebView2Async(env);
        var core = web.CoreWebView2;
        Console.WriteLine("WEBVIEW_RUNTIME " + env.BrowserVersionString);
        string registration = await core.AddScriptToExecuteOnDocumentCreatedAsync(injector.BuildBootstrapScript(1, "4399"));
        var nested = new TaskCompletionSource<string>();
        int frames = 0;
        void Attach(CoreWebView2Frame frame)
        {
            frames++;
            frame.FrameCreated += (_, e) => Attach(e.Frame);
            string url = "";
            frame.NavigationStarting += (_, e) => url = e.Uri;
            frame.DOMContentLoaded += async (_, e) =>
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !EntriesManager.MatchesAnyEntry(uri)) return;
                try
                {
                    string result = await frame.ExecuteScriptAsync(injector.BuildGameEnhancementsScript(1, "4399", Array.Empty<PluginMeta>()));
                    nested.TrySetResult(result);
                }
                catch (Exception ex) { nested.TrySetException(ex); }
            };
        }
        core.FrameCreated += (_, e) => Attach(e.Frame);
        string site = Path.Combine(work, "site");
        core.SetVirtualHostNameToFolderMapping("portal.test", site, CoreWebView2HostResourceAccessKind.Allow);
        core.SetVirtualHostNameToFolderMapping("middle.test", site, CoreWebView2HostResourceAccessKind.Allow);
        core.SetVirtualHostNameToFolderMapping("game.4399iw2.com", site, CoreWebView2HostResourceAccessKind.Allow);
        await File.WriteAllTextAsync(Path.Combine(site, "outer.html"), "<iframe src='https://middle.test/middle.html'></iframe>");
        await File.WriteAllTextAsync(Path.Combine(site, "middle.html"), "<iframe src='https://game.4399iw2.com/yxxsgs/pc/index.html'></iframe>");
        await File.WriteAllTextAsync(Path.Combine(site, "yxxsgs", "pc", "index.html"), "<!doctype html><html><head><meta http-equiv='Content-Security-Policy' content=\"script-src 'self'\"></head><body>game fixture</body></html>");
        core.Navigate("https://portal.test/outer.html");
        string nestedResult = await nested.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Console.WriteLine("NESTED_GAME " + JsonSerializer.Serialize(new { frames, result = nestedResult }));
        if (!nestedResult.Contains("\"ok\":true")) throw new Exception("嵌套游戏页组件注入失败");
        core.ClearVirtualHostNameToFolderMapping("game.4399iw2.com");
        core.RemoveScriptToExecuteOnDocumentCreated(registration);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(injector.BuildBootstrapScript(1, "guanfu"));

        var bridgeReady = new TaskCompletionSource<bool>();
        TaskCompletionSource<string>? qrState = null;
        int activeRequest = 0;
        core.WebMessageReceived += async (_, e) =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var msg = doc.RootElement;
                string type = msg.GetProperty("type").GetString() ?? "";
                if (type == "gm-xhr")
                {
                    string id = msg.GetProperty("reqId").GetString()!;
                    string result = await requests.ExecuteRequestAsync(id, msg.GetProperty("details").GetRawText());
                    if (msg.GetProperty("details").GetProperty("url").GetString()?.Contains("/ajaxHandler/jsRemoteLogin") == true)
                    {
                        using var transport = JsonDocument.Parse(result);
                        if (transport.RootElement.TryGetProperty("responseText", out var text))
                        {
                            using var body = JsonDocument.Parse(text.GetString() ?? "{}");
                            if (body.RootElement.TryGetProperty("errorCode", out var code)) Console.WriteLine("HUAWEI_CAS_CODE " + code.ToString());
                        }
                    }
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-gm-xhr-response", reqId = id, payload = JsonSerializer.Deserialize<object>(result) }));
                }
                else if (type == "gm-xhr-abort") requests.AbortRequest(msg.GetProperty("reqId").GetString()!);
                else if (type == "jnd-login-bridge-ready") bridgeReady.TrySetResult(true);
                else if (type == "jnd-login-state" && msg.GetProperty("requestId").GetInt32() == activeRequest)
                {
                    var state = msg.GetProperty("state");
                    string stage = state.TryGetProperty("stage", out var s) ? s.GetString() ?? "" : "";
                    bool hasQr = state.TryGetProperty("qr", out var qr) && !string.IsNullOrEmpty(qr.GetString());
                    string errorCode = state.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code) ? code.GetString() ?? "" : "";
                    if (hasQr || errorCode.Length > 0 || stage == "error") qrState?.TrySetResult(JsonSerializer.Serialize(new { stage, hasQr, errorCode }));
                }
            }
            catch (Exception ex) { Console.WriteLine("MESSAGE_ERROR " + ex.GetType().Name); }
        };
        await Navigate(core, "https://my.4399.com/yxsgs/", "4399_PORTAL");
        await Navigate(core, "https://web.sanguosha.com/login/x/index", "OFFICIAL_LOGIN");
        core.PostWebMessageAsJson("{\"type\":\"jnd-login-bridge-ping\",\"generation\":1}");
        await bridgeReady.Task.WaitAsync(TimeSpan.FromSeconds(15));
        foreach (var provider in EntriesManager.Providers)
        {
            if (args.Length > 1 && !args.Skip(1).Contains(provider.Id)) continue;
            activeRequest++;
            qrState = new TaskCompletionSource<string>();
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-start", provider = provider.Id, requestId = activeRequest }));
            try { Console.WriteLine("QR " + provider.Id + " " + await qrState.Task.WaitAsync(TimeSpan.FromSeconds(25))); }
            catch (TimeoutException) { Console.WriteLine("QR " + provider.Id + " TIMEOUT"); }
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-cancel", requestId = activeRequest }));
            await Task.Delay(800);
        }
        Console.WriteLine("PROFILE " + work);
    }

    private static async Task Navigate(CoreWebView2 core, string url, string label)
    {
        var completion = new TaskCompletionSource<string>();
        void Complete(object? sender, CoreWebView2NavigationCompletedEventArgs e) => completion.TrySetResult(JsonSerializer.Serialize(new { e.IsSuccess, error = e.WebErrorStatus.ToString() }));
        core.NavigationCompleted += Complete;
        try
        {
            core.Navigate(url);
            Console.WriteLine(label + " " + await completion.Task.WaitAsync(TimeSpan.FromSeconds(35)));
        }
        finally { core.NavigationCompleted -= Complete; }
    }
}
