using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Threading;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;

namespace Jinnangdai.Core.Plugins;

public sealed record PluginSummary(string Id, string Name, string Version, string Source,
    string Note, string RunAt, string UpdateUrl, long UpdatedAt, bool Enabled);

public class PluginStore
{
    private readonly string _storeDir;
    private readonly string _indexPath;
    private readonly HttpClient _http;
    private readonly object _lock = new();
    private readonly Dictionary<string, (long Length, long LastWriteTicks, long UpdatedAt)> _credentialChecks = new(StringComparer.Ordinal);
    private readonly System.Threading.SemaphoreSlim _installGate = new(1, 1);
    private List<PluginMeta> _plugins = new();
    public string? LastReadError { get; private set; }
    private bool _unreadable;

    public PluginStore(string? storeDir = null) : this(storeDir, null) { }
    internal PluginStore(string? storeDir, HttpClient? client)
    {
        if (string.IsNullOrEmpty(storeDir))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _storeDir = Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "plugins");
        }
        else
        {
            _storeDir = storeDir;
        }

        Directory.CreateDirectory(_storeDir);
        _indexPath = Path.Combine(_storeDir, "index.json");
        _http = client ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(10)
        }) { Timeout = TimeSpan.FromSeconds(20) };
        Load();
    }

    public static PluginMeta ParseHeader(string code)
    {
        var meta = new PluginMeta();
        string header = code.Split(new[] { "// ==/UserScript==" }, StringSplitOptions.None)[0];

        var nameMatch = Regex.Match(header, @"^\/\/\s*@name\s+(.+?)\s*$", RegexOptions.Multiline);
        if (nameMatch.Success) meta.Name = nameMatch.Groups[1].Value.Trim();

        var versionMatch = Regex.Match(header, @"^\/\/\s*@version\s+(\S+)\s*$", RegexOptions.Multiline);
        if (versionMatch.Success) meta.Version = versionMatch.Groups[1].Value.Trim();

        var updateMatch = Regex.Match(header, @"^\/\/\s*@updateURL\s+(\S+)\s*$", RegexOptions.Multiline);
        if (updateMatch.Success) meta.UpdateUrl = updateMatch.Groups[1].Value.Trim();

        var matches = new List<string>();
        foreach (Match m in Regex.Matches(header, @"^\/\/\s*@(match|include)\s+(\S+)\s*$", RegexOptions.Multiline))
        {
            matches.Add(m.Groups[2].Value.Trim());
        }
        meta.Match = matches;

        var connects = new List<string>();
        foreach (Match m in Regex.Matches(header, @"^\/\/\s*@connect\s+(\S+)\s*$", RegexOptions.Multiline))
        {
            connects.Add(m.Groups[1].Value.Trim().ToLowerInvariant());
        }
        meta.Connect = connects;

        meta.Gm = Regex.IsMatch(header, @"^\/\/\s*@grant\s+(?!none\b)\S+", RegexOptions.Multiline);
        string[] Values(string key) => Regex.Matches(header, @"^//\s*@" + key + @"\s+(.+?)\s*$", RegexOptions.Multiline).Select(m => m.Groups[1].Value.Trim()).ToArray();
        meta.Note = Values("description").FirstOrDefault() ?? "";
        meta.Grants = Values("grant").Where(v => v != "none").ToList();
        meta.Exclude = Values("(?:exclude|exclude-match)").ToList();
        meta.Requires = Values("require").ToList();
        meta.Resources = Values("resource").Select(v => v.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)).Where(v => v.Length == 2).ToDictionary(v => v[0], v => v[1]);
        meta.RunAt = Values("run-at").FirstOrDefault() ?? "document-idle";
        if (meta.RunAt is not ("document-start" or "document-end" or "document-idle")) throw new FormatException("不支持的 @run-at：" + meta.RunAt);
        meta.NoFrames = Regex.IsMatch(header, @"^//\s*@noframes\b", RegexOptions.Multiline);
        meta.DownloadUrl = Values("downloadURL").FirstOrDefault() ?? "";
        meta.Code = code;

        return meta;
    }

    public static bool MatchesUrl(IEnumerable<string> patterns, string url)
    {
        string plain = url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            plain = $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}";
        }

        foreach (var pattern in patterns)
        {
            if (pattern == "<all_urls>" && uri?.Scheme is "http" or "https") return true;
            if (pattern.StartsWith('/') && pattern.EndsWith('/') && pattern.Length > 2)
            {
                try { if (Regex.IsMatch(url, pattern[1..^1], RegexOptions.None, TimeSpan.FromMilliseconds(100))) return true; }
                catch (ArgumentException) { } catch (RegexMatchTimeoutException) { }
                continue;
            }
            if (uri != null && pattern.Contains("://*.", StringComparison.Ordinal))
            {
                string basePattern = pattern.Replace("://*.", "://", StringComparison.Ordinal);
                if (MatchesUrl(new[] { basePattern }, url)) return true;
            }
            string regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
            try
            {
                if (Regex.IsMatch(plain, regexPattern, RegexOptions.IgnoreCase) || Regex.IsMatch(url, regexPattern, RegexOptions.IgnoreCase))
                    return true;
            }
            catch { /* ignored */ }
        }
        return false;
    }

    public static string SlugOf(string pathOrUrl)
    {
        string name = Path.GetFileName(pathOrUrl);
        int qIdx = name.IndexOf('?');
        if (qIdx >= 0) name = name[..qIdx];
        name = Regex.Replace(name, @"(?:\.user)?\.js$", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"[^a-zA-Z0-9_-]+", "-").Trim('-');
        return string.IsNullOrEmpty(name) ? "plugin" : name.ToLowerInvariant();
    }

    public List<PluginMeta> List()
    {
        lock (_lock)
        {
            return _plugins.Select(p => JsonSerializer.Deserialize<PluginMeta>(JsonSerializer.Serialize(p))!).ToList();
        }
    }

    // Settings refreshes must not serialize and clone multi-megabyte code and
    // resource strings merely to display a name, version and enabled state.
    public PluginSummary[] ListSummaries()
    {
        lock (_lock) return _plugins.Select(p => new PluginSummary(p.Id, p.Name, p.Version, p.Source,
            p.Note, p.RunAt, p.UpdateUrl, p.UpdatedAt, p.Enabled)).ToArray();
    }

    public async Task<(bool updated, PluginMeta meta, string fromVersion)> InstallAsync(string source, string? preserveId = null, CancellationToken cancellationToken = default)
    {
        await _installGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await InstallCoreAsync(source, preserveId, cancellationToken: cancellationToken); }
        finally { _installGate.Release(); }
    }

    private async Task<(bool updated, PluginMeta meta, string fromVersion)> InstallCoreAsync(string source, string? preserveId = null, string? expectedVersion = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureWritable();
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("请提供 HTTPS 链接或本地 .js 文件。", nameof(source));
        bool fromUrl = Uri.TryCreate(source, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
        string code;
        if (fromUrl)
        {
            if (u!.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo) || u.Port != 443)
                throw new ArgumentException("插件必须使用标准端口的 HTTPS 地址。", nameof(source));
            code = await FetchRemoteScriptAsync(u, cancellationToken);
        }
        else
        {
            if (!string.Equals(Path.GetExtension(source), ".js", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("本地插件文件必须以 .js 结尾。", nameof(source));
            if (!File.Exists(source)) throw new FileNotFoundException("找不到插件文件", source);
            var info = new FileInfo(source);
            if (info.Length is <= 0 or > 16 * 1024 * 1024) throw new InvalidDataException("插件文件为空或超过 16 MB。");
            code = await File.ReadAllTextAsync(source, new UTF8Encoding(false, true), cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(code) || code.Length > 16 * 1024 * 1024)
            throw new FormatException("脚本为空或超过 16 MB。");
        bool hasHeader = code.Contains("// ==UserScript==", StringComparison.Ordinal);
        PluginMeta parsed;
        if (hasHeader)
        {
            if (!code.TrimStart().StartsWith("// ==UserScript==", StringComparison.Ordinal) ||
                !code.Contains("// ==/UserScript==", StringComparison.Ordinal))
                throw new FormatException("不是完整且有效的 user.js 用户脚本头。");
            parsed = ParseHeader(code.TrimStart());
            string header = code[..code.IndexOf("// ==/UserScript==", StringComparison.Ordinal)];
            if (string.IsNullOrWhiteSpace(parsed.Name) || !Regex.IsMatch(header, @"^//\s*@version\s+\S+\s*$", RegexOptions.Multiline))
                throw new FormatException("user.js 头部必须包含 @name 和 @version。");
            if (parsed.UpdateUrl is { Length: > 0 } updateUrl &&
                (!Uri.TryCreate(updateUrl, UriKind.Absolute, out var updateUri) || updateUri.Scheme != Uri.UriSchemeHttps ||
                 updateUri.Port != 443 || !string.IsNullOrEmpty(updateUri.UserInfo)))
                throw new FormatException("脚本更新地址必须使用标准端口的 HTTPS 地址。");
        }
        else
        {
            if (code.Contains("// ==/UserScript==", StringComparison.Ordinal))
                throw new FormatException("用户脚本头不完整。");
            string filename = fromUrl ? Uri.UnescapeDataString(u!.Segments.Last()) : Path.GetFileName(source);
            parsed = new PluginMeta
            {
                Name = Path.GetFileNameWithoutExtension(filename), Version = "1.0.0", Code = code,
                // 自定义脚本只从已识别游戏页的增强脚本入口注入。普通 JS 不授予 GM 权限。
                Match = new List<string>(), Gm = false, Connect = new List<string>(),
                Note = "普通 JavaScript（仅游戏页，无额外 GM 权限）"
            };
        }
        if (expectedVersion != null && parsed.Version != expectedVersion) throw new InvalidDataException("更新描述与下载脚本版本不一致，已保留原版本。");
        var dependencies = new StringBuilder();
        if (parsed.Requires.Count > 16 || parsed.Resources.Count > 16) throw new FormatException("插件依赖或资源过多。");
        const int dependencyLimit = 24 * 1024 * 1024;
        foreach (string required in parsed.Requires)
        {
            dependencies.AppendLine(await FetchRemoteScriptAsync(new Uri(required, UriKind.Absolute), cancellationToken));
            if (dependencies.Length > dependencyLimit) throw new FormatException("插件依赖总大小超过限制。");
        }
        parsed.DependencyCode = dependencies.ToString();
        string? credentialAccess = CustomPluginCredentialPolicy.FindCredentialAccess(CustomPluginCredentialPolicy.ExecutableBody(parsed.Code))
            ?? CustomPluginCredentialPolicy.FindCredentialAccess(parsed.DependencyCode);
        if (credentialAccess != null)
            throw new InvalidDataException($"已拒绝安装：检测到脚本可能读取{credentialAccess}。请移除相关代码后重新导入。");
        foreach (var resource in parsed.Resources)
        {
            byte[] bytes = await FetchRemoteBytesAsync(new Uri(resource.Value, UriKind.Absolute), cancellationToken);
            if ((long)parsed.DependencyCode.Length + parsed.ResourceData.Values.Sum(value => value.Length) + 4L * ((bytes.Length + 2) / 3) > dependencyLimit)
                throw new FormatException("插件依赖总大小超过限制。");
            parsed.ResourceData[resource.Key] = Convert.ToBase64String(bytes);
        }
        string id = preserveId ?? SlugOf(source);
        if (!Regex.IsMatch(id, @"^[a-zA-Z0-9_-]+$")) throw new FormatException("插件 ID 无效。");
        parsed.Id = id;
        if (string.IsNullOrEmpty(parsed.Name)) parsed.Name = id;
        parsed.Source = fromUrl ? source : "文件";
        if (fromUrl && string.IsNullOrEmpty(parsed.UpdateUrl)) parsed.UpdateUrl = source;
        parsed.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        parsed.Enabled = true;

        string scriptPath = Path.Combine(_storeDir, $"{id}.user.js");
        bool isUpdate;
        string fromVersion;
        lock (_lock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var existing = _plugins.FirstOrDefault(p => p.Id == id);
            isUpdate = existing != null;
            fromVersion = existing?.Version ?? string.Empty;
            parsed.Enabled = existing?.Enabled ?? true;
            if (preserveId != null && existing != null)
            {
                parsed.Source = existing.Source;
                if (string.IsNullOrEmpty(parsed.UpdateUrl) || parsed.UpdateUrl == source) parsed.UpdateUrl = existing.UpdateUrl;
                if (string.IsNullOrEmpty(parsed.DownloadUrl)) parsed.DownloadUrl = existing.DownloadUrl;
            }
            var updatedPlugins = _plugins.Where(p => p.Id != id).ToList();
            updatedPlugins.Add(parsed);
            string token = Guid.NewGuid().ToString("N");
            string temporaryScript = scriptPath + "." + token + ".tmp";
            string temporaryIndex = _indexPath + "." + token + ".tmp";
            string backupScript = scriptPath + "." + token + ".bak";
            bool backedUp = false;
            bool installed = false;
            try
            {
                File.WriteAllText(temporaryScript, code, new UTF8Encoding(false));
                string json = JsonSerializer.Serialize(updatedPlugins, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(temporaryIndex, json, new UTF8Encoding(false));
                if (File.Exists(scriptPath))
                {
                    File.Move(scriptPath, backupScript);
                    backedUp = true;
                }
                File.Move(temporaryScript, scriptPath);
                installed = true;
                if (File.Exists(_indexPath)) File.Copy(_indexPath, _indexPath + ".bak", true);
                File.Move(temporaryIndex, _indexPath, true);
                _plugins = updatedPlugins;
                var installedFile = new FileInfo(scriptPath);
                _credentialChecks[id] = (installedFile.Length, installedFile.LastWriteTimeUtc.Ticks, parsed.UpdatedAt);
                if (backedUp) { try { File.Delete(backupScript); } catch { } }
            }
            catch
            {
                if (installed) { try { File.Delete(scriptPath); } catch { } }
                if (backedUp) { try { File.Move(backupScript, scriptPath, true); } catch { } }
                throw;
            }
            finally
            {
                try { File.Delete(temporaryScript); } catch { }
                try { File.Delete(temporaryIndex); } catch { }
            }
        }

        return (isUpdate, parsed, fromVersion);
    }

    private async Task<string> FetchRemoteScriptAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        await using var file = await DownloadPluginAsync(uri, cancellationToken);
        using var reader = new StreamReader(file, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private async Task<byte[]> FetchRemoteBytesAsync(Uri uri, CancellationToken cancellationToken)
    {
        await using var file = await DownloadPluginAsync(uri, cancellationToken);
        byte[] bytes = new byte[file.Length];
        await file.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }

    private async Task<FileStream> DownloadPluginAsync(Uri uri, CancellationToken cancellationToken)
    {
        var folder = Jinnangdai.Common.Runtime.TemporaryWorkspace.Create("plugin-download");
        var path = Path.Combine(folder, "download");
        FileStream? file = null;
        try
        {
            file = new PluginDownloadStream(path);
            await CopyRemoteAsync(uri, file, cancellationToken);
            file.Position = 0;
            return file;
        }
        catch
        {
            if (file != null) await file.DisposeAsync();
            Jinnangdai.Common.Runtime.TemporaryWorkspace.Release(path);
            throw;
        }
    }

    private sealed class PluginDownloadStream(string path) : FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
        FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) Jinnangdai.Common.Runtime.TemporaryWorkspace.Release(Name);
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            Jinnangdai.Common.Runtime.TemporaryWorkspace.Release(Name);
        }
    }

    private async Task CopyRemoteAsync(Uri uri, Stream destination, CancellationToken cancellationToken, int redirects = 0)
    {
        if (redirects > 4 || uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidDataException("插件下载重定向地址不安全。");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            if (response.Headers.Location == null) throw new HttpRequestException("插件服务器返回了无效重定向。");
            await CopyRemoteAsync(new Uri(uri, response.Headers.Location), destination, cancellationToken, redirects + 1);
            return;
        }
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && (length <= 0 || length > 16 * 1024 * 1024))
            throw new InvalidDataException("插件文件为空或超过 16 MB。");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        byte[] chunk = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken)) > 0)
        {
            if (destination.Length + read > 16 * 1024 * 1024) throw new InvalidDataException("插件文件超过 16 MB。");
            await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        if (destination.Length == 0) throw new InvalidDataException("插件文件为空。");
    }

    public void SetEnabled(string id, bool enabled)
    {
        lock (_lock)
        {
            EnsureWritable();
            var plugin = _plugins.FirstOrDefault(p => p.Id == id);
            if (plugin == null) return;
            bool previous = plugin.Enabled;
            plugin.Enabled = enabled;
            try { Save(); } catch { plugin.Enabled = previous; throw; }
        }
    }

    public bool Remove(string id)
    {
        lock (_lock)
        {
            EnsureWritable();
            var previous = _plugins;
            _plugins = previous.Where(p => p.Id != id).ToList();
            if (previous.Count == _plugins.Count) return false;
            try { Save(); } catch { _plugins = previous; throw; }
            _credentialChecks.Remove(id);
            try { File.Delete(Path.Combine(_storeDir, id + ".user.js")); } catch { }
            return true;
        }
    }

    public void PreflightCredentialAccess(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            bool disabledUnsafePlugin = false;
            foreach (var plugin in _plugins.Where(plugin => plugin.Enabled).ToArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = Path.Combine(_storeDir, $"{plugin.Id}.user.js");
                try
                {
                    if (!File.Exists(path)) continue;
                    var info = new FileInfo(path);
                    var fingerprint = (info.Length, info.LastWriteTimeUtc.Ticks, plugin.UpdatedAt);
                    if (_credentialChecks.TryGetValue(plugin.Id, out var checkedVersion) && checkedVersion == fingerprint) continue;

                    string code = File.ReadAllText(path);
                    string? credentialAccess = CustomPluginCredentialPolicy.FindCredentialAccess(CustomPluginCredentialPolicy.ExecutableBody(code))
                        ?? CustomPluginCredentialPolicy.FindCredentialAccess(plugin.DependencyCode);
                    if (credentialAccess != null)
                    {
                        BlockPluginForCredentialAccess(plugin, credentialAccess);
                        disabledUnsafePlugin = true;
                    }
                    else _credentialChecks[plugin.Id] = fingerprint;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch
                {
                    // If source cannot be checked, do not inject a cached older copy.
                    BlockPluginForCredentialAccess(plugin, "组件无法完成安全检查");
                    disabledUnsafePlugin = true;
                }
            }

            if (disabledUnsafePlugin)
            {
                try { Save(); }
                catch { /* The in-memory disable still blocks injection in this process. */ }
            }
        }
    }

    public async Task<(bool updated, PluginMeta meta, string fromVersion)> UpdateAsync(string id, CancellationToken cancellationToken = default)
    {
        await _installGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
        var plugin = List().Single(p => p.Id == id);
        if (string.IsNullOrEmpty(plugin.UpdateUrl)) throw new InvalidOperationException("此插件没有更新地址，请重新导入。");
        string code = await FetchRemoteScriptAsync(new Uri(plugin.UpdateUrl), cancellationToken);
        var metadata = ParseHeader(code);
        if (!Scripting.RuntimePayloadStore.IsNewer(metadata.Version, plugin.Version)) return (false, plugin, plugin.Version);
        string download = !string.IsNullOrEmpty(metadata.DownloadUrl) ? metadata.DownloadUrl : !string.IsNullOrEmpty(plugin.DownloadUrl) ? plugin.DownloadUrl : plugin.Source;
        if (!download.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) download = plugin.UpdateUrl;
        return await InstallCoreAsync(download, id, metadata.Version, cancellationToken);
        }
        finally { _installGate.Release(); }
    }

    public Dictionary<string, PluginMeta> GetStartupRecords()
    {
        lock (_lock)
        {
            var dict = new Dictionary<string, PluginMeta>();
            bool disabledUnsafePlugin = false;
            foreach (var p in _plugins.Where(x => x.Enabled).ToArray())
            {
                string file = Path.Combine(_storeDir, $"{p.Id}.user.js");
                if (!File.Exists(file))
                {
                    BlockPluginForCredentialAccess(p, "组件脚本文件缺失");
                    disabledUnsafePlugin = true;
                    continue;
                }
                try
                {
                    p.Code = File.ReadAllText(file);
                    var fileInfo = new FileInfo(file);
                    var fingerprint = (fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, p.UpdatedAt);
                    if (!_credentialChecks.TryGetValue(p.Id, out var checkedVersion) || checkedVersion != fingerprint)
                    {
                        string? credentialAccess = CustomPluginCredentialPolicy.FindCredentialAccess(CustomPluginCredentialPolicy.ExecutableBody(p.Code))
                            ?? CustomPluginCredentialPolicy.FindCredentialAccess(p.DependencyCode);
                        if (credentialAccess != null)
                        {
                            BlockPluginForCredentialAccess(p, credentialAccess);
                            disabledUnsafePlugin = true;
                            continue;
                        }
                        _credentialChecks[p.Id] = fingerprint;
                    }
                    // Older indexes predate userscript timing/grant support. Rebuild declarations
                    // from the authoritative installed script, retaining prepared resource bytes.
                    var declarations = ParseHeader(p.Code);
                    bool userScript = p.Code.Contains("// ==UserScript==", StringComparison.Ordinal);
                    p.Match = userScript ? declarations.Match : new();
                    p.Exclude = declarations.Exclude; p.RunAt = declarations.RunAt;
                    p.NoFrames = declarations.NoFrames; p.Grants = declarations.Grants;
                    p.Connect = declarations.Connect; p.Requires = declarations.Requires;
                    p.Resources = declarations.Resources;
                    dict[p.Id] = p;
                }
                catch (Exception ex)
                {
                    BlockPluginForCredentialAccess(p, "组件读取或解析失败（" + ex.GetType().Name + "）");
                    disabledUnsafePlugin = true;
                }
            }
            if (disabledUnsafePlugin)
            {
                try { Save(); }
                catch { /* The in-memory disable still blocks this process from injecting it. */ }
            }
            return dict;
        }
    }

    private static void BlockPluginForCredentialAccess(PluginMeta plugin, string reason)
    {
        plugin.Enabled = false;
        if (plugin.Note.StartsWith(CustomPluginCredentialPolicy.BlockedNotePrefix, StringComparison.Ordinal)) return;
        plugin.Note = CustomPluginCredentialPolicy.BlockedNotePrefix + reason +
            (string.IsNullOrWhiteSpace(plugin.Note) ? string.Empty : "；原说明：" + plugin.Note);
    }

    private void Load()
    {
        lock (_lock)
        {
            foreach (string path in new[] { _indexPath, _indexPath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    string json = File.ReadAllText(path);
                    _plugins = JsonSerializer.Deserialize<List<PluginMeta>>(json) ?? new();
                    if (_plugins.Count > 1000 || _plugins.Any(p => !Regex.IsMatch(p.Id, @"^[a-zA-Z0-9_-]+$"))) throw new InvalidDataException("插件索引无效");
                    if (path != _indexPath) LastReadError = "自定义插件清单已从备份恢复";
                    return;
                }
                catch { LastReadError = "自定义插件清单无法读取，请保留用户数据并修复。"; }
            }
            _plugins = new();
            _unreadable = LastReadError != null;
        }
    }

    private void EnsureWritable()
    {
        if (_unreadable) throw new InvalidDataException(LastReadError);
    }

    private void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(_plugins, new JsonSerializerOptions { WriteIndented = true });
            string tmp = $"{_indexPath}.tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(_indexPath)) File.Copy(_indexPath, _indexPath + ".bak", true);
            File.Move(tmp, _indexPath, true);
        }
        catch { throw; }
    }
}
