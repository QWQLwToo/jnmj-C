using System.Text;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Shell.Views;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

// Available only with an explicitly marked isolated data root. The normal
// launcher, encrypted Core and MainWindow remain the production startup chain.
internal static class ReleaseStartupFixture
{
    internal static IDisposable Attach(CoreWebView2 core)
    {
        if (!ClientLaunchContext.Current.Diagnostic) throw new InvalidOperationException("仅隔离诊断允许使用响应夹具。");
        var streams = new List<Stream>();
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        void Requested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            bool document = e.ResourceContext is CoreWebView2WebResourceContext.Document or CoreWebView2WebResourceContext.Other;
            string html = "<!doctype html><html><head><meta charset='utf-8'><title>隔离启动验证</title></head><body>" +
                "<script>window.fixturePulses=0;setInterval(()=>fixturePulses++,250);</script>" +
                (new Uri(e.Request.Uri).AbsolutePath.Contains("frame", StringComparison.Ordinal) ? "" : "<iframe src='https://web.sanguosha.com/x/pc/frame.html'></iframe>") + "</body></html>";
            var content = new MemoryStream(Encoding.UTF8.GetBytes(document ? html : "")); streams.Add(content);
            e.Response = core.Environment.CreateWebResourceResponse(content.AsRandomAccessStream(), 200, "OK",
                "Content-Type: " + (document ? "text/html; charset=utf-8" : "text/plain") + "\r\nCache-Control: no-store");
        }
        core.WebResourceRequested += Requested;
        return new FixtureLease(() => { core.WebResourceRequested -= Requested; foreach (var stream in streams) stream.Dispose(); streams.Clear(); });
    }

    private sealed class FixtureLease(Action close) : IDisposable
    {
        private Action? _close = close;
        public void Dispose() => Interlocked.Exchange(ref _close, null)?.Invoke();
    }

    internal static async Task ExerciseAsync(MainWindow window)
    {
        try { await window.RunDiagnosticScenarioAsync(); }
        catch (Exception ex) { DiagnosticLog.Write("diagnostic-failed", ex.ToString()); Environment.ExitCode = 1; }
        finally { await window.CloseForRestartAsync(); Microsoft.UI.Xaml.Application.Current.Exit(); }
    }
}
