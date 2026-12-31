using Jinnangdai.Common.Models;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Core.Services;

public sealed record ClientUpdateOffer(string Version, string Url, string Sha256, string Notes, bool Installer);
public sealed record ClientUpdateCheck(ClientUpdateOffer? Offer, string Message);
public sealed record ClientUpdateSnapshot(long Revision, string Phase, ClientUpdateChannel Channel, int Progress,
    string Message, ClientUpdateOffer? Offer = null, string? FailedAction = null,
    long DownloadedBytes = 0, long? TotalBytes = null, double BytesPerSecond = 0, bool Indeterminate = true)
{
    public bool Busy => Phase is "checking" or "downloading" or "verifying" or "cancelling" or "installing";
}

public interface IClientUpdateBackend
{
    Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token);
    Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token);
    Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token);
    // Called only after the session has retired its worker, never on hide.
    Task DiscardAsync() => Task.CompletedTask;
}

// Owns work independently of any window. Every command, including delayed bridge
// messages, must address the current revision; one reservation covers the entire await.
public sealed class ClientUpdateSession
{
    private readonly object _gate = new();
    private readonly IClientUpdateBackend _backend;
    private ClientUpdateSnapshot _state;
    private CancellationTokenSource? _operation;
    private Task _work = Task.CompletedTask;
    private string? _staged;
    private bool _stopping;
    public event Action? Changed;
    public ClientUpdateSnapshot Snapshot { get { lock (_gate) return _state; } }
    public ClientUpdateSession(IClientUpdateBackend backend, ClientUpdateChannel channel = ClientUpdateChannel.Stable)
    { _backend = backend; _state = new(0, "idle", channel, 0, "尚未检查更新。"); }

    public bool SetChannel(ClientUpdateChannel channel, long revision)
    {
        lock (_gate)
        {
            if (!Accept(revision) || _operation != null || _state.Busy || !Enum.IsDefined(channel)) return false;
            _staged = null;
            _state = new(_state.Revision + 1, "idle", channel, 0, "渠道已变更，请重新检查；不会自动降级。");
        }
        Changed?.Invoke(); return true;
    }

    public Task CheckAsync(long revision) => Start("check", revision);
    public Task DownloadAsync(long revision) => Start("download", revision);
    public Task InstallAsync(long revision) => Start("install", revision);
    private bool Accept(long revision) => !_stopping && revision == _state.Revision;
    private Task Start(string action, long revision)
    {
        CancellationTokenSource operation;
        ClientUpdateSnapshot before;
        TaskCompletionSource done;
        lock (_gate)
        {
            if (!Accept(revision) || _operation != null || _state.Busy || _state.Phase == "handed-off") return _work;
            before = _state;
            if (action == "download" && (before.Offer == null || before.Phase is not ("available" or "cancelled" or "failed"))) return Task.CompletedTask;
            if (action == "install" && (_staged == null || before.Offer == null ||
                !(before.Phase == "ready" || before.Phase == "failed" && before.FailedAction == "install"))) return Task.CompletedTask;
            operation = _operation = new();
            done = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _work = done.Task;
            _state = before with { Revision = before.Revision + 1, Phase = action switch { "check" => "checking", "download" => "downloading", _ => "installing" },
                Progress = 0, DownloadedBytes = 0, TotalBytes = null, BytesPerSecond = 0, Indeterminate = true,
                Message = action switch { "check" => "正在检查所选渠道…", "download" => "正在下载更新包…", _ => "正在重新校验并启动安装…" }, FailedAction = null,
                Offer = action == "check" ? null : before.Offer };
            if (action != "install") _staged = null;
        }
        Changed?.Invoke();
        string operationId = Guid.NewGuid().ToString("N");
        DiagnosticLog.RecordOperation(OperationSource.Client, "update." + action, OperationResult.Accepted,
            action switch { "check" => "开始检查客户端更新", "download" => "开始下载客户端更新", _ => "开始校验并交接更新安装" }, operationId: operationId);
        _ = RunAsync(action, before, operation, done, operationId);
        return done.Task;
    }

    private async Task RunAsync(string action, ClientUpdateSnapshot before, CancellationTokenSource operation, TaskCompletionSource done, string operationId)
    {
        try
        {
            if (action != "install") await _backend.DiscardAsync().ConfigureAwait(false);
            operation.Token.ThrowIfCancellationRequested();
            if (action == "check")
            {
                var result = await _backend.CheckAsync(before.Channel, operation.Token).ConfigureAwait(false);
                Finish(operation, result.Offer == null ? "current" : "available", result.Message, result.Offer);
            }
            else if (action == "download")
            {
                var progress = new InlineProgress(value => Report(operation, value));
                string path = await _backend.DownloadAsync(before.Offer!, progress, operation.Token).ConfigureAwait(false);
                lock (_gate) { if (!operation.IsCancellationRequested && !_stopping) _staged = path; }
                Finish(operation, "ready", "更新包已通过校验。安装将关闭应用，需单独确认。", before.Offer);
            }
            else
            {
                string path; lock (_gate) path = _staged!;
                await _backend.InstallAsync(before.Offer!, path, operation.Token).ConfigureAwait(false);
                Finish(operation, "handed-off", "安装已启动。请在安装器中完成操作。", before.Offer);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        { Finish(operation, "cancelled", "下载已取消，可重新下载。", before.Offer); }
        catch (Exception ex)
        { Finish(operation, "failed", "操作失败：" + ex.Message, action == "check" ? null : before.Offer, action); }
        finally
        {
            var completed = Snapshot;
            DiagnosticLog.RecordOperation(OperationSource.Client, "update." + action,
                completed.Phase == "failed" ? OperationResult.Failure : completed.Phase is "cancelled" or "stopped" ? OperationResult.Cancelled : OperationResult.Success,
                completed.Message, operationId: operationId, count: false);
            lock (_gate)
            {
                if (ReferenceEquals(_operation, operation)) _operation = null;
                // Stop can race the short interval between Finish and retirement.
                if (_stopping && _state.Phase != "stopped")
                    _state = _state with { Revision = _state.Revision + 1, Phase = "stopped", Offer = null,
                        FailedAction = null, Indeterminate = true, Message = "应用正在退出，后台任务已停止。" };
                operation.Dispose();
            }
            done.TrySetResult();
            Changed?.Invoke();
        }
    }
    private void Report(CancellationTokenSource operation, UpdateDownloadProgress transfer)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_operation, operation) || operation.IsCancellationRequested || _stopping ||
                _state.Phase is not ("downloading" or "verifying")) return;
            int value = transfer.Percent;
            bool verifying = value >= 100;
            int progress = Math.Max(_state.Progress, Math.Clamp(value, 0, 99));
            if (progress == _state.Progress && transfer.Bytes == _state.DownloadedBytes && !verifying) return;
            // Progress does not invalidate a user's cancel command in flight.
            // The revision identifies an operation/offer, not each rendered percent.
            _state = _state with { Phase = verifying ? "verifying" : "downloading", Progress = progress,
                DownloadedBytes = Math.Max(_state.DownloadedBytes, transfer.Bytes), TotalBytes = transfer.TotalBytes,
                BytesPerSecond = double.IsFinite(transfer.BytesPerSecond) ? Math.Max(0, transfer.BytesPerSecond) : 0,
                Indeterminate = value < 0 || verifying,
                Message = verifying ? "下载完成，正在校验完整性、签名与安装内容…" : value < 0 ? "正在下载更新包，总大小未知…" : $"正在下载更新包：{progress}%" };
        }
        Changed?.Invoke();
    }
    private void Finish(CancellationTokenSource operation, string phase, string message, ClientUpdateOffer? offer, string? failed = null)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_operation, operation)) return;
            if (_stopping) { phase = "stopped"; message = "应用正在退出，后台任务已停止。"; offer = null; failed = null; _staged = null; }
            else if (operation.IsCancellationRequested) { phase = "cancelled"; message = "下载已取消，可重新下载。"; _staged = null; }
            _state = _state with { Revision = _state.Revision + 1, Phase = phase, Message = message, Offer = offer,
                Progress = phase == "ready" ? 100 : _state.Progress, Indeterminate = phase != "ready", FailedAction = failed };
        }
    }
    public bool CancelDownload(long revision)
    {
        lock (_gate)
        {
            if (!Accept(revision) || _operation == null || _state.Phase is not ("downloading" or "verifying")) return false;
            _state = _state with { Revision = _state.Revision + 1, Phase = "cancelling", Message = "正在取消下载并清理临时文件…" };
            _operation.Cancel();
        }
        Changed?.Invoke(); return true;
    }
    public async Task<bool> CancelDownloadAndWaitAsync(long revision)
    {
        if (!CancelDownload(revision)) return false;
        Task work;
        lock (_gate) work = _work;
        await work.ConfigureAwait(false);
        return true;
    }

    public Task StopAsync()
    {
        Task work; bool notify = false;
        TaskCompletionSource done;
        lock (_gate)
        {
            if (_stopping) return _work;
            _stopping = true;
            _staged = null;
            bool hadOperation = _operation != null;
            _operation?.Cancel();
            work = _work;
            done = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _work = done.Task;
            if (!hadOperation)
            {
                _state = _state with { Revision = _state.Revision + 1, Phase = "stopped", Offer = null,
                    FailedAction = null, Indeterminate = true, Message = "应用正在退出，后台任务已停止。" };
                notify = true;
            }
        }
        if (notify) Changed?.Invoke();
        _ = RetireAsync(work, done);
        return done.Task;
    }
    private async Task RetireAsync(Task work, TaskCompletionSource done)
    {
        try
        {
            await work.ConfigureAwait(false);
            await _backend.DiscardAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // Preserve locked/unknown files and let exit finish. Never broaden
            // cleanup to another session or an installer already handed off.
            DiagnosticLog.Write("update-stage-cleanup", error.GetType().Name, level: DiagnosticLevel.Warning);
        }
        finally { done.TrySetResult(); }
    }
    private sealed class InlineProgress(Action<UpdateDownloadProgress> report) : IProgress<UpdateDownloadProgress>
    { public void Report(UpdateDownloadProgress value) => report(value); }
}
