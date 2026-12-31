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
        public int Schema { get; set; } = 3;
        public Dictionary<string, List<RawItem>> Entries { get; set; } = new();
    }
    private class RawItem
    {
        public string Account { get; set; } = string.Empty;
        public string PasswordEnc { get; set; } = string.Empty;
        public string AuthorizationEnc { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public long LastUsedAt { get; set; }
        public string Nick { get; set; } = string.Empty;
        public string Uid { get; set; } = string.Empty;
        public long VerifiedAt { get; set; }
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
    public event Action? Changed;

#if NETFRAMEWORK
    public CredentialStore(string filePath) : this(filePath, null) { }
#else
    public CredentialStore(string? filePath = null) : this(filePath, null) { }
#endif

    internal CredentialStore(string? filePath, string? legacyFilePath)
    {
        bool useDefault = string.IsNullOrEmpty(filePath);
#if NETFRAMEWORK
        string vaultDir = Path.GetDirectoryName(Path.GetFullPath(filePath ?? throw new ArgumentNullException(nameof(filePath))))!;
#else
        string vaultDir = Path.GetDirectoryName(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.VaultPath)!;
#endif
        _filePath = Path.GetFullPath(useDefault ? Path.Combine(vaultDir, "vault_credentials.db") : filePath!);
#if NETFRAMEWORK
        _legacyFilePath = legacyFilePath;
#else
        _legacyFilePath = legacyFilePath ?? (useDefault ? Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "credentials.json") : null);
#endif
        string identity = Environment.UserDomainName + "\\" + Environment.UserName + "|" + _filePath.ToUpperInvariant();
        using var sha = SHA256.Create();
        _mutexName = "Local\\JinnangMiaoJi.Vault." + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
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

    private List<RawItem>? FindEntry(string entryId) => _data.Entries.TryGetValue(entryId, out var items) ? items : null;

    public sealed record AccountSummary(string Account, string Nick, string Uid, long LastUsedAt, string Provider = "", long VerifiedAt = 0);
    public bool Contains(string entryId, string account)
    {
        lock (_lock)
        {
            Refresh();
            return FindEntry(entryId)?.Any(x =>
                string.Equals(x.Account, account, StringComparison.OrdinalIgnoreCase)) == true;
        }
    }

    public IReadOnlyDictionary<string, IReadOnlyList<AccountSummary>> ListAllSummaries(bool verifiedOnly = false)
    {
        lock (_lock)
        {
            Refresh();
            return _data.Entries.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<AccountSummary>)pair.Value.Where(x => !verifiedOnly || IsVerified(x))
                .OrderByDescending(x => x.LastUsedAt).Select(x => new AccountSummary(x.Account, x.Nick, x.Uid, x.LastUsedAt, x.Provider, x.VerifiedAt)).ToArray());
        }
    }

    private static bool IsVerified(RawItem item) => item.VerifiedAt > 0 && item.Nick.Length > 0 && item.Uid.Length > 0;

    public List<AccountSummary> ListSummaries(string entryId, bool verifiedOnly = false)
    {
        lock (_lock)
        {
            Refresh();
            return _data.Entries.TryGetValue(entryId, out var items)
                ? items.Where(x => !verifiedOnly || IsVerified(x)).OrderByDescending(x => x.LastUsedAt).Select(x => new AccountSummary(x.Account, x.Nick, x.Uid, x.LastUsedAt, x.Provider, x.VerifiedAt)).ToList() : new();
        }
    }
    public bool UpdateIdentity(string entryId, string account, string nick, string uid)
    {
        if (string.IsNullOrWhiteSpace(entryId) || string.IsNullOrWhiteSpace(account) ||
            string.IsNullOrWhiteSpace(nick) || string.IsNullOrWhiteSpace(uid)) return false;
        nick = nick.Trim();
        uid = uid.Trim();
        bool result;
        lock (_lock)
        {
            Refresh();
            var existing = FindEntry(entryId)?.FirstOrDefault(x =>
                string.Equals(x.Account, account, StringComparison.OrdinalIgnoreCase));
            if (existing == null || existing.Uid.Length > 0 && existing.Uid != uid) return false;
            if (existing.Nick == nick && existing.Uid == uid && IsVerified(existing)) return _pending.Count == 0;
            result = Commit(new Mutation("identity", entryId, account, new RawItem { Nick = nick, Uid = uid, VerifiedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
        }
        Changed?.Invoke();
        return result;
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
    public AccountRecord? Get(string entryId)
    {
        // Decrypt one selected password instead of materializing every secret in the vault.
        lock (_lock)
        {
            Refresh();
            var item = FindEntry(entryId)?.Where(x => x.Provider.Length == 0).OrderByDescending(x => x.LastUsedAt).FirstOrDefault();
            return item == null ? null : new AccountRecord { Account = item.Account, Password = DecryptPassword(item.PasswordEnc), Nick = item.Nick, Uid = item.Uid, LastUsedAt = item.LastUsedAt };
        }
    }

    public bool SetAuthorization(string entryId, JsonElement session, string nick = "", string uid = "", bool verified = false)
    {
        if (session.ValueKind != JsonValueKind.Object || session.GetRawText().Length > 65536 ||
            !session.TryGetProperty("provider", out var providerValue) || providerValue.ValueKind != JsonValueKind.String ||
            !session.TryGetProperty("account", out var accountValue)) return false;
        string provider = providerValue.GetString() ?? "";
        if (Jinnangdai.Core.Entries.EntriesManager.GetProviderById(provider) == null || string.IsNullOrWhiteSpace(entryId)) return false;
        if (accountValue.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return false;
        string account = accountValue.ValueKind == JsonValueKind.String ? accountValue.GetString() ?? "" : accountValue.ToString();
        if (string.IsNullOrWhiteSpace(account) || account.Length > 256) return false;
        string key = "authorization:" + provider + ":" + account;
        byte[] plain = Encoding.UTF8.GetBytes(session.GetRawText());
        bool result;
        try
        {
            string encrypted = Convert.ToBase64String(ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser));
            lock (_lock) result = Commit(new Mutation("set", entryId, key, new RawItem { Account = key, Provider = provider,
                AuthorizationEnc = encrypted, Nick = nick, Uid = uid, VerifiedAt = verified && nick.Length > 0 && uid.Length > 0 ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : 0, LastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
        }
        catch (CryptographicException) { LastPersistenceError = "渠道授权加密失败，未保存。"; return false; }
        finally { Array.Clear(plain, 0, plain.Length); }
        Changed?.Invoke(); return result;
    }

    public JsonElement? GetAuthorization(string entryId, string account)
    {
        lock (_lock)
        {
            Refresh(); LastReadError = null;
            var item = FindEntry(entryId)?.FirstOrDefault(x => x.Account == account);
            if (item == null || item.Provider.Length == 0 || item.AuthorizationEnc.Length == 0) return null;
            try
            {
                byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(item.AuthorizationEnc), null, DataProtectionScope.CurrentUser);
                try { using var doc = JsonDocument.Parse(plain); return doc.RootElement.Clone(); }
                finally { Array.Clear(plain, 0, plain.Length); }
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
            { LastReadError = "渠道授权无法恢复，请重新扫码登录。原密文已保留。"; return null; }
        }
    }

    public AccountRecord? Get(string entryId, string? selectedAccount, bool allowMostRecent = true)
    {
        if (selectedAccount == null) return allowMostRecent ? Get(entryId) : null;
        lock (_lock)
        {
            Refresh();
            LastReadError = null;
            var item = FindEntry(entryId)?.FirstOrDefault(x =>
                string.Equals(x.Account, selectedAccount, StringComparison.OrdinalIgnoreCase));
            if (item == null) { LastReadError = "所选账号已不存在，请重新选择或手动登录。"; return null; }
            if (item.Provider.Length > 0) return null;
            string password = DecryptPassword(item.PasswordEnc);
            if (LastReadError != null) return null;
            return new AccountRecord { Account = item.Account, Password = password, Nick = item.Nick, Uid = item.Uid, LastUsedAt = item.LastUsedAt };
        }
    }

    public bool Set(string entryId, string account, string password, string nick = "", string uid = "", bool verified = false)
    {
        if (string.IsNullOrWhiteSpace(entryId) || string.IsNullOrWhiteSpace(account)) return false;
        bool result;
        lock (_lock)
        {
            string encrypted;
            try
            {
                byte[] plain = Encoding.UTF8.GetBytes(password);
                try { encrypted = plain.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
                finally { Array.Clear(plain, 0, plain.Length); }
            }
            catch (Exception ex)
            {
                LastPersistenceError = "账号密码加密失败，未保存；请在原 Windows 用户下重试：" + ex.Message;
                return false;
            }
            result = Commit(new Mutation("set", entryId, account, new RawItem
            { Account = account, PasswordEnc = encrypted, Nick = nick, Uid = uid, VerifiedAt = verified && nick.Length > 0 && uid.Length > 0 ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : 0, LastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
        }
        Changed?.Invoke();
        return result;
    }

    public string? Compare(string entryId, string account, string password)
    {
        lock (_lock)
        {
            Refresh();
            if (_pending.Any(x => x.Kind == "set" && x.Entry == entryId && string.Equals(x.Account, account, StringComparison.OrdinalIgnoreCase)))
                return "changed";
            var item = FindEntry(entryId)?.FirstOrDefault(x => string.Equals(x.Account, account, StringComparison.OrdinalIgnoreCase));
            if (item == null) return "new";
            LastReadError = null;
            string stored = DecryptPassword(item.PasswordEnc);
            return LastReadError == null && string.Equals(stored, password, StringComparison.Ordinal) ? null : "changed";
        }
    }
    public void Touch(string entryId, string account)
    {
        lock (_lock) Commit(new Mutation("touch", entryId, account, new RawItem { LastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
        Changed?.Invoke();
    }
    public bool Remove(string entryId, string account)
    {
        bool result;
        lock (_lock) result = Commit(new Mutation("remove", entryId, account));
        Changed?.Invoke();
        return result;
    }
    public void Clear() => TryClear();
    internal bool TryClear()
    {
        bool result;
        lock (_lock) result = Commit(new Mutation("clear"));
        Changed?.Invoke();
        return result;
    }
    internal bool RetryPending()
    {
        bool result;
        lock (_lock) result = PersistPending();
        Changed?.Invoke();
        return result;
    }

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
        if (Directory.Exists(_filePath)) throw new IOException("账号库路径是目录，无法读取凭据文件。");
        if (!File.Exists(_filePath))
        {
            if (File.Exists(_filePath + ".bak")) return ReadModel(_filePath + ".bak");
            return ReadNewOrMigrate();
        }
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
        if (model == null || model.Schema is < 1 or > 3 || model.Entries == null ||
            model.Entries.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value == null ||
                x.Value.Any(i => i == null || string.IsNullOrWhiteSpace(i.Account) || i.PasswordEnc == null || i.Provider == null || i.AuthorizationEnc == null || i.Nick == null || i.Uid == null)))
            throw new InvalidDataException("账号库格式无效。");
        // Older schemas never recorded proof of a successful game login.
        if (model.Schema < 3) foreach (var item in model.Entries.Values.SelectMany(x => x)) item.VerifiedAt = 0;
        model.Schema = 3;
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
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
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
        if (operation.Kind == "identity") { if (existing != null && !string.IsNullOrWhiteSpace(operation.Item!.Nick) && !string.IsNullOrWhiteSpace(operation.Item.Uid) &&
            (existing.Uid.Length == 0 || existing.Uid == operation.Item.Uid)) { existing.Nick = operation.Item.Nick; existing.Uid = operation.Item.Uid; existing.VerifiedAt = operation.Item.VerifiedAt; } return; }
        var item = operation.Item!;
        items.RemoveAll(x => string.Equals(x.Account, operation.Account, StringComparison.OrdinalIgnoreCase));
        items.Insert(0, new RawItem
        {
            Account = item.Account, PasswordEnc = item.PasswordEnc, LastUsedAt = item.LastUsedAt,
            AuthorizationEnc = item.AuthorizationEnc, Provider = item.Provider,
            Nick = string.IsNullOrEmpty(item.Nick) ? existing?.Nick ?? "" : item.Nick,
            Uid = string.IsNullOrEmpty(item.Uid) ? existing?.Uid ?? "" : item.Uid,
            VerifiedAt = item.VerifiedAt
        });
    }
    private string DecryptPassword(string encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return string.Empty;
        try
        {
            byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
        catch
        {
            LastReadError = "部分账号密码无法解密。请使用保存账号时的 Windows 用户启动锦囊妙计，或重新输入密码；原密文仍保留。";
            return string.Empty;
        }
    }
}
