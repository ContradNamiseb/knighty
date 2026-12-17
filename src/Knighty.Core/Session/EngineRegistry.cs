using System.Text.Json;

namespace Knighty.Session;

public sealed record EngineRecord(
    string Name,
    string Path,
    string? Args = null,
    string? Dir = null,
    IReadOnlyDictionary<string, string>? Options = null,
    bool? Compliant = null,
    List<EngineOptionInfo>? OptionSchema = null);

// Persisted engine list (engines.json): name, executable path, args, working
// dir, saved UCI options and last compliance badge. Safe to edit by hand too.
public sealed class EngineRegistry
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    readonly string file;
    readonly List<EngineRecord> engines = new();

    public EngineRegistry(string filePath)
    {
        file = filePath;
        Load();
    }

    public IReadOnlyList<EngineRecord> Engines => engines;

    public void Reload() => Load();

    public static string DefaultPath =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Knighty", "engines.json");

    static string LegacyDefaultPath =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FastChessGui", "engines.json");

    public static bool TryMigrateLegacyFile(string targetPath, string legacyPath)
    {
        if (File.Exists(targetPath) || !File.Exists(legacyPath))
            return false;
        try
        {
            var dir = System.IO.Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.Copy(legacyPath, targetPath, overwrite: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Save()
    {
        var dir = System.IO.Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(engines, Json));
    }

    void Load()
    {
        engines.Clear();
        if (!File.Exists(file))
        {
            // One-time seamless migration from legacy folder if present.
            if (string.Equals(file, DefaultPath, StringComparison.OrdinalIgnoreCase))
                TryMigrateLegacyFile(file, LegacyDefaultPath);
            if (!File.Exists(file))
                return;
        }
        try
        {
            var list = JsonSerializer.Deserialize<List<EngineRecord>>(File.ReadAllText(file), Json);
            if (list is not null)
                engines.AddRange(list.Where(e => !string.IsNullOrWhiteSpace(e.Name) && !string.IsNullOrWhiteSpace(e.Path)));
        }
        catch (JsonException)
        {
            // Corrupt file: keep an empty list; next save overwrites.
        }
    }

    public EngineRecord? Find(string name) =>
        engines.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    public void AddOrUpdate(EngineRecord record)
    {
        var i = engines.FindIndex(e => string.Equals(e.Name, record.Name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0)
            engines[i] = record;
        else
            engines.Add(record);
        Save();
    }

    public bool Remove(string name)
    {
        var i = engines.FindIndex(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (i < 0)
            return false;
        engines.RemoveAt(i);
        Save();
        return true;
    }

    public IEnumerable<string> Validate()
    {
        foreach (var e in engines)
        {
            yield return File.Exists(e.Path)
                ? $"OK {e.Name}: {e.Path}"
                : $"MISSING {e.Name}: {e.Path}";
        }
    }
}
