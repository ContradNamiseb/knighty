namespace FastChessGui.Uci;

// Score from `info ... score cp|mate <v> [upperbound|lowerbound]`.
public sealed record UciScore(bool IsMate, int Value, string? Bound);

// One parsed `info depth ...` search update. Only fields the engine sent are set.
public sealed record UciInfo(
    int Depth,
    int? SelDepth,
    UciScore? Score,
    long? Nodes,
    long? Nps,
    long? TimeMs,
    IReadOnlyList<string> Pv,
    int MultiPv);
