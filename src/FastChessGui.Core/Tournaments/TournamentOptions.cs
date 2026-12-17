using System.Globalization;
using System.Text;
using FastChessGui.Session;

namespace FastChessGui.Tournaments;

public sealed record TournamentOptions(
    string Type = "roundrobin",          // roundrobin | gauntlet
    int Rounds = 1,
    int Games = 2,
    string TimeControl = "10+0.1",
    int Concurrency = 1,
    string? BookPath = null,
    string? BookFormat = null,           // epd | pgn
    bool DrawAdjudication = false,
    int DrawMoveNumber = 40,
    int DrawMoveCount = 8,
    int DrawScore = 10,
    bool ResignAdjudication = false,
    int ResignMoveCount = 3,
    int ResignScore = 600,
    bool Sprt = false,
    double Elo0 = 0.0,
    double Elo1 = 5.0,
    double Alpha = 0.05,
    double Beta = 0.05,
    string? PgnOut = null,
    string? ConfigFile = null,           // resume from saved config
    string? ConfigOut = null,            // write config snapshot on exit
    bool IncludeEvents = true,
    string LimitMode = "tc");            // tc | nodes | st | depth

// Builds the fastchess.exe command line for a tournament. Pure + tested.
public static class TournamentArgs
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Build(IReadOnlyList<EngineRecord> engines, TournamentOptions o)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(o.ConfigFile))
        {
            // Resume: the saved config already contains engines, TC and rounds.
            sb.Append($"-config {KV("file", o.ConfigFile!)} ");
            if (o.IncludeEvents)
                sb.Append("-events file=- info=true multipv=true interval=200 control=true");
            return sb.ToString().Trim();
        }

        if (engines.Count < 2)
            throw new ArgumentException("A tournament needs at least 2 engines.", nameof(engines));

        foreach (var e in engines)
        {
            sb.Append("-engine ");
            sb.Append($"{KV("cmd", e.Path)} {KV("name", e.Name)} ");
            if (!string.IsNullOrWhiteSpace(e.Args)) sb.Append($"{KV("args", e.Args!)} ");
            if (!string.IsNullOrWhiteSpace(e.Dir)) sb.Append($"{KV("dir", e.Dir!)} ");
            if (e.Options is not null)
                foreach (var kv in e.Options)
                    sb.Append($"{KV($"option.{kv.Key}", kv.Value)} ");
            if (e.OptionSchema is not null)
            {
                foreach (var opt in e.OptionSchema)
                {
                    if ((opt.Name == "UCI_ShowWDL" || opt.Name == "UCI_ShowEPS" || opt.Name == "UCI_ShowMovesLeft") &&
                        (e.Options is null || !e.Options.Keys.Any(k => string.Equals(k, opt.Name, StringComparison.OrdinalIgnoreCase))))
                    {
                        sb.Append($"{KV($"option.{opt.Name}", "true")} ");
                    }
                }
            }
        }

        var limitArg = FormatEachLimit(o.LimitMode, o.TimeControl);
        sb.Append($"-each {limitArg} ");
        sb.Append($"-tournament {o.Type} ");
        sb.Append($"-rounds {o.Rounds} -games {o.Games} -concurrency {o.Concurrency} ");

        if (!string.IsNullOrWhiteSpace(o.BookPath))
            sb.Append($"-openings {KV("file", o.BookPath!)} {KV("format", o.BookFormat ?? "epd")} ");
        if (o.DrawAdjudication)
            sb.Append($"-draw movenumber={o.DrawMoveNumber} movecount={o.DrawMoveCount} score={o.DrawScore} ");
        if (o.ResignAdjudication)
            sb.Append($"-resign movecount={o.ResignMoveCount} score={o.ResignScore} ");
        if (o.Sprt)
            sb.Append($"-sprt elo0={F(o.Elo0)} elo1={F(o.Elo1)} alpha={F(o.Alpha)} beta={F(o.Beta)} ");
        if (!string.IsNullOrWhiteSpace(o.PgnOut))
            sb.Append($"-pgnout {KV("file", o.PgnOut!)} ");
        if (!string.IsNullOrWhiteSpace(o.ConfigOut))
            sb.Append($"-config {KV("outname", o.ConfigOut!)} ");

        if (o.IncludeEvents)
            sb.Append("-events file=- info=true multipv=true interval=200 control=true");
        return sb.ToString().Trim();
    }

    static string FormatEachLimit(string? limitMode, string? rawValue)
    {
        var value = (rawValue ?? string.Empty).Trim();
        var mode = (limitMode ?? "tc").Trim().ToLowerInvariant();

        // Allow typing an explicit fastchess prefix (e.g. "nodes=1000", "st=1", "depth=10")
        // even when LimitMode is left on "tc".
        if (value.StartsWith("nodes=", StringComparison.OrdinalIgnoreCase))
        {
            mode = "nodes";
            value = value["nodes=".Length..].Trim();
        }
        else if (value.StartsWith("st=", StringComparison.OrdinalIgnoreCase))
        {
            mode = "st";
            value = value["st=".Length..].Trim();
        }
        else if (value.StartsWith("movetime=", StringComparison.OrdinalIgnoreCase))
        {
            mode = "st";
            var msText = value["movetime=".Length..].Trim();
            if (double.TryParse(msText, NumberStyles.Float, Inv, out var ms) && ms > 0)
                value = F(ms / 1000.0);
        }
        else if (value.StartsWith("depth=", StringComparison.OrdinalIgnoreCase))
        {
            mode = "depth";
            value = value["depth=".Length..].Trim();
        }
        else if (value.StartsWith("plies=", StringComparison.OrdinalIgnoreCase))
        {
            mode = "depth";
            value = value["plies=".Length..].Trim();
        }
        else if (value.StartsWith("tc=", StringComparison.OrdinalIgnoreCase))
        {
            mode = "tc";
            value = value["tc=".Length..].Trim();
        }

        switch (mode)
        {
            case "nodes":
                if (!TryParseNodeCount(value, out var nodes))
                    throw new ArgumentException($"Invalid node limit '{rawValue}' (use e.g. 1000, 10000, 10k).", nameof(rawValue));
                return KV("nodes", nodes.ToString(Inv));

            case "st":
            case "movetime":
                if (!double.TryParse(value.TrimEnd('s', 'S'), NumberStyles.Float, Inv, out var secs) || secs <= 0 || !double.IsFinite(secs))
                    throw new ArgumentException($"Invalid movetime '{rawValue}' (seconds per move, e.g. 0.5 or 1).", nameof(rawValue));
                return KV("st", F(secs));

            case "depth":
            case "plies":
                if (!int.TryParse(value, NumberStyles.Integer, Inv, out var plies) || plies <= 0)
                    throw new ArgumentException($"Invalid depth '{rawValue}' (positive ply count, e.g. 8 or 12).", nameof(rawValue));
                return KV("depth", plies.ToString(Inv));

            default:
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Time control cannot be empty (e.g. 10+0.1).", nameof(rawValue));
                return KV("tc", value);
        }
    }

    public static bool TryParseNodeCount(string? text, out long nodes)
    {
        nodes = 0;
        var s = (text ?? string.Empty).Trim().Replace(",", string.Empty).Replace("_", string.Empty);
        if (s.Length == 0)
            return false;
        long mult = 1;
        if (s.EndsWith("k", StringComparison.OrdinalIgnoreCase))
        {
            mult = 1_000;
            s = s[..^1].Trim();
        }
        else if (s.EndsWith("m", StringComparison.OrdinalIgnoreCase))
        {
            mult = 1_000_000;
            s = s[..^1].Trim();
        }
        if (mult == 1)
        {
            if (!long.TryParse(s, NumberStyles.Integer, Inv, out var exact) || exact <= 0)
                return false;
            nodes = exact;
            return true;
        }
        if (!double.TryParse(s, NumberStyles.Float, Inv, out var scaled) || !double.IsFinite(scaled) || scaled <= 0)
            return false;
        var prod = Math.Round(scaled * mult, MidpointRounding.AwayFromZero);
        if (prod < 1 || prod > long.MaxValue)
            return false;
        nodes = (long)prod;
        return true;
    }

    // Quotes the WHOLE key=value token so option names with spaces (e.g.
    // "Move Overhead") survive Windows argv splitting as one argument.
    static string KV(string key, string value) => Quote($"{key}={value}");

    static string F(double v) => v.ToString("0.####", Inv);

    static string Quote(string s) => s.Contains(' ') || s.Contains('"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;
}
