using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Common;
using Jinnangdai.Core.Models;

namespace Jinnangdai.Core.Services;

public class GitHubUpdateResult
{
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = ClientVersionInfo.RawVersion;
    public string LatestVersion { get; set; } = ClientVersionInfo.RawVersion;
    public string ReleaseTitle { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public bool IsInstaller { get; set; }
    public long FileSize { get; set; }
    public bool IsPreRelease { get; set; }
    public string? ErrorMessage { get; set; }
}

public class GitHubUpdateService
{
    public const string DefaultOwner = "Clarrycy";
    public const string DefaultRepo = "jinnangmiaoji";

    private readonly HttpClient _httpClient;

    public GitHubUpdateService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Jinnangdai-Client/1.0 (Windows NT 10.0; Win64; x64)");
        }
    }

    public async Task<GitHubUpdateResult> CheckForUpdatesAsync(
        string currentVersionStr,
        string owner = DefaultOwner,
        string repo = DefaultRepo,
        CancellationToken cancellationToken = default)
    {
        var currentVer = AppVersion.Parse(currentVersionStr);
        var result = new GitHubUpdateResult
        {
            CurrentVersion = currentVer.ToString()
        };

        try
        {
            string url = $"https://api.github.com/repos/{owner}/{repo}/releases";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Accept.ParseAdd("application/vnd.github.v3+json");

            using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                result.ErrorMessage = $"GitHub API 响应失败: {resp.StatusCode}";
                return result;
            }

            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                result.ErrorMessage = "GitHub API 返回数据格式不符";
                return result;
            }

            var candidates = new List<(AppVersion Version, JsonElement ReleaseElem)>();

            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                bool isDraft = elem.TryGetProperty("draft", out var dProp) && dProp.GetBoolean();
                if (isDraft) continue;

                string tag = elem.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() ?? "" : "";
                string title = elem.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? "" : "";
                string verToParse = !string.IsNullOrWhiteSpace(tag) ? tag : title;

                if (AppVersion.TryParse(verToParse, out var candVer))
                {
                    if (currentVer.CanUpdateTo(candVer))
                    {
                        candidates.Add((candVer, elem.Clone()));
                    }
                }
            }

            if (!candidates.Any())
            {
                result.HasUpdate = false;
                result.LatestVersion = currentVer.ToString();
                return result;
            }

            // 排序选取最高匹配版本
            var best = candidates.OrderByDescending(c => c.Version).First();
            var targetVer = best.Version;
            var targetElem = best.ReleaseElem;

            result.HasUpdate = true;
            result.LatestVersion = targetVer.ToString();
            result.ReleaseTitle = targetElem.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? targetVer.ToString() : targetVer.ToString();
            result.ReleaseNotes = targetElem.TryGetProperty("body", out var bProp) ? bProp.GetString() ?? "" : "";
            result.IsPreRelease = targetVer.IsPreRelease;

            // 优先解析 Installer 安装包 (.exe)，其次解析便携压缩包 (.zip)
            if (targetElem.TryGetProperty("assets", out var assetsElem) && assetsElem.ValueKind == JsonValueKind.Array)
            {
                JsonElement? chosenAsset = null;
                bool isExe = false;

                foreach (var asset in assetsElem.EnumerateArray())
                {
                    string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    if (aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        chosenAsset = asset;
                        isExe = true;
                        break;
                    }
                }

                if (chosenAsset == null)
                {
                    foreach (var asset in assetsElem.EnumerateArray())
                    {
                        string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                        if (aName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            chosenAsset = asset;
                            isExe = false;
                            break;
                        }
                    }
                }

                if (chosenAsset.HasValue)
                {
                    result.AssetName = chosenAsset.Value.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    result.DownloadUrl = chosenAsset.Value.TryGetProperty("browser_download_url", out var dl) ? dl.GetString() ?? "" : "";
                    result.FileSize = chosenAsset.Value.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
                    result.IsInstaller = isExe;
                }
            }
        }
        catch (Exception ex)
        {
            result.ErrorMessage = ex.Message;
        }

        return result;
    }

    public async Task<string> DownloadAssetAsync(
        string downloadUrl,
        string targetDirectory,
        string? fileName = null,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var target) || !IsDownloadUri(target))
            throw new InvalidDataException("更新下载地址必须是受支持的 GitHub HTTPS 地址");
        string name = !string.IsNullOrEmpty(fileName) ? fileName : Path.GetFileName(target.AbsolutePath);
        if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException("更新文件名无效");
        string directory = Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(directory);
        string savePath = Path.Combine(directory, name);
        string temporary = savePath + "." + Guid.NewGuid().ToString("N") + ".partial";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        HttpResponseMessage? response = null;
        try
        {
            for (int hop = 0; ; hop++)
            {
                if (hop > 5) throw new HttpRequestException("更新下载重定向次数过多");
                response = await _httpClient.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (response.RequestMessage?.RequestUri is { } final && !IsDownloadUri(final)) throw new HttpRequestException("更新被重定向到不支持的地址");
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) break;
                var location = response.Headers.Location ?? throw new HttpRequestException("更新重定向缺少地址");
                target = new Uri(target, location);
                if (!IsDownloadUri(target)) throw new HttpRequestException("更新被重定向到不支持的地址");
                response.Dispose(); response = null;
            }
            response.EnsureSuccessStatusCode();
            long expected = response.Content.Headers.ContentLength ?? -1;
            const long limit = 1024L * 1024 * 1024;
            if (expected == 0 || expected > limit) throw new InvalidDataException("更新文件大小无效");
            using var source = await response.Content.ReadAsStreamAsync(deadline.Token);
            long received = 0;
            await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(), deadline.Token)) > 0)
                {
                    received += read;
                    if (received > limit) throw new InvalidDataException("更新文件超过大小限制");
                    await destination.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
                    if (expected > 0) progress?.Report((int)Math.Min(99, received * 100 / expected));
                }
                if (received == 0 || (expected >= 0 && expected != received)) throw new InvalidDataException("更新文件下载不完整，请重试");
                await destination.FlushAsync(deadline.Token);
            }
            File.Move(temporary, savePath, true);
            progress?.Report(100);
            return savePath;
        }
        finally { response?.Dispose(); try { File.Delete(temporary); } catch { } }
    }

    private static bool IsDownloadUri(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) &&
        uri.Host is "github.com" or "api.github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";

    public static void LaunchInstallerAndExit(string installerPath, bool silent = true)
    {
        if (!File.Exists(installerPath))
        {
            throw new FileNotFoundException("更新安装程序未找到", installerPath);
        }

        string args = silent ? "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART" : "";
        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = args,
            UseShellExecute = true
        };

        if (Process.Start(psi) == null) throw new InvalidOperationException("更新安装程序未能启动，请重试");
        Environment.Exit(0);
    }
}
