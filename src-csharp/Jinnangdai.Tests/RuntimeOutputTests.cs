using Jinnangdai.Common.Diagnostics;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class RuntimeOutputTests
{
    [Fact]
    public void StandardOutputAndErrorKeepRealLinesPartialWritesAndRedaction()
    {
        long cursor = DiagnosticLog.OutputSequence;
        string category = "console-fixture-" + Guid.NewGuid().ToString("N");
        using var original = new StringWriter();
        using var writer = new RuntimeConsoleWriter(original, category, DiagnosticLevel.Error);
        writer.Write("working "); writer.Write("step 1\r\n"); writer.Write("token=console-private"); writer.Flush();
        var entries = DiagnosticLog.ReadOutput(cursor, 1000).Entries.Where(e => e.Category == category).ToArray();
        Assert.Equal(new[] { "working step 1", "token=[redacted]" }, entries.Select(e => e.Message));
        Assert.All(entries, e => Assert.Equal(DiagnosticLevel.Error, e.Level));
        Assert.Equal("working step 1\r\ntoken=console-private", original.ToString());
        writer.Write("token=" + new string('s', 12000) + "\nnext line\n");
        var longEntries = DiagnosticLog.ReadOutput(entries[^1].Sequence, 1000).Entries.Where(e => e.Category == category).ToArray();
        Assert.Equal(2, longEntries.Length); Assert.DoesNotContain(new string('s', 32), longEntries[0].Message);
        Assert.Contains("截断", longEntries[0].Message); Assert.Equal("next line", longEntries[1].Message);
    }

    [Fact]
    public void SlowReadersReportLossAndIndependentCursorsNeverClearApplicationOutput()
    {
        var output = new RuntimeOutputBuffer(3);
        for (int i = 1; i <= 5; i++) output.Append("worker", i.ToString(), DiagnosticLevel.Info);
        var first = output.ReadAfter(0, 2);
        Assert.Equal(2, first.Dropped); Assert.Equal(new long[] { 3, 4 }, first.Entries.Select(e => e.Sequence));
        var next = output.ReadAfter(first.Cursor);
        Assert.Equal(0, next.Dropped); Assert.Equal(5, Assert.Single(next.Entries).Sequence);
        Assert.Empty(output.ReadAfter(next.Cursor).Entries);
        Assert.Equal(new long[] { 3, 4, 5 }, output.ReadAfter(0).Entries.Select(e => e.Sequence));
        long clearedView = output.LatestSequence;
        output.Append("worker", "new output", DiagnosticLevel.Success);
        Assert.Equal("new output", Assert.Single(output.ReadAfter(clearedView).Entries).Message);
    }

    [Fact]
    public void OperationTotalsSurviveEvictionAndReaderReset()
    {
        var output = new RuntimeOutputBuffer(2);
        output.Append("operation", "初始化组件", DiagnosticLevel.Success, new(OperationSource.Daxiaochao, "initialize", OperationResult.Success, 1));
        output.Append("operation", "初始化组件", DiagnosticLevel.Success, new(OperationSource.Jinnangdai, "initialize", OperationResult.Success, 1));
        var last = output.Append("operation", "取消扫码登录", DiagnosticLevel.Info, new(OperationSource.Client, "main.qr", OperationResult.Cancelled, 1));
        output.Append("stdout", "diagnostic", DiagnosticLevel.Info);
        Assert.Equal(new RuntimeOperationCounts(3, 1, 1, 1), output.OperationCounts);
        Assert.Equal(OperationResult.Cancelled, last.Operation?.Result);
        Assert.Equal(1, last.Operation?.DisplaySlot);
        Assert.Equal(2, output.ReadAfter(0).Dropped);
        Assert.Empty(output.ReadAfter(output.LatestSequence).Entries);
        Assert.Equal(3, output.OperationCounts.total);
    }

    [Fact]
    public void BusinessLifecycleCountsOnceButRetainsAllStages()
    {
        var output = new RuntimeOutputBuffer(3);
        output.Append("operation", "started", DiagnosticLevel.Info, new(OperationSource.Client, "update.check", OperationResult.Accepted, null, "check-1"));
        output.Append("operation", "replay", DiagnosticLevel.Info, new(OperationSource.Client, "update.check", OperationResult.Accepted, null, "check-1"));
        output.Append("operation", "completed", DiagnosticLevel.Success, new(OperationSource.Client, "update.check", OperationResult.Success, null, "check-1", false));
        Assert.Equal(3, output.ReadAfter(0).Entries.Length);
        Assert.Equal(1, output.OperationCounts.total);
        for (int i = 0; i < 2100; i++) output.Append("operation", "action", DiagnosticLevel.Info, new(OperationSource.Daxiaochao, "control", OperationResult.Accepted, 1, "control-" + i));
        output.Append("operation", "late lifecycle", DiagnosticLevel.Success, new(OperationSource.Client, "update.check", OperationResult.Success, null, "check-1", false));
        Assert.Equal(2101, output.OperationCounts.total);
    }

    [Fact]
    public async Task ConcurrentWritersProduceOrderedUniqueBoundedOutput()
    {
        var output = new RuntimeOutputBuffer(128);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (int i = 0; i < 200; i++) output.Append("worker", $"{worker}:{i}", DiagnosticLevel.Info);
        })));
        var batch = output.ReadAfter(0);
        Assert.Equal(1600, batch.Cursor); Assert.Equal(1472, batch.Dropped); Assert.Equal(128, batch.Entries.Length);
        Assert.Equal(Enumerable.Range(1473, 128).Select(i => (long)i), batch.Entries.Select(e => e.Sequence));
    }

    [Fact]
    public void OutputIsRedactedBeforeRetentionAndCannotInjectTerminalControlCharacters()
    {
        var output = new RuntimeOutputBuffer();
        output.Append("bridge\r\n\u001b", "https://example.test/login?code=private password=private token=private Cookie: private\n{\"access_token\":\"private\",\"refresh_token\":\"private\",\"openid\":\"private\"}\u001b\0", DiagnosticLevel.Error);
        var entry = Assert.Single(output.ReadAfter(0).Entries);
        Assert.DoesNotContain("private", entry.Message); Assert.DoesNotContain("example.test", entry.Message);
        Assert.DoesNotContain('\r', entry.Category); Assert.DoesNotContain('\n', entry.Category);
        Assert.DoesNotContain('\u001b', entry.Text); Assert.DoesNotContain('\0', entry.Text);
        Assert.Contains("ERROR", entry.Text); Assert.Contains("[redacted]", entry.Message);
    }
}
