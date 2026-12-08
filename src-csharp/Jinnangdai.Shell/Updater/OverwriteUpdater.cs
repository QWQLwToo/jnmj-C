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

public class OverwriteUpdater
{
    private readonly GitHubUpdateService _gitHubService;
    private readonly string _installDir;

    public OverwriteUpdater(string? installDir = null, GitHubUpdateService? gitHubService = null)
    {
        _installDir = installDir ?? Jinnangdai.Common.Security.RuntimeCachePreparer.InstallationDirectory;
        _gitHubService = gitHubService ?? new GitHubUpdateService();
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
            ReleaseNotes = ghRes.ReleaseNotes,
            IsInstaller = ghRes.IsInstaller,
            ErrorMessage = ghRes.ErrorMessage
        };
    }

    public async Task<string> DownloadAndStageUpdateAsync(string downloadUrl, string expectedSha256 = "", IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.IsTrial)
            throw new InvalidOperationException("试用版已停用客户端覆盖更新，请下载新的试用包。");
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var downloadUri))
            throw new InvalidDataException("更新下载地址无效。");
        string stagingDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "staging");
        Directory.CreateDirectory(stagingDir);

        bool isExe = downloadUri.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        string packagePath = await _gitHubService.DownloadAssetAsync(downloadUrl, stagingDir,
            isExe ? "Jinnangdai_Setup_Update.exe" : "update_package.zip", progress, cancellationToken);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.IsNullOrEmpty(expectedSha256))
            {
                using var sha = SHA256.Create();
                using var fs = File.OpenRead(packagePath);
                byte[] hash = sha.ComputeHash(fs);
                string hex = Convert.ToHexString(hash).ToLowerInvariant();
                if (!string.Equals(hex, expectedSha256.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("更新包校验失败：SHA-256 不一致！");
            }
        }
        catch
        {
            try { File.Delete(packagePath); } catch { }
            throw;
        }

        if (isExe)
        {
            return packagePath;
        }

        // 若为压缩包，解压到 extracted
        cancellationToken.ThrowIfCancellationRequested();
        string extractedDir = Path.Combine(stagingDir, "extracted");
        if (Directory.Exists(extractedDir)) Directory.Delete(extractedDir, true);
        Directory.CreateDirectory(extractedDir);

        ZipFile.ExtractToDirectory(packagePath, extractedDir, true);
        cancellationToken.ThrowIfCancellationRequested();
        InstallPayloadPolicy.ValidateDirectory(extractedDir);
        if (File.Exists(Path.Combine(extractedDir, ReleasePackage.ManifestName))) ReleasePackage.Validate(extractedDir);

        return packagePath;
    }

    public void ApplyOverwriteUpdateAndRestart(string? installerPath = null)
    {
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.IsTrial)
            throw new InvalidOperationException("试用版已停用客户端覆盖更新。");
        if (!string.IsNullOrEmpty(installerPath) && installerPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(installerPath))
        {
            GitHubUpdateService.LaunchInstallerAndExit(installerPath, silent: false);
            return;
        }

        string stagingDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "staging");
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

        Process.Start(psi);
        _ = Jinnangdai.Common.Runtime.ClientShutdown.RequestAsync();
    }
}
