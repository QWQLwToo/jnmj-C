using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Services;
using Jinnangdai.Common;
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
    private static readonly HashSet<string> AllowedUpdateHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com", "objects.githubusercontent.com", "sh-sgs.net"
    };
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    private readonly GitHubUpdateService _gitHubService;
    private readonly string _installDir;

    public OverwriteUpdater(string? installDir = null)
    {
        _installDir = installDir ?? AppDomain.CurrentDomain.BaseDirectory;
        _gitHubService = new GitHubUpdateService(Http);
    }

    public async Task<UpdateCheckResult> CheckUpdateAsync(string manifestUrl = "https://sh-sgs.net/script/jinnangdai.micro.json")
    {
        string currentVer = SettingsService.Instance.ClientVersion;
        var result = new UpdateCheckResult
        {
            CurrentVersion = currentVer,
            LatestVersion = currentVer
        };

        // 1. 优先请求已授权的 GitHub 官方 Releases 仓库
        try
        {
            var ghRes = await _gitHubService.CheckForUpdatesAsync(currentVer);
            if (ghRes.HasUpdate && !string.IsNullOrEmpty(ghRes.DownloadUrl))
            {
                result.HasUpdate = true;
                result.LatestVersion = ghRes.LatestVersion;
                result.DownloadUrl = ghRes.DownloadUrl;
                result.ReleaseNotes = ghRes.ReleaseNotes;
                result.IsInstaller = ghRes.IsInstaller;
                return result;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[UpdateCheck] GitHub Releases 检查未命中或连接受阻: {ex.Message}");
        }

        // 2. 回退检查常规 CDN 清单
        try
        {
            if (!Uri.TryCreate(manifestUrl, UriKind.Absolute, out var manifestUri) || !IsAllowedUpdateUri(manifestUri))
            {
                result.ErrorMessage = "更新清单地址不受信任";
                return result;
            }
            string url = manifestUrl.Contains('?') ? $"{manifestUrl}&t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" : $"{manifestUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            string json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("shell", out var shellProp))
            {
                string latest = shellProp.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
                result.LatestVersion = latest;

                if (shellProp.TryGetProperty("downloadUrl", out var dl))
                    result.DownloadUrl = dl.GetString() ?? "";

                if (shellProp.TryGetProperty("asar", out var asar) && asar.TryGetProperty("sha256", out var sha))
                    result.Sha256 = sha.GetString() ?? "";

                if (AppVersion.TryParse(latest, out var candVer) && AppVersion.TryParse(result.CurrentVersion, out var curVer))
                {
                    if (curVer.CanUpdateTo(candVer))
                    {
                        result.HasUpdate = true;
                    }
                }
                else if (!string.IsNullOrEmpty(latest) && string.Compare(latest, result.CurrentVersion, StringComparison.OrdinalIgnoreCase) > 0)
                {
                    result.HasUpdate = true;
                }
            }
        }
        catch (Exception ex)
        {
            result.ErrorMessage = ex.Message;
            Debug.WriteLine($"[UpdateCheck] 清单回退检查失败: {ex.Message}");
        }

        return result;
    }

    public async Task<string> DownloadAndStageUpdateAsync(string downloadUrl, string expectedSha256 = "", IProgress<int>? progress = null)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var downloadUri) || !IsAllowedUpdateUri(downloadUri))
            throw new InvalidDataException("更新下载地址不受信任。");
        string stagingDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "staging");
        Directory.CreateDirectory(stagingDir);

        bool isExe = downloadUrl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        string packagePath = Path.Combine(stagingDir, isExe ? "Jinnangdai_Setup_Update.exe" : "update_package.bin");
        string tempPath = packagePath + ".tmp";

        try
        {
            using (var response = await Http.GetAsync(downloadUri, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long totalBytes = response.Content.Headers.ContentLength ?? -1;
                if (totalBytes > 1024L * 1024 * 1024) throw new InvalidDataException("更新包超过 1 GiB 限制。");
                using var stream = await response.Content.ReadAsStreamAsync();
                using var fs = File.Create(tempPath);

                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    totalRead += read;
                    if (totalRead > 1024L * 1024 * 1024) throw new InvalidDataException("更新包超过 1 GiB 限制。");
                    await fs.WriteAsync(buffer.AsMemory(0, read));
                    if (totalBytes > 0) progress?.Report((int)((totalRead * 100) / totalBytes));
                }
            }
            File.Move(tempPath, packagePath, true);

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
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }

        if (isExe)
        {
            return packagePath;
        }

        // 若为压缩包，解压到 extracted
        string extractedDir = Path.Combine(stagingDir, "extracted");
        if (Directory.Exists(extractedDir)) Directory.Delete(extractedDir, true);
        Directory.CreateDirectory(extractedDir);

        ZipFile.ExtractToDirectory(packagePath, extractedDir, true);
        InstallPayloadPolicy.ValidateDirectory(extractedDir);

        return packagePath;
    }

    private static bool IsAllowedUpdateUri(Uri uri)
    {
        return uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            AllowedUpdateHosts.Any(host => uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
    }

    public void ApplyOverwriteUpdateAndRestart(string? installerPath = null)
    {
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
        Environment.Exit(0);
    }
}
