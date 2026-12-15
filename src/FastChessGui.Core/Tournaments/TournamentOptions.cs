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
        if (engines.Count < 2)
            throw new ArgumentException("A tournament needs at least 2 engines.", nameof(engines));

        var sb = new StringBuilder();
        foreach (var e in engines)
        {
            sb.Append("-engine ");
            sb.Append($"cmd={Quote(e.Path)} ");
            sb.Append($"name={Quote(e.Name)} ");
            if (!string.IsNullOrWhiteSpace(e.Args)) sb.Append($"args={Quote(e.Args)} ");
            if (!string.IsNullOrWhiteSpace(e.Dir)) sb.Append($"dir={Quote(e.Dir)} ");
            if (e.Options is not null)
                foreach (var kv in e.Options)
                    sb.Append($"option.{kv.Key}={Quote(kv.Value)} ");
        }

        sb.Append($"-each tc={Quote(o.TimeControl)} ");
        sb.Append($"-tournament {o.Type} ");
        sb.Append($"-rounds {o.Rounds} -games {o.Games} -concurrency {o.Concurrency} ");

        if (!string.IsNullOrWhiteSpace(o.BookPath))
        {
            sb.Append($"-openings file={Quote(o.BookPath)} format={o.BookFormat ?? "epd"} ");
        }
        if (o.DrawAdjudication)
            sb.Append($"-draw movenumber={o.DrawMoveNumber} movecount={o.DrawMoveCount} score={o.DrawScore} ");
        if (o.ResignAdjudication)
            sb.Append($"-resign movecount={o.ResignMoveCount} score={o.ResignScore} ");
        if (o.Sprt)
            sb.Append($"-sprt elo0={F(o.Elo0)} elo1={F(o.Elo1)} alpha={F(o.Alpha)} beta={F(o.Beta)} ");
        if (!string.IsNullOrWhiteSpace(o.PgnOut))
            sb.Append($"-pgnout file={Quote(o.PgnOut)} ");
        if (!string.IsNullOrWhiteSpace(o.ConfigFile))
            sb.Append($"-config file={Quote(o.ConfigFile)} ");
        else if (!string.IsNullOrWhiteSpace(o.ConfigOut))
            sb.Append($"-config outname={Quote(o.ConfigOut)} ");

        if (o.IncludeEvents)
            sb.Append("-events file=- info=true multipv=true interval=200");
        return sb.ToString().Trim();
    }

    static string F(double v) => v.ToString("0.####", Inv);

    static string Quote(string s) => s.Contains(' ') || s.Contains('"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;
}
