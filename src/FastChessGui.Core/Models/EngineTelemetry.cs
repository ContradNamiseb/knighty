using System.Globalization;
using FastChessGui.Session;
using FastChessGui.Tournaments;
using FastChessGui.Uci;

namespace FastChessGui.Models;

/// <summary>
/// Live engine search telemetry for player bars (Eval, Depth/SelDepth, WDL,
/// NPS, EPS, MovesLeft, Nodes). All scores and WDL are White POV.
/// </summary>
public sealed record EngineTelemetry(
    UciScore? Score,
    int Depth,
    int? SelDepth = null,
    long? Nodes = null,
    long? Nps = null,
    long? Eps = null,
    int? WdlWin = null,
    int? WdlDraw = null,
    int? WdlLoss = null,
    int? MovesLeft = null,
    int? Hashfull = null,
    long? TbHits = null)
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public bool HasWdl => WdlWin is not null && WdlDraw is not null && WdlLoss is not null;

    public static EngineTelemetry FromEngineInfo(EngineInfo info) => new(
        new UciScore(info.IsMate, info.ScoreValue, info.Bound),
        info.Depth,
        info.SelDepth,
        info.Nodes,
        info.Nps,
        info.Eps,
        info.WdlWin,
        info.WdlDraw,
        info.WdlLoss,
        info.MovesLeft,
        info.Hashfull,
        info.TbHits);

    public static EngineTelemetry FromThinking(ThinkingUpdate t) => new(
        t.Score,
        t.Depth,
        t.SelDepth,
        t.Nodes,
        t.Nps,
        t.Eps,
        t.WdlWin,
        t.WdlDraw,
        t.WdlLoss,
        t.MovesLeft,
        t.Hashfull,
        t.TbHits);

    public string EvalText
    {
        get
        {
            if (Score is null) return string.Empty;
            if (Score.IsMate)
                return Score.Value > 0 ? $"#M{Score.Value}" : $"-M{Math.Abs(Score.Value)}";
            var sign = Score.Value >= 0 ? "+" : "-";
            var abs = Math.Abs(Score.Value);
            return $"{sign}{abs / 100}.{abs % 100:D2}";
        }
    }

    public string WdlText
    {
        get
        {
            if (!HasWdl) return string.Empty;
            var w = WdlWin!.Value / 10.0;
            var d = WdlDraw!.Value / 10.0;
            var l = WdlLoss!.Value / 10.0;
            return $"WDL {w:0.#}/{d:0.#}/{l:0.#}%";
        }
    }

    public string DepthText =>
        Depth <= 0 ? string.Empty
        : SelDepth is > 0 ? $"d{Depth}/{SelDepth}"
        : $"d{Depth}";

    public static string FormatRate(long value)
    {
        if (value >= 1_000_000_000)
            return (value / 1_000_000_000.0).ToString("0.00", Inv) + "G";
        if (value >= 1_000_000)
            return (value / 1_000_000.0).ToString("0.00", Inv) + "M";
        if (value >= 1_000)
            return (value / 1_000.0).ToString("0.0", Inv) + "k";
        return value.ToString(Inv);
    }

    /// <summary>
    /// Compact 1-line summary for the player bar middle space:
    /// e.g. "+0.42 · d14/28 · WDL 54.2/41/4.8% · 14.2k nps · 9.8k eps · ML 38"
    /// </summary>
    public string FormatBarText()
    {
        var parts = new List<string>(6);
        var ev = EvalText;
        if (ev.Length > 0) parts.Add(ev);
        var dp = DepthText;
        if (dp.Length > 0) parts.Add(dp);
        var wdl = WdlText;
        if (wdl.Length > 0) parts.Add(wdl);
        if (Nps is > 0) parts.Add($"{FormatRate(Nps.Value)} nps");
        if (Eps is > 0) parts.Add($"{FormatRate(Eps.Value)} eps");
        if (MovesLeft is >= 0) parts.Add($"ML {MovesLeft.Value}");
        if (parts.Count == 0 && Nodes is > 0) parts.Add($"{FormatRate(Nodes.Value)} nodes");
        return string.Join(" · ", parts);
    }
}
