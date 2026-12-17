using System.Text.Json;

namespace Knighty.Models;

/// <summary>
/// Pure proportional pane-sizing and drag-clamping math for Arena-style
/// resizable splitters. Kept in Core so it is unit-tested independently of UI.
/// </summary>
public static class SplitLayout
{
    public static double ResolveSize(
        double containerSize,
        double ratio,
        double minTarget,
        double minOther,
        double reserved = 0)
    {
        var available = Math.Max(0, containerSize - reserved);
        if (available <= 0)
            return minTarget;

        var clampedRatio = Math.Clamp(ratio, 0.05, 0.95);
        if (available < minTarget + minOther)
        {
            var proportional = available * clampedRatio;
            var floor = Math.Min(minTarget, available * 0.2);
            var ceiling = Math.Max(floor, available - Math.Min(minOther, available * 0.2));
            return Math.Clamp(proportional, floor, ceiling);
        }

        var maxTarget = available - minOther;
        return Math.Clamp(available * clampedRatio, minTarget, maxTarget);
    }

    public static (double NewSize, double NewRatio) ApplyDrag(
        double containerSize,
        double dragStartSize,
        double totalDelta,
        bool invertDelta,
        double minTarget,
        double minOther,
        double reserved = 0)
    {
        var available = Math.Max(1, containerSize - reserved);
        var proposed = invertDelta ? dragStartSize - totalDelta : dragStartSize + totalDelta;

        double clamped;
        if (available < minTarget + minOther)
        {
            var floor = Math.Min(minTarget, available * 0.2);
            var ceiling = Math.Max(floor, available - Math.Min(minOther, available * 0.2));
            clamped = Math.Clamp(proposed, floor, ceiling);
        }
        else
        {
            clamped = Math.Clamp(proposed, minTarget, available - minOther);
        }

        var ratio = Math.Clamp(clamped / available, 0.05, 0.95);
        return (clamped, ratio);
    }

    public static double ClampFixed(double value, double min, double max, double containerSize, double minOther)
    {
        var effectiveMax = Math.Max(min, Math.Min(max, containerSize - minOther));
        return Math.Clamp(value, min, effectiveMax);
    }
}

public sealed class LayoutPreferences
{
    public const double DefaultMainRightDockRatio = 0.30;
    public const double DefaultMainConsoleHeight = 150;
    public const double DefaultTournamentControlRatio = 0.34;
    public const double DefaultTournamentWatchNotationRatio = 0.26;
    public const double DefaultTournamentEvalGraphHeight = 68;
    public const double DefaultEnginesFormRatio = 0.62;

    public double MainRightDockRatio { get; set; } = DefaultMainRightDockRatio;
    public double MainConsoleHeight { get; set; } = DefaultMainConsoleHeight;
    public double TournamentControlRatio { get; set; } = DefaultTournamentControlRatio;
    public double TournamentWatchNotationRatio { get; set; } = DefaultTournamentWatchNotationRatio;
    public double TournamentEvalGraphHeight { get; set; } = DefaultTournamentEvalGraphHeight;
    public double EnginesFormRatio { get; set; } = DefaultEnginesFormRatio;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Knighty",
        "layout.json");

    static string LegacyDefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FastChessGui",
        "layout.json");

    public void ClampAll()
    {
        MainRightDockRatio = SanitizeRatio(MainRightDockRatio, DefaultMainRightDockRatio);
        MainConsoleHeight = SanitizeFixed(MainConsoleHeight, 80, 360, DefaultMainConsoleHeight);
        TournamentControlRatio = SanitizeRatio(TournamentControlRatio, DefaultTournamentControlRatio);
        TournamentWatchNotationRatio = SanitizeRatio(TournamentWatchNotationRatio, DefaultTournamentWatchNotationRatio);
        TournamentEvalGraphHeight = SanitizeFixed(TournamentEvalGraphHeight, 44, 220, DefaultTournamentEvalGraphHeight);
        EnginesFormRatio = SanitizeRatio(EnginesFormRatio, DefaultEnginesFormRatio);
    }

    static double SanitizeRatio(double v, double fallback) =>
        double.IsFinite(v) ? Math.Clamp(v, 0.12, 0.78) : fallback;

    static double SanitizeFixed(double v, double min, double max, double fallback) =>
        double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;

    public static LayoutPreferences Load(string? path = null)
    {
        var p = path ?? DefaultPath;
        try
        {
            if (!File.Exists(p) && path is null)
                Knighty.Session.EngineRegistry.TryMigrateLegacyFile(p, LegacyDefaultPath);
            if (File.Exists(p))
            {
                var json = File.ReadAllText(p);
                var loaded = JsonSerializer.Deserialize<LayoutPreferences>(json);
                if (loaded is not null)
                {
                    loaded.ClampAll();
                    return loaded;
                }
            }
        }
        catch { }
        return new LayoutPreferences();
    }

    public void Save(string? path = null)
    {
        var p = path ?? DefaultPath;
        try
        {
            ClampAll();
            var dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(p, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
