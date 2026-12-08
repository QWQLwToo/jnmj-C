using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class CrashSignatureTests
{
    [Fact]
    public void ReportRequiresMatchingProcessAndTimeRange()
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(-2);
        var run = new RunState(23772, start.UtcTicks, "failed", false, false, false);
        string[] report = ["NsAppName=Jinnangdai.Client.exe", "AppSessionGuid=00005cdc-0001-0026-test",
            "EventTime=" + start.AddMinutes(1).ToFileTime(), "Sig[3].Value=EmbeddedBrowserWebView.dll",
            "Sig[4].Value=159.0.4402.13", "Sig[6].Value=80000003", "Sig[7].Value=000000000012c03d"];
        var signature = NativeCrashSignature.Parse(report, run, start.AddMinutes(2));
        Assert.Equal("80000003", signature?.Code);
        Assert.Null(NativeCrashSignature.Parse(report, run with { Pid = 1 }, start.AddMinutes(2)));
        Assert.Null(NativeCrashSignature.Parse(report, run with { CreationTicks = start.AddMinutes(2).UtcTicks }, start.AddMinutes(2)));
        Assert.Null(NativeCrashSignature.Parse(report, run, start));
        Assert.Null(NativeCrashSignature.Parse(["EventTime=broken"], run, start.AddMinutes(2)));
    }

    [Fact]
    public void ExportSessionMatchingDoesNotIncludeOldOrPrefixSessions()
    {
        const string line = "[pid=1; session=current] message";
        Assert.True(DiagnosticLog.BelongsToSession(line, "current"));
        Assert.False(DiagnosticLog.BelongsToSession(line, "curr"));
        Assert.False(DiagnosticLog.BelongsToSession(line, "old"));
        Assert.False(DiagnosticLog.BelongsToSession(line, ""));
    }
}
