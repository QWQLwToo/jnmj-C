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
using Jinnangdai.Common.Models;

namespace Jinnangdai.Core.Plugins;

public class PluginStore
{
    private readonly string _storeDir;
    private readonly string _indexPath;
    private readonly HttpClient _http;
    private readonly object _lock = new();
    private List<PluginMeta> _plugins = new();

    public PluginStore(string? storeDir = null)
    {
        if (string.IsNullOrEmpty(storeDir))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _storeDir = Path.Combine(appData, "jinnangdai-micro", "plugins");
        }
        else
        {
            _storeDir = storeDir;
        }

        Directory.CreateDirectory(_storeDir);
        _indexPath = Path.Combine(_storeDir, "index.json");
        _http = new HttpClient(new SocketsHttpHandler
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
            return _plugins.Select(p => new PluginMeta
            {
                Id = p.Id,
                Name = p.Name,
                Version = p.Version,
                Source = p.Source,
                UpdateUrl = p.UpdateUrl,
                UpdatedAt = p.UpdatedAt,
                Enabled = p.Enabled,
                Builtin = p.Builtin,
                Note = p.Note,
                Gm = p.Gm,
                Match = new List<string>(p.Match),
                Connect = new List<string>(p.Connect)
            }).ToList();
        }
    }

    public async Task<(bool updated, PluginMeta meta, string fromVersion)> InstallAsync(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("请提供 HTTPS 链接或本地 .js 文件。", nameof(source));
        bool fromUrl = Uri.TryCreate(source, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
        string code;
        if (fromUrl)
        {
            if (u!.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo) || u.Port != 443)
                throw new ArgumentException("插件必须使用标准端口的 HTTPS 地址。", nameof(source));
            code = await FetchRemoteScriptAsync(u);
        }
        else
        {
            if (!string.Equals(Path.GetExtension(source), ".js", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("本地插件文件必须以 .js 结尾。", nameof(source));
            if (!File.Exists(source)) throw new FileNotFoundException("找不到插件文件", source);
            var info = new FileInfo(source);
            if (info.Length is <= 0 or > 16 * 1024 * 1024) throw new InvalidDataException("插件文件为空或超过 16 MB。");
            code = await File.ReadAllTextAsync(source, new UTF8Encoding(false, true));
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
                Match = new List<string> { "*" }, Gm = false, Connect = new List<string>(),
                Note = "普通 JavaScript（仅游戏页，无额外 GM 权限）"
            };
        }
        string id = SlugOf(source);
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
            var existing = _plugins.FirstOrDefault(p => p.Id == id);
            isUpdate = existing != null;
            fromVersion = existing?.Version ?? string.Empty;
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
                File.Move(temporaryIndex, _indexPath, true);
                _plugins = updatedPlugins;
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

    private async Task<string> FetchRemoteScriptAsync(Uri uri, int redirects = 0)
    {
        if (redirects > 4 || uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidDataException("插件下载重定向地址不安全。");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            if (response.Headers.Location == null) throw new HttpRequestException("插件服务器返回了无效重定向。");
            return await FetchRemoteScriptAsync(new Uri(uri, response.Headers.Location), redirects + 1);
        }
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && (length <= 0 || length > 16 * 1024 * 1024))
            throw new InvalidDataException("插件文件为空或超过 16 MB。");
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory())) > 0)
        {
            if (buffer.Length + read > 16 * 1024 * 1024) throw new InvalidDataException("插件文件超过 16 MB。");
            await buffer.WriteAsync(chunk.AsMemory(0, read));
        }
        return new UTF8Encoding(false, true).GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    public void SetEnabled(string id, bool enabled)
    {
        lock (_lock)
        {
            var p = _plugins.FirstOrDefault(x => x.Id == id);
            if (p != null)
            {
                p.Enabled = enabled;
                Save();
            }
        }
    }

    public bool Remove(string id)
    {
        lock (_lock)
        {
            int idx = _plugins.FindIndex(x => x.Id == id);
            if (idx >= 0)
            {
                _plugins.RemoveAt(idx);
                string file = Path.Combine(_storeDir, $"{id}.user.js");
                if (File.Exists(file))
                {
                    try { File.Delete(file); } catch { /* ignored */ }
                }
                Save();
                return true;
            }
            return false;
        }
    }

    public Dictionary<string, PluginMeta> GetStartupRecords()
    {
        lock (_lock)
        {
            var dict = new Dictionary<string, PluginMeta>();
            foreach (var p in _plugins.Where(x => x.Enabled))
            {
                string file = Path.Combine(_storeDir, $"{p.Id}.user.js");
                if (File.Exists(file))
                {
                    try
                    {
                        p.Code = File.ReadAllText(file);
                        dict[p.Id] = p;
                    }
                    catch { /* ignored */ }
                }
            }
            return dict;
        }
    }

    private void Load()
    {
        lock (_lock)
        {
            if (File.Exists(_indexPath))
            {
                try
                {
                    string json = File.ReadAllText(_indexPath);
                    _plugins = JsonSerializer.Deserialize<List<PluginMeta>>(json) ?? new();
                }
                catch { _plugins = new(); }
            }
            else
            {
                _plugins = new();
            }
        }
    }

    private void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(_plugins, new JsonSerializerOptions { WriteIndented = true });
            string tmp = $"{_indexPath}.tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _indexPath, true);
        }
        catch { /* ignored */ }
    }
}
