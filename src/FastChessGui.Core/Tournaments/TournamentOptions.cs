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
    bool IncludeEvents = true);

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
        }

        sb.Append($"-each {KV("tc", o.TimeControl)} ");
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

    // Quotes the WHOLE key=value token so option names with spaces (e.g.
    // "Move Overhead") survive Windows argv splitting as one argument.
    static string KV(string key, string value) => Quote($"{key}={value}");

    static string F(double v) => v.ToString("0.####", Inv);

    static string Quote(string s) => s.Contains(' ') || s.Contains('"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;
}
