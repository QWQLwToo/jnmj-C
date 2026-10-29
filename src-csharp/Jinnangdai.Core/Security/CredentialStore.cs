using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Jinnangdai.Common.Models;

namespace Jinnangdai.Core.Security;

/// <summary>当前 Windows 用户的 DPAPI 凭据箱；失败的操作保留在会话中，可重试但不冒充已保存。</summary>
public class CredentialStore
{
    private class StorageModel
    {
        public int Schema { get; set; } = 2;
        public Dictionary<string, List<RawItem>> Entries { get; set; } = new();
    }
    private class RawItem
    {
        public string Account { get; set; } = string.Empty;
        public string PasswordEnc { get; set; } = string.Empty;
        public long LastUsedAt { get; set; }
        public string Nick { get; set; } = string.Empty;
        public string Uid { get; set; } = string.Empty;
    }
    private sealed record Mutation(string Kind, string Entry = "", string Account = "", RawItem? Item = null);
    private readonly string _filePath;
    private readonly string? _legacyFilePath;
    private readonly string _mutexName;
    private readonly object _lock = new();
    private readonly List<Mutation> _pending = new();
    private StorageModel _data = new();
    public string? LastPersistenceError { get; private set; }
    internal string? LastReadError { get; private set; }
    internal string? RecoveryNotice { get; private set; }
    internal bool HasPendingChanges { get { lock (_lock) return _pending.Count != 0; } }

    public CredentialStore(string? filePath = null) : this(filePath, null) { }

    internal CredentialStore(string? filePath, string? legacyFilePath)
    {
        bool useDefault = string.IsNullOrEmpty(filePath);
        string vaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jinnangdai_vault");
        _filePath = Path.GetFullPath(useDefault ? Path.Combine(vaultDir, "vault_credentials.db") : filePath!);
        _legacyFilePath = legacyFilePath ?? (useDefault ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "jinnangdai-micro", "credentials.json") : null);
        string identity = Environment.UserDomainName + "\\" + Environment.UserName + "|" + _filePath.ToUpperInvariant();
        _mutexName = "Local\\JinnangMiaoJi.Vault." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        if (useDefault)
        {
            try
            {
                Directory.CreateDirectory(vaultDir).Attributes |= FileAttributes.Hidden;
            }
            catch (Exception ex) { LastPersistenceError = "账号库初始化或迁移失败：" + ex.Message; }
        }
        lock (_lock) Refresh();
    }

    public List<AccountRecord> List(string entryId)
    {
        lock (_lock)
        {
            Refresh();
            if (!_data.Entries.TryGetValue(entryId, out var items)) return new();
            return items.OrderByDescending(x => x.LastUsedAt).Select(x => new AccountRecord
            {
                Account = x.Account, Password = DecryptPassword(x.PasswordEnc),
                LastUsedAt = x.LastUsedAt, Nick = x.Nick, Uid = x.Uid
            }).ToList();
        }
    }
    public AccountRecord? Get(string entryId) => List(entryId).FirstOrDefault();

    public bool Set(string entryId, string account, string password, string nick = "", string uid = "")
    {
        if (string.IsNullOrWhiteSpace(entryId) || string.IsNullOrWhiteSpace(account)) return false;
        lock (_lock)
        {
            string encrypted;
            try
            {
                byte[] plain = Encoding.UTF8.GetBytes(password);
                try { encrypted = plain.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
                finally { CryptographicOperations.ZeroMemory(plain); }
            }
            catch (Exception ex)
            {
                LastPersistenceError = "账号密码加密失败，未保存；请在原 Windows 用户下重试：" + ex.Message;
                return false;
            }
            return Commit(new Mutation("set", entryId, account, new RawItem
            { Account = account, PasswordEnc = encrypted, Nick = nick, Uid = uid, LastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
        }
    }

    public string? Compare(string entryId, string account, string password)
    {
        lock (_lock)
        {
            Refresh();
            if (_pending.Any(x => x.Kind == "set" && x.Entry == entryId && string.Equals(x.Account, account, StringComparison.OrdinalIgnoreCase)))
                return "changed";
            var item = _data.Entries.GetValueOrDefault(entryId)?.FirstOrDefault(x => string.Equals(x.Account, account, StringComparison.OrdinalIgnoreCase));
            if (item == null) return "new";
            LastReadError = null;
            string stored = DecryptPassword(item.PasswordEnc);
            return LastReadError == null && string.Equals(stored, password, StringComparison.Ordinal) ? null : "changed";
        }
    }
    public void Touch(string entryId, string account)
    {
        lock (_lock) Commit(new Mutation("touch", entryId, account, new RawItem { LastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
    }
    public bool Remove(string entryId, string account)
    {
        lock (_lock) return Commit(new Mutation("remove", entryId, account));
    }
    public void Clear() => TryClear();
    internal bool TryClear() { lock (_lock) return Commit(new Mutation("clear")); }
    internal bool RetryPending() { lock (_lock) return PersistPending(); }

    private bool Commit(Mutation operation)
    {
        _pending.Add(operation);
        Apply(_data, operation);
        return PersistPending();
    }
    private bool PersistPending()
    {
        try
        {
            return WithFileLock(() =>
            {
                // 锁内重读后合并操作，不能把旧窗口/旧进程的快照覆盖到新账号上。
                var latest = ReadLatest();
                foreach (var operation in _pending) Apply(latest, operation);
                WriteAtomic(latest);
                _data = latest;
                _pending.Clear();
                LastPersistenceError = null;
                return true;
            });
        }
        catch (Exception ex)
        {
            LastPersistenceError = "账号未写入磁盘，待保存操作仍保留，可重试：" + ex.Message;
            return false;
        }
    }
    private void Refresh()
    {
        try
        {
            _data = WithFileLock(() =>
            {
                var latest = ReadLatest();
                foreach (var operation in _pending) Apply(latest, operation);
                return latest;
            });
        }
        catch (Exception ex) { LastPersistenceError = "无法读取账号库，原文件未被覆盖：" + ex.Message; }
    }
    private T WithFileLock<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, _mutexName);
        bool acquired = false;
        try
        {
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("账号库正由其他进程使用，请稍后重试。");
            return action();
        }
        finally { if (acquired) mutex.ReleaseMutex(); }
    }
    private StorageModel ReadLatest()
    {
        try { return ReadModel(_filePath); }
        catch (FileNotFoundException) when (!File.Exists(_filePath + ".bak")) { return ReadNewOrMigrate(); }
        catch (DirectoryNotFoundException) when (!File.Exists(_filePath + ".bak")) { return ReadNewOrMigrate(); }
        catch (Exception primaryError)
        {
            StorageModel recovered;
            try { recovered = ReadModel(_filePath + ".bak"); }
            catch { throw new IOException("账号库不可读且无有效备份；已保留原文件，请检查权限或恢复备份。", primaryError); }
            // 不将损坏库轮换为有效备份。恢复前留存原始字节以便人工排查。
            if (File.Exists(_filePath)) File.Copy(_filePath, _filePath + ".corrupt." + Guid.NewGuid().ToString("N"));
            WriteAtomic(recovered, keepBackup: true);
            RecoveryNotice = "账号库异常，已从最近有效备份恢复；请核对账号。原损坏文件已保留。";
            return recovered;
        }
    }
    private StorageModel ReadNewOrMigrate()
    {
        if (_legacyFilePath == null || !File.Exists(_legacyFilePath)) return new();
        // 每次锁内重读都检查旧库。迁移失败不能被当成空库，也不能让随后保存覆盖迁移错误。
        var migrated = ReadModel(_legacyFilePath);
        WriteAtomic(migrated);
        RecoveryNotice = "已迁移旧版账号库，原文件仍保留。";
        return migrated;
    }
    private static StorageModel ReadModel(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        // A truncated-but-valid JSON object must not become an empty vault.
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("Entries", out var entries) || entries.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("账号库缺少有效的 Entries 对象。");
        var model = document.RootElement.Deserialize<StorageModel>();
        if (model == null || model.Schema is < 1 or > 2 || model.Entries == null ||
            model.Entries.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value == null ||
                x.Value.Any(i => i == null || string.IsNullOrWhiteSpace(i.Account) || i.PasswordEnc == null)))
            throw new InvalidDataException("账号库格式无效。");
        return model;
    }
    private void WriteAtomic(StorageModel model, bool keepBackup = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        string temporary = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(model);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            { stream.Write(bytes); stream.Flush(true); }
            if (File.Exists(_filePath)) File.Replace(temporary, _filePath, keepBackup ? null : _filePath + ".bak");
            else File.Move(temporary, _filePath);
        }
        finally { try { File.Delete(temporary); } catch { } }
    }
    private static void Apply(StorageModel data, Mutation operation)
    {
        if (operation.Kind == "clear") { data.Entries.Clear(); return; }
        if (!data.Entries.TryGetValue(operation.Entry, out var items))
        {
            if (operation.Kind != "set") return;
            items = new(); data.Entries[operation.Entry] = items;
        }
        var existing = items.FirstOrDefault(x => string.Equals(x.Account, operation.Account, StringComparison.OrdinalIgnoreCase));
        if (operation.Kind == "remove") { items.RemoveAll(x => string.Equals(x.Account, operation.Account, StringComparison.OrdinalIgnoreCase)); return; }
        if (operation.Kind == "touch") { if (existing != null) existing.LastUsedAt = operation.Item!.LastUsedAt; return; }
        var item = operation.Item!;
        items.RemoveAll(x => string.Equals(x.Account, operation.Account, StringComparison.OrdinalIgnoreCase));
        items.Insert(0, new RawItem
        {
            Account = item.Account, PasswordEnc = item.PasswordEnc, LastUsedAt = item.LastUsedAt,
            Nick = string.IsNullOrEmpty(item.Nick) ? existing?.Nick ?? "" : item.Nick,
            Uid = string.IsNullOrEmpty(item.Uid) ? existing?.Uid ?? "" : item.Uid
        });
    }
    private string DecryptPassword(string encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return string.Empty;
        try
        {
            byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(plain); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch
        {
            LastReadError = "部分账号密码无法解密。请使用保存账号时的 Windows 用户启动锦囊妙计，或重新输入密码；原密文仍保留。";
            return string.Empty;
        }
    }
}
