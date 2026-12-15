using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Security;

namespace Jinnangdai.Common.Runtime;

public sealed class UserCacheMaintenance : IDisposable
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromHours(12);
    private static readonly TimeSpan WorkspaceRetention = TimeSpan.FromDays(7);
    private static readonly TimeSpan LegacyWorkspaceRetention = TimeSpan.FromDays(30);
    private static readonly TimeSpan StagingRetention = TimeSpan.FromDays(7);
    private static readonly TimeSpan RuntimeRetention = TimeSpan.FromDays(30);
    private static readonly TimeSpan AtomicFileRetention = TimeSpan.FromDays(1);
    private const long RuntimeCacheLimitBytes = 1024L * 1024 * 1024;
    private const long RuntimeCacheTargetBytes = 768L * 1024 * 1024;
    private const long StagingLimitBytes = 1024L * 1024 * 1024;
    private const long StagingTargetBytes = 768L * 1024 * 1024;
    private readonly ClientLaunchContext _context;
    private readonly Timer _timer;
    private int _running;
    private bool _disposed;

    private UserCacheMaintenance(ClientLaunchContext context)
    {
        _context = context;
        _timer = new Timer(_ => QueueSweep(), null, SweepInterval, SweepInterval);
        QueueSweep();
    }

    public static UserCacheMaintenance Start(ClientLaunchContext context) => new(context);

    public static void CleanupNow(ClientLaunchContext context, DateTime utcNow)
    {
        string dataRoot = Path.GetFullPath(context.DataRoot);
        string localRoot = Path.GetFullPath(context.LocalRoot);
        string temporaryRoot = Path.Combine(dataRoot, ".tmp");
        int removed = 0;

        foreach (string purpose in new[] { "plugin-import", "plugin-download", "asset-fallback" })
            removed += CleanupGuidWorkspaces(Path.Combine(temporaryRoot, purpose), utcNow - WorkspaceRetention);

        removed += CleanupBackgroundMediaStaging(Path.Combine(dataRoot, "background-media"), utcNow - WorkspaceRetention);
        removed += CleanupOrphanBuiltInPlugins(Path.Combine(dataRoot, "builtin-plugins", "daxiaochao"), utcNow - RuntimeRetention);
        removed += CleanupAtomicFiles(Path.Combine(temporaryRoot, "runtime-cache"), utcNow - AtomicFileRetention);
        removed += CleanupAtomicFiles(Path.Combine(dataRoot, "runtime-cache"), utcNow - AtomicFileRetention);
        removed += CleanupStaging(Path.Combine(localRoot, "staging"), utcNow - StagingRetention);
        removed += CleanupRuntimeCaches(localRoot, context.RuntimeFolder, utcNow);

        if (removed > 0) DiagnosticLog.Write("user-cache-maintenance", $"removed={removed}");
    }

    private void QueueSweep()
    {
        if (_disposed || Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try { CleanupNow(_context, DateTime.UtcNow); }
            catch (Exception error) { DiagnosticLog.Write("user-cache-maintenance-failed", error.GetType().Name); }
            finally { Volatile.Write(ref _running, 0); }
        });
    }

    private static int CleanupGuidWorkspaces(string root, DateTime cutoffUtc)
    {
        if (!IsUsableDirectory(root)) return 0;
        int removed = 0;
        foreach (string candidate in Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly))
        {
            if (!Guid.TryParseExact(Path.GetFileName(candidate), "N", out _) ||
                !TryInspectTree(candidate, out _, out DateTime lastActivity) || HasActiveOwner(candidate)) continue;
            DateTime requiredAge = HasOwnerMarker(candidate) ? cutoffUtc : cutoffUtc - (LegacyWorkspaceRetention - WorkspaceRetention);
            if (lastActivity >= requiredAge) continue;
            if (TryDeleteTree(candidate)) removed++;
        }
        return removed;
    }

    private static int CleanupBackgroundMediaStaging(string root, DateTime cutoffUtc)
    {
        if (!IsUsableDirectory(root)) return 0;
        int removed = 0;
        foreach (string candidate in Directory.EnumerateDirectories(root, ".import-*", SearchOption.TopDirectoryOnly))
        {
            if (!IsMediaStagingName(Path.GetFileName(candidate), ".import-") ||
                HasActiveOwner(candidate) || !TryInspectTree(candidate, out _, out DateTime lastActivity) || lastActivity >= cutoffUtc) continue;
            if (TryDeleteTree(candidate)) removed++;
        }
        foreach (string asset in Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly))
        {
            if (!Guid.TryParseExact(Path.GetFileName(asset), "N", out _) || !IsUsableDirectory(asset)) continue;
            foreach (string candidate in Directory.EnumerateDirectories(asset, ".prepare-*", SearchOption.TopDirectoryOnly))
            {
                if (!IsMediaStagingName(Path.GetFileName(candidate), ".prepare-") ||
                    HasActiveOwner(candidate) || !TryInspectTree(candidate, out _, out DateTime lastActivity) || lastActivity >= cutoffUtc) continue;
                if (TryDeleteTree(candidate)) removed++;
            }
        }
        return removed;
    }

    private static bool IsMediaStagingName(string name, string prefix) =>
        name.StartsWith(prefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(name[prefix.Length..], "N", out _);

    private static int CleanupAtomicFiles(string root, DateTime cutoffUtc)
    {
        if (!IsUsableDirectory(root)) return 0;
        int removed = 0;
        foreach (string path in Directory.EnumerateFiles(root, "*.tmp", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(path);
            if (!Regex.IsMatch(name, @"^(?:current|last-known-good)\.json\.[0-9a-f]{32}\.tmp$", RegexOptions.CultureInvariant) ||
                IsReparsePoint(path)) continue;
            try
            {
                if (File.GetLastWriteTimeUtc(path) >= cutoffUtc) continue;
                File.Delete(path);
                removed++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    private static int CleanupOrphanBuiltInPlugins(string root, DateTime cutoffUtc)
    {
        if (!IsUsableDirectory(root)) return 0;
        var retained = new HashSet<string>(StringComparer.Ordinal);
        foreach (string pointer in new[] { "current.json", "last-known-good.json" })
        {
            string path = Path.Combine(root, pointer);
            try
            {
                if (IsReparsePoint(path) || new FileInfo(path).Length > 4096) continue;
                using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
                string? file = document.RootElement.GetProperty("file").GetString();
                if (file != null && Path.GetFileName(file) == file) retained.Add(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException) { }
        }

        int removed = 0;
        foreach (string path in Directory.EnumerateFiles(root, "*.user.js", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(path);
            if (!Regex.IsMatch(name, @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?-[0-9a-f]{64}\.user\.js$", RegexOptions.CultureInvariant) ||
                retained.Contains(name) || IsReparsePoint(path)) continue;
            try
            {
                if (File.GetLastWriteTimeUtc(path) >= cutoffUtc) continue;
                File.Delete(path);
                removed++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    private static int CleanupStaging(string root, DateTime cutoffUtc)
    {
        if (!IsUsableDirectory(root)) return 0;
        var candidates = new List<(string Path, long Bytes, DateTime LastActivity)>();
        foreach (string candidate in Directory.EnumerateDirectories(root, "session-*", SearchOption.TopDirectoryOnly))
        {
            var match = Regex.Match(Path.GetFileName(candidate), @"^session-(?<pid>[1-9][0-9]*)-(?<id>[0-9a-f]{32})$", RegexOptions.CultureInvariant);
            if (!match.Success || !int.TryParse(match.Groups["pid"].Value, out int pid) || IsProcessAlive(pid) ||
                !TryInspectTree(candidate, out long bytes, out DateTime lastActivity)) continue;
            if (HasUpdaterHandoff(candidate) && lastActivity >= DateTime.UtcNow.AddDays(-30)) continue;
            candidates.Add((candidate, bytes, lastActivity));
        }

        long total = candidates.Sum(candidate => candidate.Bytes);
        bool overLimit = total > StagingLimitBytes;
        int removed = 0;
        foreach (var candidate in candidates.OrderBy(candidate => candidate.LastActivity))
        {
            if (candidate.LastActivity >= cutoffUtc && (!overLimit || total <= StagingTargetBytes)) continue;
            if (TryDeleteTree(candidate.Path))
            {
                total = Math.Max(0, total - candidate.Bytes);
                removed++;
            }
        }
        return removed;
    }

    private static bool HasUpdaterHandoff(string directory)
    {
        try
        {
            return File.Exists(Path.Combine(directory, "apply_overwrite.cmd")) ||
                File.Exists(Path.Combine(directory, "Jinnangdai_Setup_Update.exe"));
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static int CleanupRuntimeCaches(string localRoot, string? currentRuntimeFolder, DateTime utcNow)
    {
        string cacheRoot = Path.Combine(localRoot, "runtime");
        string probe = RuntimeCachePreparer.GetCacheDirectory(cacheRoot, new string('a', 64));
        string runtimeRoot = Path.GetDirectoryName(probe)!;
        if (!IsUsableDirectory(runtimeRoot)) return 0;

        var activeRoots = GetActiveRuntimeRoots(currentRuntimeFolder);
        if (activeRoots == null) return 0;
        var candidates = new List<(string Path, string Id, long Bytes, DateTime LastActivity)>();
        foreach (string candidate in Directory.EnumerateDirectories(runtimeRoot, "*", SearchOption.TopDirectoryOnly))
        {
            string leaf = Path.GetFileName(candidate);
            if (!Regex.IsMatch(leaf, "^[0-9a-f]{24}$", RegexOptions.CultureInvariant) || activeRoots.Contains(Path.GetFullPath(candidate)) ||
                !TryInspectTree(candidate, out long bytes, out DateTime lastActivity)) continue;
            string ready = Path.Combine(candidate, ".ready");
            try
            {
                if (IsReparsePoint(ready)) continue;
                string id = File.ReadAllText(ready).Trim();
                if (id.Length != 64 || !Regex.IsMatch(id, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant) || !id.StartsWith(leaf, StringComparison.Ordinal)) continue;
                candidates.Add((candidate, id, bytes, lastActivity));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        long total = candidates.Sum(candidate => candidate.Bytes);
        bool overLimit = total > RuntimeCacheLimitBytes;
        int removed = 0;
        foreach (var candidate in candidates.OrderBy(candidate => candidate.LastActivity))
        {
            bool expired = candidate.LastActivity < utcNow - RuntimeRetention;
            if (!expired && (!overLimit || total <= RuntimeCacheTargetBytes)) continue;
            if (TryDeleteRuntimeCache(candidate.Path, candidate.Id))
            {
                total = Math.Max(0, total - candidate.Bytes);
                removed++;
            }
        }
        return removed;
    }

    private static bool TryDeleteRuntimeCache(string path, string identity)
    {
        using var gate = new Mutex(false, "Local\\Jinnangdai.Runtime." + identity);
        bool acquired;
        try { acquired = gate.WaitOne(0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) return false;
        try
        {
            string marker = Path.Combine(path, ".ready");
            if (IsReparsePoint(marker) || !File.Exists(marker) ||
                !File.ReadAllText(marker).Trim().Equals(identity, StringComparison.Ordinal)) return false;
            return TryDeleteTree(path);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        finally { gate.ReleaseMutex(); }
    }

    private static HashSet<string>? GetActiveRuntimeRoots(string? currentRuntimeFolder)
    {
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(currentRuntimeFolder)) active.Add(Path.GetFullPath(currentRuntimeFolder));
        active.Add(Path.GetFullPath(AppContext.BaseDirectory));
        try
        {
            foreach (Process process in Process.GetProcessesByName("Jinnangdai.Client"))
            {
                using (process)
                {
                    try
                    {
                        if (process.MainModule?.FileName is { Length: > 0 } executable)
                            active.Add(Path.GetDirectoryName(Path.GetFullPath(executable))!);
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { return null; }
                }
            }
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
        return active;
    }

    private static bool IsProcessAlive(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }

    private static bool HasActiveOwner(string directory)
    {
        string path = Path.Combine(directory, ".owner");
        try
        {
            if (!File.Exists(path) || IsReparsePoint(path)) return false;
            return !int.TryParse(File.ReadAllText(path), out int pid) || IsProcessAlive(pid);
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static bool HasOwnerMarker(string directory)
    {
        string path = Path.Combine(directory, ".owner");
        try { return File.Exists(path) && !IsReparsePoint(path); }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static bool IsUsableDirectory(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            string? current = fullPath;
            while (current != null)
            {
                if ((Directory.Exists(current) || File.Exists(current)) && IsReparsePoint(current)) return false;
                current = Path.GetDirectoryName(current);
            }
            return Directory.Exists(fullPath);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool TryInspectTree(string root, out long bytes, out DateTime lastActivity)
    {
        bytes = 0;
        lastActivity = DateTime.MinValue;
        try
        {
            if (!Directory.Exists(root) || IsReparsePoint(root)) return false;
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.TryPop(out string? directory))
            {
                var directoryInfo = new DirectoryInfo(directory);
                if (directoryInfo.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
                lastActivity = Max(lastActivity, directoryInfo.LastWriteTimeUtc);
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    var attributes = File.GetAttributes(entry);
                    if (attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
                    if (attributes.HasFlag(FileAttributes.Directory)) pending.Push(entry);
                    else
                    {
                        var file = new FileInfo(entry);
                        bytes = checked(bytes + file.Length);
                        lastActivity = Max(lastActivity, file.LastWriteTimeUtc);
                    }
                }
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OverflowException)
        {
            bytes = 0;
            lastActivity = DateTime.MinValue;
            return false;
        }
    }

    private static DateTime Max(DateTime left, DateTime right) => left >= right ? left : right;

    private static bool TryDeleteTree(string path)
    {
        if (!TryInspectTree(path, out _, out _)) return false;
        try { Directory.Delete(path, recursive: true); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Dispose();
    }
}
