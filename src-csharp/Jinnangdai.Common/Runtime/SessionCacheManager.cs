using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Common.Runtime;

public sealed class SessionCacheManager : IDisposable, IAsyncDisposable
{
    private sealed record Lease(int Pid, long CreationTicks, string SessionId, long CreatedUtcTicks,
        string InstallId, string UserHash, int SchemaVersion = 1);
    private const long SessionLimitBytes = 16 * 1024 * 1024;
    private const long InstallUserLimitBytes = 64 * 1024 * 1024;
    private const long ScriptBundleEntryLimitBytes = 12 * 1024 * 1024;
    private const string ScriptBundleMagic = "JND-GENERATED-BUNDLE-V1\n";
    private static readonly byte[] ScriptBundleMagicBytes = Encoding.ASCII.GetBytes(ScriptBundleMagic);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly string _installRoot;
    private readonly string _installId;
    private readonly string _userHash;
    private readonly string _sessionId;
    private readonly string _sessionRoot;
    private string _installUserRoot;
    private readonly string _fallbackRoot;
    private readonly SecurityIdentifier _userSid;
    private readonly Mutex _quotaMutex;
    private readonly object _gate = new();
    private bool _disposed;

    public string RootPath => _sessionRoot;
    public bool UsingFallback { get; }
    public long CapacityBytes => SessionLimitBytes;
    public long SharedCapacityBytes => InstallUserLimitBytes;

    public static SessionCacheManager Initialize(string installRoot, string sessionId)
        => new(installRoot, sessionId);

    private SessionCacheManager(string installRoot, string sessionId)
    {
        _installRoot = Path.GetFullPath(installRoot);
        if (!Directory.Exists(_installRoot)) throw new DirectoryNotFoundException("Installation root must exist.");
        EnsureNoReparsePoints(Path.GetPathRoot(_installRoot)!, _installRoot);
        _sessionId = ValidateSessionId(sessionId);
        using var identity = WindowsIdentity.GetCurrent();
        _userSid = identity.User ?? throw new UnauthorizedAccessException("Current Windows user SID is unavailable.");
        _userHash = Hash(_userSid.Value);
        _installId = Hash(_installRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant());
        using var process = Process.GetCurrentProcess();
        string sessionName = $"{process.Id}-{process.StartTime.ToUniversalTime().Ticks}-{_sessionId}";
        string tempRoot = Path.Combine(_installRoot, ".tmp");
        _installUserRoot = Path.Combine(tempRoot, _installId, _userHash);
        _fallbackRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "jinnangdai-micro", "cache-fallback", _installId, _userHash);
        _quotaMutex = new Mutex(false, "Local\\Jinnangdai.Cache." + _installId + "." + _userHash);
        using var quota = AcquireQuota();

        try
        {
            EnsureSessionRoot(_installRoot, tempRoot, sessionName, hiddenRoot: true);
            _sessionRoot = Path.Combine(_installUserRoot, sessionName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            WritePathDiagnostic("install-cache-unavailable", error);
            UsingFallback = true;
            _installUserRoot = _fallbackRoot;
            try { EnsureSessionRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), _fallbackRoot, sessionName, hiddenRoot: false); }
            catch (Exception fallbackError) when (fallbackError is IOException or UnauthorizedAccessException or ArgumentException)
            { throw new IOException("客户端无法创建安全的临时缓存目录，请检查当前用户的本地数据目录权限。", fallbackError); }
            _sessionRoot = Path.Combine(_fallbackRoot, sessionName);
        }
        DiagnosticLog.Write("session-cache", $"scope={(UsingFallback ? "fallback" : "install")}; capacity={SessionLimitBytes}; sharedCapacity={InstallUserLimitBytes}");
    }

    public bool WriteLayoutMeasurement(string surface, int width, int height, int dpi)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (surface is not ("main" or "settings" or "terminal" or "menu" or "update" or "splash"))
                throw new ArgumentException("Only named shell surface measurements may be cached.", nameof(surface));
            if (width is < 1 or > 10000 || height is < 1 or > 10000 || dpi is < 48 or > 1000)
                throw new ArgumentOutOfRangeException(nameof(width), "Invalid window measurement.");
            string target = Path.Combine(_sessionRoot, "layout-" + surface + ".json");
            try
            {
                using var quota = AcquireQuota();
                EnsureNoReparsePoints(Path.GetPathRoot(_sessionRoot)!, target);
                VerifyOwner(_sessionRoot);
                EnsureKnownSessionContents(_sessionRoot);
                long existing = MeasureTree(_sessionRoot);
                long shared = MeasureTree(_installUserRoot);
                byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, surface, width, height, dpi });
                long previous = File.Exists(target) ? new FileInfo(target).Length : 0;
                if (payload.Length > SessionLimitBytes || existing - previous + payload.Length > SessionLimitBytes ||
                    shared - previous + payload.Length > InstallUserLimitBytes)
                {
                    DiagnosticLog.Write("session-cache-quota-refused", "surface=" + surface);
                    return false;
                }
                using var stream = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
                stream.Write(payload);
                stream.Flush(true);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                DiagnosticLog.Write("session-cache-write-unavailable", "surface=" + surface + "; type=" + error.GetType().Name);
                return false;
            }
        }
    }

    // Generated, account-independent injection bundles may spill to the session cache.
    // This cache never accepts browser data, credentials, cookies, or user plugin bodies.
    public bool TryReadGeneratedBundle(string key, out string? code)
    {
        code = null;
        if (!IsBundleKey(key)) return false;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            string path = Path.Combine(_sessionRoot, "bundle-" + key + ".cache");
            try
            {
                using var quota = AcquireQuota();
                EnsureNoReparsePoints(Path.GetPathRoot(_sessionRoot)!, path);
                VerifyOwner(_sessionRoot);
                EnsureKnownSessionContents(_sessionRoot);
                if (!File.Exists(path)) return false;
                var info = new FileInfo(path);
                if (info.Length <= ScriptBundleMagic.Length + 64 || info.Length > ScriptBundleMagic.Length + 64 + ScriptBundleEntryLimitBytes)
                { File.Delete(path); return false; }

                int headerLength = ScriptBundleMagicBytes.Length + 64 + 1;
                bool invalid;
                string? loaded = null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan))
                {
                    Span<byte> magic = stackalloc byte[ScriptBundleMagicBytes.Length];
                    stream.ReadExactly(magic);
                    Span<byte> expectedDigestBytes = stackalloc byte[64];
                    stream.ReadExactly(expectedDigestBytes);
                    int newline = stream.ReadByte();
                    invalid = !magic.SequenceEqual(ScriptBundleMagicBytes) || newline != '\n' || stream.Length <= headerLength;
                    if (!invalid)
                    {
                        string expectedHash = Encoding.ASCII.GetString(expectedDigestBytes);
                        string actualHash = Convert.ToHexString(SHA256.HashData(stream));
                        invalid = !actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase);
                    }
                    if (!invalid)
                    {
                        stream.Position = headerLength;
                        using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: false, 64 * 1024, leaveOpen: true);
                        loaded = reader.ReadToEnd();
                        invalid = string.IsNullOrEmpty(loaded);
                    }
                }
                if (invalid) { File.Delete(path); return false; }
                code = loaded;
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException or DecoderFallbackException)
            {
                DiagnosticLog.Write("session-cache-bundle-read", error.GetType().Name);
                return false;
            }
        }
    }

    public bool TryWriteGeneratedBundle(string key, string code)
    {
        if (!IsBundleKey(key) || string.IsNullOrEmpty(code)) return false;
        long payloadLength;
        try { payloadLength = StrictUtf8.GetByteCount(code); }
        catch (EncoderFallbackException) { return false; }
        if (payloadLength == 0 || payloadLength > ScriptBundleEntryLimitBytes) return false;

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            string target = Path.Combine(_sessionRoot, "bundle-" + key + ".cache");
            string temporary = Path.Combine(_sessionRoot, "bundle-" + key + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using var quota = AcquireQuota();
                EnsureNoReparsePoints(Path.GetPathRoot(_sessionRoot)!, target);
                VerifyOwner(_sessionRoot);
                EnsureKnownSessionContents(_sessionRoot);
                long totalLength = ScriptBundleMagicBytes.Length + 64 + 1 + payloadLength;
                long existing = MeasureTree(_sessionRoot);
                long shared = MeasureTree(_installUserRoot);
                long previous = File.Exists(target) ? new FileInfo(target).Length : 0;
                while (existing - previous + totalLength > SessionLimitBytes || shared - previous + totalLength > InstallUserLimitBytes)
                {
                    string? oldest = Directory.EnumerateFiles(_sessionRoot, "bundle-*.cache")
                        .Where(path => !path.Equals(target, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (oldest == null)
                    {
                        DiagnosticLog.Write("session-cache-bundle-quota-refused", "scope=session-or-install-user");
                        return false;
                    }
                    EnsureNoReparsePoints(Path.GetPathRoot(_sessionRoot)!, oldest);
                    long removed = new FileInfo(oldest).Length;
                    File.Delete(oldest);
                    existing -= removed;
                    shared -= removed;
                }

                string hash = ComputeUtf8Sha256(code);
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.WriteThrough))
                {
                    byte[] header = Encoding.ASCII.GetBytes(ScriptBundleMagic + hash + "\n");
                    stream.Write(header);
                    using (var writer = new StreamWriter(stream, StrictUtf8, 64 * 1024, leaveOpen: true))
                    {
                        writer.Write(code);
                        writer.Flush();
                    }
                    stream.Flush(true);
                }
                EnsureNoReparsePoints(Path.GetPathRoot(_sessionRoot)!, temporary);
                File.Move(temporary, target, true);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException)
            {
                DiagnosticLog.Write("session-cache-bundle-write", error.GetType().Name);
                try { File.Delete(temporary); } catch { }
                return false;
            }
        }
    }

    public void ClearGeneratedBundles()
    {
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                using var quota = AcquireQuota();
                VerifyOwner(_sessionRoot);
                EnsureKnownSessionContents(_sessionRoot);
                foreach (string path in Directory.EnumerateFiles(_sessionRoot, "bundle-*.cache"))
                {
                    if (!IsBundleCacheName(Path.GetFileName(path))) continue;
                    EnsureNoReparsePoints(Path.GetPathRoot(_sessionRoot)!, path);
                    File.Delete(path);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException)
            { DiagnosticLog.Write("session-cache-bundle-clear", error.GetType().Name); }
        }
    }

    private void EnsureSessionRoot(string trustedRoot, string storageRoot, string sessionName, bool hiddenRoot = false)
    {
        EnsureNoReparsePoints(Path.GetPathRoot(trustedRoot)!, storageRoot);
        if (hiddenRoot)
        {
            Directory.CreateDirectory(storageRoot);
            EnsureNoReparsePoints(trustedRoot, storageRoot);
            var attributes = File.GetAttributes(storageRoot);
            File.SetAttributes(storageRoot, attributes | FileAttributes.Hidden);
        }
        string installUserRoot = hiddenRoot ? Path.Combine(storageRoot, _installId, _userHash) : storageRoot;
        // Create the leaf with its owner and protected ACL in one operation.
        // Elevated tokens can otherwise inherit Administrators as the owner,
        // which our subsequent ownership check must correctly reject.
        new DirectoryInfo(installUserRoot).Create(CurrentUserSecurity());
        EnsureNoReparsePoints(trustedRoot, installUserRoot);
        VerifyOwner(installUserRoot);
        RestrictToCurrentUser(installUserRoot);
        CleanupOrphanSessions(trustedRoot, installUserRoot, sessionName);
        string target = Path.Combine(installUserRoot, sessionName);
        Directory.CreateDirectory(target);
        EnsureNoReparsePoints(trustedRoot, target);
        RestrictToCurrentUser(target);
        VerifyOwner(target);
        using var process = Process.GetCurrentProcess();
        var lease = new Lease(process.Id, process.StartTime.ToUniversalTime().Ticks, _sessionId,
            DateTimeOffset.UtcNow.UtcDateTime.Ticks, _installId, _userHash);
        File.WriteAllText(Path.Combine(target, "lease.json"), JsonSerializer.Serialize(lease), new UTF8Encoding(false));
    }

    private void CleanupOrphanSessions(string trustedRoot, string installUserRoot, string currentName)
    {
        foreach (string candidate in Directory.EnumerateDirectories(installUserRoot))
        {
            if (Path.GetFileName(candidate) == currentName || IsReparsePoint(candidate)) continue;
            try
            {
                VerifyOwner(candidate);
                string leasePath = Path.Combine(candidate, "lease.json");
                EnsureNoReparsePoints(trustedRoot, leasePath);
                if (!File.Exists(leasePath)) continue;
                if (new FileInfo(leasePath).Length > 4096) continue;
                Lease? lease = JsonSerializer.Deserialize<Lease>(File.ReadAllText(leasePath));
                if (lease == null || !IsOwnedLease(candidate, lease)) continue;
                if (IsSameProcessAlive(lease.Pid, lease.CreationTicks)) continue;
                DeleteOwnedSession(trustedRoot, candidate, lease.SessionId);
                DiagnosticLog.Write("session-cache-orphan-cleaned", "scope=current-user; process=confirmed-exited");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            { DiagnosticLog.Write("session-cache-orphan-skipped", error.GetType().Name); }
        }
    }

    private void DeleteOwnedSession(string trustedRoot, string target, string sessionId)
    {
        VerifyOwner(target);
        EnsureNoReparsePoints(trustedRoot, target);
        EnsureTreeNoReparse(target);
        string leasePath = Path.Combine(target, "lease.json");
        if (!File.Exists(leasePath)) return;
        var lease = JsonSerializer.Deserialize<Lease>(File.ReadAllText(leasePath));
        if (lease == null || !IsOwnedLease(target, lease) || lease.SessionId != sessionId ||
            lease.SessionId != _sessionId && IsSameProcessAlive(lease.Pid, lease.CreationTicks)) return;
        // Unknown material is never ours to delete, even under a valid lease.
        EnsureKnownSessionContents(target);
        Directory.Delete(target, recursive: true);
    }

    private bool IsOwnedLease(string path, Lease? lease) => lease is { SchemaVersion: 1, Pid: > 0, CreationTicks: > 0 } &&
        lease.InstallId == _installId && lease.UserHash == _userHash && Guid.TryParseExact(lease.SessionId, "N", out _) &&
        Path.GetFileName(path) == $"{lease.Pid}-{lease.CreationTicks}-{lease.SessionId}";

    private IDisposable AcquireQuota()
    {
        try { if (!_quotaMutex.WaitOne(TimeSpan.FromSeconds(2))) throw new IOException("Cache quota is busy."); }
        catch (AbandonedMutexException) { /* Lease/path checks still run after a crashed writer. */ }
        return new MutexLease(_quotaMutex);
    }
    private sealed class MutexLease(Mutex mutex) : IDisposable
    { public void Dispose() => mutex.ReleaseMutex(); }

    private static long MeasureTree(string root)
    {
        long bytes = 0; int entries = 0;
        void Visit(string directory)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++entries > 4096 || IsReparsePoint(entry)) throw new IOException("Cache quota scan refused unsafe or excessive contents.");
                if (Directory.Exists(entry)) Visit(entry);
                else bytes = checked(bytes + new FileInfo(entry).Length);
            }
        }
        Visit(root); return bytes;
    }

    private static void EnsureKnownSessionContents(string directory)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            string name = Path.GetFileName(entry);
            if (Directory.Exists(entry) || name != "lease.json" && name is not
                ("layout-main.json" or "layout-settings.json" or "layout-terminal.json" or "layout-menu.json" or "layout-update.json" or "layout-splash.json") &&
                !IsBundleCacheName(name) && !IsBundleTemporaryName(name))
                throw new IOException("Cache contains unrecognized material; preserved for inspection.");
        }
    }

    private static bool IsBundleKey(string key) => Regex.IsMatch(key, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
    private static bool IsBundleCacheName(string name) => Regex.IsMatch(name, "^bundle-[0-9a-f]{64}\\.cache$", RegexOptions.CultureInvariant);
    private static bool IsBundleTemporaryName(string name) => Regex.IsMatch(name, "^bundle-[0-9a-f]{64}\\.[0-9a-f]{32}\\.tmp$", RegexOptions.CultureInvariant);

    private static string ComputeUtf8Sha256(string value)
    {
        using var sha = SHA256.Create();
        using var crypto = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write, leaveOpen: true);
        using (var writer = new StreamWriter(crypto, StrictUtf8, 64 * 1024, leaveOpen: true)) writer.Write(value);
        crypto.FlushFinalBlock();
        return Convert.ToHexString(sha.Hash!);
    }

    private void RestrictToCurrentUser(string directory)
        => new DirectoryInfo(directory).SetAccessControl(CurrentUserSecurity());

    private DirectorySecurity CurrentUserSecurity()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(_userSid);
        security.AddAccessRule(new FileSystemAccessRule(_userSid, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        return security;
    }

    private void VerifyOwner(string directory)
    {
        var owner = (SecurityIdentifier)new DirectoryInfo(directory).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))!;
        if (!owner.Equals(_userSid)) throw new UnauthorizedAccessException("Temporary cache is not owned by the current user.");
    }

    private static void EnsureNoReparsePoints(string root, string target)
    {
        // C:\ must stay fully qualified: trimming it to C: resolves against
        // that drive's current directory when the application runs on E:.
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        target = Path.GetFullPath(target);
        string relative = Path.GetRelativePath(root, target);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new IOException("Temporary cache escaped its approved root.");
        string current = root;
        if ((Directory.Exists(current) || File.Exists(current)) && IsReparsePoint(current)) throw new IOException("Temporary cache root is a reparse point.");
        foreach (string part in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((Directory.Exists(current) || File.Exists(current)) && IsReparsePoint(current))
                throw new IOException("Temporary cache path contains a reparse point.");
        }
    }

    private static void EnsureTreeNoReparse(string directory)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (IsReparsePoint(entry)) throw new IOException("Temporary cache contents contain a reparse point.");
            if (Directory.Exists(entry)) EnsureTreeNoReparse(entry);
        }
    }

    private static bool IsReparsePoint(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static bool IsSameProcessAlive(int pid, long creationTicks)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited && process.StartTime.ToUniversalTime().Ticks == creationTicks; }
        catch (ArgumentException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static string ValidateSessionId(string value) => Guid.TryParseExact(value, "N", out _) ? value : throw new ArgumentException("Session ID must be a GUID.", nameof(value));
    private static void WritePathDiagnostic(string category, Exception error) => DiagnosticLog.Write(category, error.GetType().Name);

    public void Dispose()
    {
        lock (_gate)
        {
        if (_disposed) return;
        _disposed = true;
        try
        {
            using var quota = AcquireQuota();
            string trusted = UsingFallback ? Path.GetDirectoryName(_fallbackRoot)! : _installRoot;
            DeleteOwnedSession(trusted, _sessionRoot, _sessionId);
            CleanupEmptyParents(_sessionRoot, UsingFallback ? _fallbackRoot : _installUserRoot,
                UsingFallback ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "cache-fallback") : Path.Combine(_installRoot, ".tmp"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        { DiagnosticLog.Write("session-cache-cleanup-failed", error.GetType().Name); }
        finally { _quotaMutex.Dispose(); }
        }
    }

    private static void CleanupEmptyParents(string sessionRoot, string stopAt, string top)
    {
        string current = Path.GetDirectoryName(sessionRoot)!;
        string upper = Path.GetFullPath(top);
        while (current.StartsWith(upper + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            EnsureNoReparsePoints(Path.GetPathRoot(upper)!, current);
            if (!Directory.Exists(current) || IsReparsePoint(current) || Directory.EnumerateFileSystemEntries(current).Any()) break;
            Directory.Delete(current);
            current = Path.GetDirectoryName(current)!;
        }
        if (Directory.Exists(upper) && IsReparsePoint(upper) == false && !Directory.EnumerateFileSystemEntries(upper).Any())
        {
            var attributes = File.GetAttributes(upper);
            File.SetAttributes(upper, attributes & ~FileAttributes.Hidden);
            Directory.Delete(upper);
        }
    }

    public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
}
