using System.Text.Json;

namespace FastChessGui.Themes;

// Loads Theme records from JSON files. Throws ThemeException naming the
// file and the missing/invalid role so a bad theme fails fast, not silently.
public static class ThemeLoader
{
    static readonly string[] Required = new[]
    {
        // "dark" is a bool enforced by the deserializer; everything else is a hex role.
        "name", "background", "panel", "card", "text", "muted",
        "accent", "accentText", "secondary", "lightSquare", "darkSquare",
        "lastMove", "evalWhite", "evalBlack", "border", "success", "warning",
    };

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public sealed record Dto(
        string Name, bool Dark, string Background, string Panel, string Card,
        string Text, string Muted, string Accent, string AccentText, string Secondary,
        string LightSquare, string DarkSquare, string LastMove,
        string EvalWhite, string EvalBlack, string Border, string Success, string Warning);

    public static Theme Load(string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex)
        {
            throw new ThemeException(Path.GetFileName(path), $"cannot read: {ex.Message}");
        }
        return FromJson(json, Path.GetFileName(path));
    }

    static Theme FromJson(string json, string file)
    {
        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(json, Json);
        }
        catch (Exception ex)
        {
            throw new ThemeException(file, $"invalid JSON: {ex.Message}");
        }
        if (dto is null)
            throw new ThemeException(file, "empty document");

        var missing = Required.Where(r => IsBlank(Get(dto, r))).ToArray();
        if (missing.Length > 0)
            throw new ThemeException(file, $"missing roles: {string.Join(", ", missing)}");

        foreach (var role in Required.Where(r => r != "name" && r != "dark"))
        {
            var v = Get(dto, role)!;
            if (!IsHex(v))
                throw new ThemeException(file, $"role '{role}' is not #rrggbb: {v}");
        }

        return new Theme(dto.Name, dto.Dark, dto.Background, dto.Panel, dto.Card,
            dto.Text, dto.Muted, dto.Accent, dto.AccentText, dto.Secondary,
            dto.LightSquare, dto.DarkSquare, dto.LastMove,
            dto.EvalWhite, dto.EvalBlack, dto.Border, dto.Success, dto.Warning);
    }

    public static IReadOnlyList<Theme> LoadAll(string folder)
    {
        var list = new List<Theme>();
        foreach (var file in Directory.GetFiles(folder, "*.json").OrderBy(f => f))
            list.Add(Load(file));
        if (list.Count == 0)
            throw new ThemeException(folder, "no theme files found");
        return list;
    }

    public static IReadOnlyList<Theme> LoadEmbedded()
    {
        var asm = typeof(ThemeLoader).Assembly;
        var names = asm.GetManifestResourceNames().Where(n => n.EndsWith(".json")).OrderBy(n => n).ToList();
        if (names.Count == 0)
            throw new ThemeException("<embedded>", "no theme files found");
        var list = new List<Theme>();
        foreach (var name in names)
        {
            using var stream = asm.GetManifestResourceStream(name)
                ?? throw new ThemeException(name, "cannot open resource");
            using var reader = new StreamReader(stream);
            list.Add(FromJson(reader.ReadToEnd(), name));
        }
        return list;
    }

    static string? Get(Dto d, string role) => role switch
    {
        "name" => d.Name,
        "background" => d.Background,
        "panel" => d.Panel,
        "card" => d.Card,
        "text" => d.Text,
        "muted" => d.Muted,
        "accent" => d.Accent,
        "accentText" => d.AccentText,
        "secondary" => d.Secondary,
        "lightSquare" => d.LightSquare,
        "darkSquare" => d.DarkSquare,
        "lastMove" => d.LastMove,
        "evalWhite" => d.EvalWhite,
        "evalBlack" => d.EvalBlack,
        "border" => d.Border,
        "success" => d.Success,
        "warning" => d.Warning,
        _ => null, // dark is a bool, handled by the deserializer
    };

    static bool IsBlank(string? v) => string.IsNullOrWhiteSpace(v);

    static bool IsHex(string v) =>
        v.Length == 7 && v[0] == '#' && v.Skip(1).All(c => Uri.IsHexDigit(c));
}

public sealed class ThemeException(string file, string reason)
    : Exception($"Theme '{file}': {reason}");
