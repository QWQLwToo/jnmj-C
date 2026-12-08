using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using Jinnangdai.Common.Storage;

namespace Jinnangdai.Core.Scripting;

public sealed record GmStorageChange(int Slot, string ScriptId, string Key, object? OldValue, object? NewValue, bool Removed, string? Source);

public class GmStorageHost
{
    private readonly string _storageRoot;
    private readonly ConcurrentDictionary<string, Dictionary<string, object?>> _caches = new();
    private readonly Dictionary<string, DurableJsonFile<Dictionary<string, object?>>> _files = new();
    private readonly object _lock = new();
    private readonly System.Threading.SemaphoreSlim _writes = new(1, 1);
    public string? LastPersistenceError { get; private set; }
    public event Action<GmStorageChange>? Changed;

    // Keep ordered, durable writes off the UI thread. Cancellation prevents a
    // document that has already navigated away from starting another disk write.
    public async Task SetValueAsync(int slot, string scriptId, string key, object? value, string? source = null, CancellationToken cancellation = default)
    {
        await _writes.WaitAsync(cancellation);
        try { await Task.Run(() => SetValue(slot, scriptId, key, value, source), cancellation); }
        finally { _writes.Release(); }
    }
    public async Task DeleteValueAsync(int slot, string scriptId, string key, string? source = null, CancellationToken cancellation = default)
    {
        await _writes.WaitAsync(cancellation);
        try { await Task.Run(() => DeleteValue(slot, scriptId, key, source), cancellation); }
        finally { _writes.Release(); }
    }

    public GmStorageHost(string? storageRoot = null)
    {
        if (string.IsNullOrEmpty(storageRoot))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _storageRoot = Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "gm-storage");
        }
        else
        {
            _storageRoot = storageRoot;
        }

        try { Directory.CreateDirectory(_storageRoot); }
        catch (Exception ex) { LastPersistenceError = ex.Message; }
    }

    private string GetKey(int slot, string scriptId) => $"slot-{slot}/{scriptId}";

    private string GetFilePath(int slot, string scriptId)
    {
        string slotDir = Path.Combine(_storageRoot, $"slot-{slot}");
        string safeName = string.Join("_", scriptId.Split(Path.GetInvalidFileNameChars()));
        return Path.Combine(slotDir, $"{safeName}.json");
    }

    private Dictionary<string, object?> GetStore(int slot, string scriptId)
    {
        string key = GetKey(slot, scriptId);
        if (!_files.TryGetValue(key, out var file))
        {
            if (slot < 1 || string.IsNullOrWhiteSpace(scriptId) || scriptId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("无效的槽位或插件存储标识。");
            file = new(GetFilePath(slot, scriptId), json => JsonSerializer.Deserialize<Dictionary<string, object?>>(json)
                ?? throw new InvalidDataException("插件存储不能为空。"));
            _files[key] = file;
            _caches[key] = file.Read(() => new());
            // Upgrade the old authorization checkpoint in place. Both durable
            // copies become encrypted; ordinary plugin values keep their format.
            if (scriptId == "unified-login" && _caches[key].TryGetValue(SessionKey, out var legacy) && legacy != null && !IsProtected(legacy))
            {
                var encrypted = new Dictionary<string, object?>(_caches[key]) { [SessionKey] = ProtectSession(legacy) };
                file.Write(encrypted); file.Write(encrypted); _caches[key] = encrypted;
            }
        }
        if (file.Health == StorageHealth.Blocked)
        {
            LastPersistenceError = file.Error;
            throw new IOException($"槽位 {slot} 的插件存储读取失败，已保留原文件：{file.Error}");
        }
        return _caches[key];
    }

    public StorageHealth GetHealth(int slot, string scriptId)
    { lock (_lock) { try { _ = GetStore(slot, scriptId); } catch (IOException) { } return _files[GetKey(slot, scriptId)].Health; } }

    public object? GetValue(int slot, string scriptId, string propKey, object? defaultValue)
    {
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            return store.TryGetValue(propKey, out var val) ? ReadValue(scriptId, propKey, val) : defaultValue;
        }
    }

    public void SetValue(int slot, string scriptId, string propKey, object? value, string? source = null)
    {
        GmStorageChange change;
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            store.TryGetValue(propKey, out var old);
            var next = new Dictionary<string, object?>(store) { [propKey] = scriptId == "unified-login" && propKey == SessionKey && value != null ? ProtectSession(value) : value };
            Save(slot, scriptId, next);
            _caches[GetKey(slot, scriptId)] = next;
            change = new(slot, scriptId, propKey, ReadValue(scriptId, propKey, old), value, false, source);
        }
        Changed?.Invoke(change);
    }

    public void DeleteValue(int slot, string scriptId, string propKey, string? source = null)
    {
        GmStorageChange? change = null;
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            if (store.TryGetValue(propKey, out var old))
            {
                var next = new Dictionary<string, object?>(store);
                next.Remove(propKey);
                Save(slot, scriptId, next);
                _caches[GetKey(slot, scriptId)] = next;
                change = new(slot, scriptId, propKey, ReadValue(scriptId, propKey, old), null, true, source);
            }
        }
        if (change != null) Changed?.Invoke(change);
    }

    public List<string> ListValues(int slot, string scriptId)
    {
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            return new List<string>(store.Keys);
        }
    }

    public Dictionary<string, object?> GetAll(int slot, string scriptId)
    {
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            return store.ToDictionary(p => p.Key, p => ReadValue(scriptId, p.Key, p.Value));
        }
    }

    public void SynchronizeAuthorizations(Jinnangdai.Core.Security.CredentialStore credentials)
    {
        var saved = credentials.ListAllSummaries().SelectMany(e => e.Value.Select(a => a.Account)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in Directory.EnumerateDirectories(_storageRoot, "slot-*"))
        {
            if (!int.TryParse(Path.GetFileName(directory).AsSpan(5), out int slot) || slot < 1 || !File.Exists(GetFilePath(slot, "unified-login"))) continue;
            try
            {
                if (GetValue(slot, "unified-login", SessionKey, null) is not JsonElement { ValueKind: JsonValueKind.Object } session ||
                    !session.TryGetProperty("provider", out var provider) || provider.ValueKind != JsonValueKind.String || !session.TryGetProperty("account", out var account)) continue;
                string key = "authorization:" + provider.GetString() + ":" + account.ToString();
                if (saved.Add(key)) credentials.SetAuthorization("guanfu", session);
            }
            catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException)
            { LastPersistenceError = "旧渠道授权迁移未完成，原数据已保留：" + ex.Message; }
        }
    }

    private const string SessionKey = "wegame.qq.session.v1";
    private static bool IsProtected(object value) => JsonSerializer.SerializeToElement(value) is var json &&
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty("$jndDpapi", out _);
    private static object ProtectSession(object value)
    {
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(value);
        try { return new Dictionary<string, string> { ["$jndDpapi"] = Convert.ToBase64String(ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)) }; }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    private object? ReadValue(string scriptId, string key, object? value)
    {
        if (scriptId != "unified-login" || key != SessionKey || value == null || !IsProtected(value)) return value;
        try
        {
            byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(JsonSerializer.SerializeToElement(value).GetProperty("$jndDpapi").GetString()!), null, DataProtectionScope.CurrentUser);
            try { using var document = JsonDocument.Parse(plain); return document.RootElement.Clone(); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or InvalidOperationException)
        { LastPersistenceError = "渠道授权无法解密，原密文已保留，请重新登录。"; return null; }
    }

    private void Save(int slot, string scriptId, Dictionary<string, object?> store)
    {
        try
        {
            _files[GetKey(slot, scriptId)].Write(store);
            LastPersistenceError = null;
        }
        catch (Exception ex) { LastPersistenceError = ex.Message; throw; }
    }
}
