using System.Globalization;

namespace FastChessGui.Models;

public enum TimeControlKind
{
    Clock,
    Movetime,
    Nodes,
}

// Parsed fastchess/GUI time control: clock ("5:00+0", "3:00+2", "10+0.1",
// "0:30+1", "5m+0"), fixed movetime ("movetime=1000" ms) or fixed nodes ("nodes=400").
public sealed record TimeControlSpec(
    string Raw,
    TimeControlKind Kind,
    int InitialMs,
    int IncrementMs,
    int FixedLimit)
{
    public static IReadOnlyList<string> Presets { get; } = new[]
    {
        "5:00+0", "3:00+2", "1:00+0", "10:00+0", "0:30+1", "10+0.1", "movetime=1000", "nodes=400", "nodes=1000", "nodes=10000",
    };

    // Human-playable default (5 minutes) while preserving fastchess seconds syntax for bare numbers.
    public static TimeControlSpec Default { get; } = new("5:00+0", TimeControlKind.Clock, 300_000, 0, 0);

    public bool IsClock => Kind == TimeControlKind.Clock;

    public static TimeControlSpec Parse(string? text) =>
        TryParse(text, out var spec)
            ? spec
            : throw new ArgumentException($"Invalid time control: '{text}'", nameof(text));

    public static bool TryParse(string? text, out TimeControlSpec spec)
    {
        spec = Default;
        var raw = (text ?? string.Empty).Trim();
        if (raw.Length == 0)
            return false;
        var lower = raw.ToLowerInvariant();

        if (lower.StartsWith("movetime=", StringComparison.Ordinal))
        {
            if (!int.TryParse(lower["movetime=".Length..].Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var ms) || ms <= 0)
                return false;
            spec = new TimeControlSpec(raw, TimeControlKind.Movetime, 0, 0, ms);
            return true;
        }
        if (lower.StartsWith("nodes=", StringComparison.Ordinal))
        {
            if (!FastChessGui.Tournaments.TournamentArgs.TryParseNodeCount(lower["nodes=".Length..], out var n) || n <= 0 || n > int.MaxValue)
                return false;
            spec = new TimeControlSpec(raw, TimeControlKind.Nodes, 0, 0, (int)n);
            return true;
        }

        var plus = raw.IndexOf('+');
        if (plus >= 0 && raw.IndexOf('+', plus + 1) >= 0)
            return false;
        var baseText = plus >= 0 ? raw[..plus].Trim() : raw;
        var incText = plus >= 0 ? raw[(plus + 1)..].Trim() : "0";
        if (!TrySeconds(baseText, out var baseMs) || baseMs <= 0)
            return false;
        if (!TrySeconds(incText, out var incMs) || incMs < 0)
            return false;
        spec = new TimeControlSpec(raw, TimeControlKind.Clock, baseMs, incMs, 0);
        return true;
    }

    // Seconds ("3", "0.1", "3s"), minutes ("5m"), or minutes:seconds ("5:00", "0:30", "1:30.5").
    static bool TrySeconds(string text, out int ms)
    {
        ms = 0;
        if (text.Length == 0)
            return false;
        double seconds;
        if (text.Contains(':'))
        {
            var parts = text.Split(':');
            if (parts.Length != 2)
                return false;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mins) || mins < 0)
                return false;
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var secs) ||
                secs < 0 || secs >= 60)
                return false;
            seconds = mins * 60.0 + secs;
        }
        else if (text.EndsWith('m') || text.EndsWith('M'))
        {
            if (!double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var mins) || mins < 0)
                return false;
            seconds = mins * 60.0;
        }
        else if (text.EndsWith('s') || text.EndsWith('S'))
        {
            if (!double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds < 0)
                return false;
        }
        else
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds < 0)
                return false;
        }
        var total = seconds * 1000.0;
        if (total > int.MaxValue)
            return false;
        ms = (int)Math.Round(total, MidpointRounding.AwayFromZero);
        return true;
    }

    public string ClockLabel
    {
        get
        {
            if (Kind == TimeControlKind.Nodes)
                return $"{FixedLimit}n";
            if (Kind == TimeControlKind.Movetime)
                return FixedLimit % 1000 == 0 ? $"{FixedLimit / 1000}s" : $"{FixedLimit / 1000.0:0.0}s";
            return Raw;
        }
    }
}
