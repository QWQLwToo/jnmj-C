using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Shell.Helpers;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class UiOperationLifecycleTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("failure")]
    [InlineData("cancelled")]
    public void ComponentCompletionRetainsSourceActionAndId(string result)
    {
        foreach (string source in new[] { "daxiaochao", "jinnangdai" })
        foreach (string action in new[] { "initialize", "configure", "toggle-panel", "activate-control" })
        {
            string token = Guid.NewGuid().ToString("N"), id = token + ":1";
            var ledger = new ComponentOperationLedger();
            Assert.False(ledger.Accept(Message(source, action, id, result), token, 7));
            Assert.True(ledger.Accept(Message(source, action, id, "accepted"), token, 7));
            Assert.True(ledger.Accept(Message(source, action, id, result), token, 7));
            Assert.False(ledger.Accept(Message(source, action, id, result), token, 7));
            Assert.False(ledger.Accept(Message(source, action, id, "accepted"), token, 7));
            var entries = DiagnosticLog.ReadEvents(0, 2000).Where(e => e.OperationId == id).ToArray();
            Assert.Equal(new[] { "accepted", result }, entries.Select(e => e.Result));
            Assert.All(entries, e => { Assert.Equal(source, e.Source); Assert.Equal(action, e.Action); Assert.Equal(7, e.DisplaySlot); });
        }
    }

    [Fact]
    public void ComponentDocumentCancellationCannotCompleteAnotherDocumentOrDoubleCount()
    {
        var ledger = new ComponentOperationLedger();
        string token = Guid.NewGuid().ToString("N"), id = token + ":1";
        Assert.True(ledger.Accept(Message("daxiaochao", "shortcut", id, "accepted"), token, 2));
        Assert.False(ledger.Accept(Message("jinnangdai", "configure", id, "success"), token, 2));
        Assert.False(ledger.Accept(Message("daxiaochao", "shortcut", id, "success"), "other-document", 2));
        ledger.CancelDocument("other-document");
        Assert.Single(DiagnosticLog.ReadEvents(0, 2000), e => e.OperationId == id);
        ledger.CancelDocument(token); ledger.CancelDocument(token);
        Assert.Equal(new[] { "accepted", "cancelled" }, DiagnosticLog.ReadEvents(0, 2000).Where(e => e.OperationId == id).Select(e => e.Result));
    }

    [Fact]
    public void ComponentRateLimitNeverDropsAnAlreadyAcceptedTerminal()
    {
        var ledger = new ComponentOperationLedger();
        string token = Guid.NewGuid().ToString("N");
        for (int i = 0; i < 120; i++) Assert.True(ledger.Accept(Message("jinnangdai", "configure", token + ":" + i, "accepted"), token, 1));
        Assert.False(ledger.Accept(Message("jinnangdai", "configure", token + ":extra", "accepted"), token, 1));
        for (int i = 0; i < 120; i++) Assert.True(ledger.Accept(Message("jinnangdai", "configure", token + ":" + i, "failure"), token, 1));
        ledger.CancelDocument();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettingsWaitForDeferredWorkAndKeepFailuresOnOriginalOperation(bool fail)
    {
        string id = Guid.NewGuid().ToString("N");
        using var record = new UiOperationRecord("plugin.install", "安装插件", id);
        using (record.Activate())
        {
            using (record.Hold())
            {
                record.Complete(OperationResult.Success);
                Assert.Single(DiagnosticLog.ReadEvents(0, 2000), e => e.OperationId == id);
                if (fail) UiOperationRecord.Current!.Fail();
            }
        }
        record.Dispose();
        var events = DiagnosticLog.ReadEvents(0, 2000).Where(e => e.OperationId == id).ToArray();
        Assert.Equal(new[] { "accepted", fail ? "failure" : "success" }, events.Select(e => e.Result));
        Assert.All(events, e => Assert.Equal("plugin.install", e.Action));
        Assert.Null(UiOperationRecord.Current);
    }

    [Fact]
    public void SettingsEarlyReturnHasOneCancelledTerminal()
    {
        string id = Guid.NewGuid().ToString("N");
        using (var record = new UiOperationRecord("account.remove", "删除凭据", id)) { }
        Assert.Equal(new[] { "accepted", "cancelled" }, DiagnosticLog.ReadEvents(0, 2000).Where(e => e.OperationId == id).Select(e => e.Result));
    }

    [Fact]
    public void ComponentMalformedEnvelopeIsRejectedWithoutThrowing()
    {
        var ledger = new ComponentOperationLedger();
        foreach (string json in new[] { "null", "[]", "1", "{\"schemaVersion\":\"1\"}", "{\"schemaVersion\":1,\"operationId\":123}" })
        { using var doc = JsonDocument.Parse(json); Assert.False(ledger.Accept(doc.RootElement, "token", 1)); }
    }

    [Fact]
    public async Task SettingsConcurrentDeferredCompletionsEmitOneTerminal()
    {
        string id = Guid.NewGuid().ToString("N");
        using var record = new UiOperationRecord("control", "设置控件", id);
        var leases = Enumerable.Range(0, 50).Select(_ => record.Hold()).ToArray();
        record.Fail(); record.Complete(OperationResult.Success);
        await Task.WhenAll(leases.Select(lease => Task.Run(() => { lease.Dispose(); lease.Dispose(); record.Dispose(); })));
        Assert.Equal(new[] { "accepted", "failure" }, DiagnosticLog.ReadEvents(0, 2000).Where(e => e.OperationId == id).Select(e => e.Result));
    }

    [Fact]
    public async Task ComponentBridgeExecutesRealCallbackAndPromiseLifecycleInNodeFixture()
    {
        using var resource = typeof(UiOperationLifecycleTests).Assembly.GetManifestResourceStream("Jinnangdai.Tests.Fixtures.component-operations.cjs")!;
        using var reader = new StreamReader(resource);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e"); start.ArgumentList.Add(await reader.ReadToEndAsync());
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(ComponentOperationBridge.Install); process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        string stdout = await output, stderr = await errors;
        Assert.True(process.ExitCode == 0, stdout + stderr);
        Assert.Contains("COMPONENT_OPERATIONS_PASSED", stdout);
    }

    private static JsonElement Message(string source, string action, string id, string result)
        => JsonSerializer.SerializeToElement(new { schemaVersion = 1, source, action, operationId = id,
            phase = result == "accepted" ? "accepted" : "completed", result });
}
