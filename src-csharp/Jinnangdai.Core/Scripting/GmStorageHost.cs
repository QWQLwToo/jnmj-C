using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Jinnangdai.Core.Scripting;

public class GmStorageHost
{
    private readonly string _storageRoot;
    private readonly ConcurrentDictionary<string, Dictionary<string, object?>> _caches = new();
    private readonly object _lock = new();
    public string? LastPersistenceError { get; private set; }

    public GmStorageHost(string? storageRoot = null)
    {
        if (string.IsNullOrEmpty(storageRoot))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _storageRoot = Path.Combine(appData, "jinnangdai-micro", "gm-storage");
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
        return _caches.GetOrAdd(key, _ =>
        {
            string file = GetFilePath(slot, scriptId);
            if (File.Exists(file))
            {
                try
                {
                    string json = File.ReadAllText(file);
                    return JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? new();
                }
                catch { /* ignored */ }
            }
            return new();
        });
    }

    public object? GetValue(int slot, string scriptId, string propKey, object? defaultValue)
    {
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            return store.TryGetValue(propKey, out var val) ? val : defaultValue;
        }
    }

    public void SetValue(int slot, string scriptId, string propKey, object? value)
    {
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            store[propKey] = value;
            Save(slot, scriptId, store);
        }
    }

    public void DeleteValue(int slot, string scriptId, string propKey)
    {
        lock (_lock)
        {
            var store = GetStore(slot, scriptId);
            if (store.Remove(propKey))
            {
                Save(slot, scriptId, store);
            }
        }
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
            return new Dictionary<string, object?>(store);
        }
    }

    private void Save(int slot, string scriptId, Dictionary<string, object?> store)
    {
        try
        {
            string file = GetFilePath(slot, scriptId);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string json = JsonSerializer.Serialize(store, new JsonSerializerOptions { WriteIndented = true });
            string tmp = $"{file}.tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, file, true);
            LastPersistenceError = null;
        }
        catch (Exception ex) { LastPersistenceError = ex.Message; }
    }
}
