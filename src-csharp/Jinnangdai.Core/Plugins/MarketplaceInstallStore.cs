using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jinnangdai.Core.Plugins;

public sealed record MarketplacePlugin(string Id, bool Installed, bool Explicit, long Revision, string Name = "", bool Available = false, string Version = "", string Description = "", bool Enabled = true);
public sealed record MarketplaceCatalogEntry(string Name, string Version = "", string Description = "", bool? Installed = null);
public sealed record MarketplaceSnapshot(long Revision, Dictionary<string, MarketplacePlugin> Plugins, HashSet<string> MigratedProfiles, string CatalogVersion = "0.0.0", DateTimeOffset? SyncedAt = null);

// Installation flags are the only shared game data. A false explicit record is a tombstone,
// so opening an old account cannot resurrect a plugin the user has removed.
public sealed class MarketplaceInstallStore
{
    private readonly string _path;
    private readonly string _mutexName;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    public event Action? Changed;
    public string? LastError { get; private set; }

    public MarketplaceInstallStore(string? path = null)
    {
        _path = Path.GetFullPath(path ?? Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "marketplace-installs.json"));
        _mutexName = "Local\\JND-Market-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_path.ToUpperInvariant())));
    }

    public MarketplaceSnapshot Read() => WithLock(Load);
    public static bool ValidId(string id) => id.Length is > 0 and <= 128 && Regex.IsMatch(id, @"^[A-Za-z0-9_.:-]+$");

    public MarketplaceSnapshot Migrate(string profile, IReadOnlyDictionary<string, bool> legacy)
    {
        if (string.IsNullOrWhiteSpace(profile) || profile.Length > 512 || legacy.Count > 1000) throw new InvalidDataException("市场插件迁移数据无效");
        return Mutate(state =>
        {
            bool firstImport = state.MigratedProfiles.Add(profile);
            bool changed = firstImport;
            // The old runtime and the shared native store use "background".
            // 1.8.0 renamed the localStorage key within the same plug-in store.
            // Revisit this alias once even for profiles already imported by 1.7.
            if (state.MigratedProfiles.Add("background-id-v30|" + profile))
            {
                changed = true;
                if ((!state.Plugins.TryGetValue("background", out var background) || !background.Explicit) &&
                    (legacy.TryGetValue("background-ol", out var enabled) || legacy.TryGetValue("background", out enabled)))
                    state.Plugins["background"] = (background ?? new("background", false, false, 0)) with
                    { Installed = enabled, Explicit = !enabled, Revision = state.Revision + 1 };
            }
            if (!firstImport) return changed;
            foreach (var (id, installed) in legacy)
            {
                if (id is "background" or "background-ol" || !ValidId(id)) continue;
                if (state.Plugins.TryGetValue(id, out var previous) && (previous.Explicit || previous.Installed)) continue;
                // Unlike the default-on background, an optional plug-in's old false is not a tombstone.
                if (installed) state.Plugins[id] = new(id, true, false, state.Revision + 1);
            }
            return changed;
        });
    }

    public MarketplaceSnapshot SetInstalled(string id, bool installed, long? expectedRevision = null)
    {
        if (!ValidId(id)) throw new InvalidDataException("市场插件标识无效");
        return Mutate(state =>
        {
            if (expectedRevision != null && expectedRevision != state.Revision) throw new InvalidOperationException("插件状态已变化，请重试");
            state.Plugins.TryGetValue(id, out var previous);
            state.Plugins[id] = (previous ?? new(id, false, false, 0, id)) with { Installed = installed, Enabled = true, Explicit = true, Revision = state.Revision + 1 };
            return true;
        });
    }

    public MarketplaceSnapshot SetEnabled(string id, bool enabled, long? expectedRevision = null)
    {
        if (!ValidId(id)) throw new InvalidDataException("市场插件标识无效");
        return Mutate(state =>
        {
            if (expectedRevision != null && expectedRevision != state.Revision) throw new InvalidOperationException("插件状态已变化，请重试");
            if (!state.Plugins.TryGetValue(id, out var plugin) || !plugin.Installed)
                throw new InvalidOperationException("请先安装该插件");
            if (plugin.Enabled == enabled) return false;
            state.Plugins[id] = plugin with { Enabled = enabled, Explicit = true, Revision = state.Revision + 1 };
            return true;
        });
    }

    public MarketplaceSnapshot UpdateCatalog(string version, IReadOnlyDictionary<string, string> names)
        => UpdateCatalog(version, names.ToDictionary(p => p.Key, p => new MarketplaceCatalogEntry(p.Value)));

    public MarketplaceSnapshot UpdateCatalog(string version, IReadOnlyDictionary<string, MarketplaceCatalogEntry> names)
    {
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+(?:\.\d+)?(?:-[\w.-]+)?$") || names.Count > 1000) throw new InvalidDataException("市场插件目录无效");
        return Mutate(state =>
        {
            if (Scripting.RuntimePayloadStore.IsNewer(state.CatalogVersion, version)) return false;
            bool changed = state.CatalogVersion != version;
            foreach (var (id, previous) in state.Plugins.ToArray())
            {
                bool available = names.ContainsKey(id);
                if (previous.Available != available) { state.Plugins[id] = previous with { Available = available }; changed = true; }
            }
            foreach (var (id, entry) in names)
            {
                if (!ValidId(id)) continue;
                string Clean(string value, int limit) => new(value.Where(c => !char.IsControl(c)).Take(limit).ToArray());
                string label = Clean(entry.Name, 160);
                state.Plugins.TryGetValue(id, out var previous);
                previous ??= new(id, false, false, 0);
                var next = previous with { Name = label, Available = true, Version = Clean(entry.Version, 64), Description = Clean(entry.Description, 1000),
                    Installed = previous.Revision == 0 ? entry.Installed ?? previous.Installed : previous.Installed };
                if (next != previous || !state.Plugins.ContainsKey(id)) { state.Plugins[id] = next; changed = true; }
            }
            _catalogVersion = version;
            return changed;
        });
    }
    private string? _catalogVersion;

    private MarketplaceSnapshot Mutate(Func<MarketplaceSnapshot, bool> mutation)
    {
        bool changed = false;
        var result = WithLock(() =>
        {
            _catalogVersion = null;
            var state = Load();
            if (!mutation(state)) return state;
            var next = state with { Revision = checked(state.Revision + 1), CatalogVersion = _catalogVersion ?? state.CatalogVersion,
                SyncedAt = _catalogVersion != null ? DateTimeOffset.UtcNow : state.SyncedAt };
            Save(next);
            changed = true;
            return next;
        });
        if (changed) Changed?.Invoke();
        return result;
    }

    private MarketplaceSnapshot Load()
    {
        bool exists = false;
        foreach (string path in new[] { _path, _path + ".bak" })
        {
            if (!File.Exists(path)) continue;
            exists = true;
            try
            {
                if (new FileInfo(path).Length > 2 * 1024 * 1024) continue;
                var state = JsonSerializer.Deserialize<MarketplaceSnapshot>(File.ReadAllText(path), JsonOptions);
                if (state is null || state.Revision < 0 || state.Plugins is null || state.MigratedProfiles is null || state.Plugins.Count > 1000 ||
                    state.Plugins.Any(p => !ValidId(p.Key) || p.Value.Id != p.Key)) continue;
                LastError = path == _path ? null : "市场插件记录已从备份恢复";
                return state;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (JsonException) { }
        }
        if (exists) throw new InvalidDataException("市场插件清单及备份无法读取。请保留文件并修复，未清空安装状态。");
        return new(0, new(StringComparer.Ordinal), new(StringComparer.Ordinal));
    }

    private void Save(MarketplaceSnapshot state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            { JsonSerializer.Serialize(stream, state); stream.Flush(true); }
            // Copy a validated previous state, including when recovering a corrupt primary.
            string backup = _path + ".bak.tmp";
            File.WriteAllText(backup, JsonSerializer.Serialize(Load()));
            File.Move(backup, _path + ".bak", true);
            File.Move(temporary, _path, true);
            LastError = null;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private T WithLock<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, _mutexName);
        bool entered = false;
        try
        {
            try { entered = mutex.WaitOne(TimeSpan.FromSeconds(10)); } catch (AbandonedMutexException) { entered = true; }
            if (!entered) throw new IOException("市场插件清单正忙，请重试");
            return action();
        }
        catch (Exception ex) { LastError = ex.Message; throw; }
        finally { if (entered) mutex.ReleaseMutex(); }
    }
}
