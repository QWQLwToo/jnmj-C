using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Services;
using Jinnangdai.Common;
using Jinnangdai.Common.Models;
using Jinnangdai.Common.Installation;

namespace Jinnangdai.Shell.Updater;

public class UpdateCheckResult
{
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = ClientVersionInfo.RawVersion;
    public string LatestVersion { get; set; } = ClientVersionInfo.RawVersion;
    public string DownloadUrl { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public bool IsInstaller { get; set; }
    public string LocalDownloadedPath { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
}

public class OverwriteUpdater : IClientUpdateBackend
{
    private readonly GitHubUpdateService _gitHubService;
    private readonly string _installDir;
    private readonly string _stagingDir;
    private string? _stagedPath, _stagedHash;
    private bool _handedOff;

    public OverwriteUpdater(string? installDir = null, GitHubUpdateService? gitHubService = null)
    {
        _installDir = installDir ?? Jinnangdai.Common.Security.RuntimeCachePreparer.InstallationDirectory;
        _gitHubService = gitHubService ?? new GitHubUpdateService();
        _stagingDir = Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LocalRoot,
            "staging", "session-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N"));
    }

    public async Task<UpdateCheckResult> CheckUpdateAsync(
        ClientUpdateChannel updateChannel = ClientUpdateChannel.Stable,
        CancellationToken cancellationToken = default)
    {
        string currentVer = ClientVersionInfo.RawVersion;
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.IsTrial)
            return new UpdateCheckResult { ReleaseNotes = "A / B 试用版采用独立数据目录，请通过新的试用包更新；当前版本不执行客户端覆盖更新。" };

        // 客户端仅接收官方 GitHub Release，避免旧 CDN 清单混入其他技术栈或更新渠道。
        var ghRes = await _gitHubService.CheckForUpdatesAsync(currentVer, updateChannel, cancellationToken: cancellationToken);
        return new UpdateCheckResult
        {
            HasUpdate = ghRes.HasUpdate,
            CurrentVersion = ghRes.CurrentVersion,
            LatestVersion = ghRes.LatestVersion,
            DownloadUrl = ghRes.DownloadUrl,
            Sha256 = ghRes.Sha256,
            ReleaseNotes = ghRes.ReleaseNotes,
            IsInstaller = ghRes.IsInstaller,
            ErrorMessage = ghRes.ErrorMessage
        };
    }

    public async Task<string> DownloadAndStageUpdateAsync(string downloadUrl, string expectedSha256 = "", IProgress<int>? progress = null, CancellationToken cancellationToken = default,
        IProgress<UpdateDownloadProgress>? transferProgress = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.IsTrial)
            throw new InvalidOperationException("试用版已停用客户端覆盖更新，请下载新的试用包。");
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var downloadUri))
            throw new InvalidDataException("更新下载地址无效。");
        if (expectedSha256.Length != 64 || !System.Linq.Enumerable.All(expectedSha256, Uri.IsHexDigit))
            throw new InvalidDataException("官方 Release 未提供有效 SHA-256，已阻止下载与安装。");
        _stagedPath = _stagedHash = null;
        string stagingDir = _stagingDir;
        Directory.CreateDirectory(stagingDir);

        bool isExe = downloadUri.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        string packagePath = await _gitHubService.DownloadAssetAsync(downloadUrl, stagingDir,
            isExe ? "Jinnangdai_Setup_Update.exe" : "update_package.zip", progress, cancellationToken, transferProgress,
            expectedSha256: expectedSha256);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Run(() => ValidatePackage(packagePath, expectedSha256, isExe, cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _stagedPath = packagePath; _stagedHash = expectedSha256;
            return packagePath;
        }
        catch
        {
            try { File.Delete(packagePath); } catch { }
            try { string extracted = Path.Combine(_stagingDir, "extracted"); if (Directory.Exists(extracted)) Directory.Delete(extracted, true); } catch { }
            throw;
        }

    }

    private void ValidatePackage(string packagePath, string expectedSha256, bool isExe, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        UpdatePackageTrust.VerifyHash(packagePath, expectedSha256);
        string installed = Path.Combine(_installDir, "Jinnangdai.Client.exe");
        if (isExe) { UpdatePackageTrust.VerifyPublisher(packagePath, installed); return; }
        // Rebuild extracted content from the verified archive on every install attempt.
        string extractedDir = Path.Combine(_stagingDir, "extracted");
        if (Directory.Exists(extractedDir)) Directory.Delete(extractedDir, true);
        Directory.CreateDirectory(extractedDir);

        ZipFile.ExtractToDirectory(packagePath, extractedDir, true);
        token.ThrowIfCancellationRequested();
        InstallPayloadPolicy.ValidateDirectory(extractedDir);
        if (!File.Exists(Path.Combine(extractedDir, ReleasePackage.ManifestName))) throw new InvalidDataException("更新包缺少完整性清单。");
        ReleasePackage.Validate(extractedDir);
        UpdatePackageTrust.VerifyPublisher(Path.Combine(extractedDir, "Jinnangdai.Client.exe"), installed);
    }

    public void ApplyOverwriteUpdateAndRestart(string? installerPath = null, CancellationToken cancellationToken = default)
    {
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.IsTrial)
            throw new InvalidOperationException("试用版已停用客户端覆盖更新。");
        if (_stagedPath == null || _stagedHash == null) throw new InvalidOperationException("尚无通过校验的更新包。");
        bool isExe = _stagedPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        if (isExe && !string.Equals(installerPath, _stagedPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("安装路径与已校验更新包不一致。");
        using var packageLock = new FileStream(_stagedPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        ValidatePackage(_stagedPath, _stagedHash, isExe, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.IsNullOrEmpty(installerPath) && installerPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(installerPath))
        {
            GitHubUpdateService.LaunchInstallerAndExit(installerPath, silent: false);
            _handedOff = true;
            return;
        }

        string stagingDir = _stagingDir;
        string extractedDir = Path.Combine(stagingDir, "extracted");
        string cmdPath = Path.Combine(stagingDir, "apply_overwrite.cmd");
        InstallPayloadPolicy.ValidateSeparateDirectories(extractedDir, _installDir);
        InstallPayloadPolicy.ValidateDirectory(extractedDir);
        if (File.Exists(Path.Combine(extractedDir, ReleasePackage.ManifestName))) ReleasePackage.Validate(extractedDir);

        ReleasePackage.PreflightTarget(_installDir, extractedDir);
        string legacyUiManifest = Path.Combine(stagingDir, "legacy-ui-manifest.json");
        string installedManifest = Path.Combine(_installDir, ReleasePackage.ManifestName);
        if (File.Exists(installedManifest)) File.Copy(installedManifest, legacyUiManifest, true);
        string currentPid = Environment.ProcessId.ToString();
        string currentExe = Path.Combine(_installDir, "Jinnangdai.exe");

        string script = $@"@echo off
chcp 65001 >nul
title 正在应用覆盖更新...
echo 正在等待原程序安全退出...

:wait_loop
timeout /t 1 /nobreak >nul
tasklist /fi ""PID eq {currentPid}"" 2>nul | find ""{currentPid}"" >nul
if not errorlevel 1 goto wait_loop

echo 正在覆盖更新文件...
xcopy /y /e /q ""{extractedDir}\*"" ""{_installDir}\""
if errorlevel 1 (
  echo 更新未完成，请重新运行安装器。原用户数据仍保留。
  pause
  exit /b 1
)

""{Path.Combine(_installDir, "Jinnangdai.Client.exe")}"" --migrate-install-assets --legacy-ui-manifest ""{legacyUiManifest}""
if errorlevel 1 exit /b 1

echo 启动新版本程序...
start """" ""{currentExe}""
exit
";
        File.WriteAllText(cmdPath, script, System.Text.Encoding.UTF8);

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{cmdPath}\"",
            UseShellExecute = true,
            CreateNoWindow = true
        };

        cancellationToken.ThrowIfCancellationRequested();
        if (Process.Start(psi) == null) throw new InvalidOperationException("覆盖更新进程未能启动，请重试。");
        _handedOff = true;
        _ = Jinnangdai.Common.Runtime.ClientShutdown.RequestAsync();
    }

    Task IClientUpdateBackend.DiscardAsync() => Task.Run(() =>
    {
        if (_handedOff) return; // Installer/portable worker still owns these files.
        _stagedPath = _stagedHash = null;
        string root = Path.GetFullPath(_stagingDir);
        string parent = Path.GetFullPath(Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LocalRoot, "staging"));
        if (!string.Equals(Path.GetDirectoryName(root), parent, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(root).StartsWith("session-" + Environment.ProcessId + "-", StringComparison.Ordinal))
            throw new InvalidDataException("更新暂存目录归属无效。");
        if (!Directory.Exists(root)) return;
        // Validate the entire tree before removing anything. Unknown links are
        // preserved for diagnosis; no glob or process-wide staging sweep.
        string? ancestor = root;
        while (ancestor != null)
        {
            if ((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("更新暂存目录不能包含链接。");
            ancestor = Path.GetDirectoryName(ancestor);
        }
        var pending = new Stack<string>(); pending.Push(root);
        while (pending.TryPop(out string? folder))
        foreach (string item in Directory.EnumerateFileSystemEntries(folder))
        {
            var attributes = File.GetAttributes(item);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("更新暂存目录不能包含链接。");
            if ((attributes & FileAttributes.Directory) != 0) pending.Push(item);
        }
        Directory.Delete(root, recursive: true);
    });

    async Task<ClientUpdateCheck> IClientUpdateBackend.CheckAsync(ClientUpdateChannel channel, CancellationToken token)
    {
        var result = await CheckUpdateAsync(channel, token);
        if (!string.IsNullOrWhiteSpace(result.ErrorMessage)) throw new InvalidOperationException(result.ErrorMessage);
        return new(result.HasUpdate ? new(result.LatestVersion, result.DownloadUrl, result.Sha256, result.ReleaseNotes, result.IsInstaller) : null,
            result.HasUpdate ? $"发现新版本 {result.LatestVersion}，可下载并校验。" : string.IsNullOrWhiteSpace(result.ReleaseNotes) ? "所选渠道暂无更高的可用版本。" : result.ReleaseNotes);
    }
    Task<string> IClientUpdateBackend.DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token)
        => DownloadAndStageUpdateAsync(offer.Url, offer.Sha256, cancellationToken: token, transferProgress: progress);
    Task IClientUpdateBackend.InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token)
        => Task.Run(() => { token.ThrowIfCancellationRequested(); ApplyOverwriteUpdateAndRestart(offer.Installer ? path : null, token); }, token);
}
