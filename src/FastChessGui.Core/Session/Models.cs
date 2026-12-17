using System.Text.Json;

namespace FastChessGui.Session;

public sealed record HistoryEntry(string Uci, string San, string Fen);

public sealed record ChessBoardState(
    string Fen,
    string StartFen,
    string Side,
    bool InCheck,
    bool GameOver,
    string Result,
    string Termination,
    IReadOnlyList<string> LegalMoves,
    IReadOnlyList<string> LegalSan,
    IReadOnlyList<HistoryEntry> History)
{
    public static ChessBoardState Empty { get; } = new(
        "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
        "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
        "white", false, false, "ongoing", "none",
        Array.Empty<string>(), Array.Empty<string>(), Array.Empty<HistoryEntry>());

    public static ChessBoardState FromJson(JsonElement e)
    {
        static string S(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) ? v.ToString() : string.Empty;
        static bool B(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        static IReadOnlyList<string> A(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Select(x => x.ToString()).ToArray()
                : Array.Empty<string>();

        var history = Array.Empty<HistoryEntry>();
        if (e.TryGetProperty("history", out var h) && h.ValueKind == JsonValueKind.Array)
        {
            history = h.EnumerateArray().Select(x => new HistoryEntry(
                S(x, "uci"), S(x, "san"), S(x, "fen"))).ToArray();
        }
        return new ChessBoardState(
            S(e, "fen"), S(e, "start_fen"), S(e, "side"), B(e, "in_check"),
            B(e, "game_over"), S(e, "result"), S(e, "termination"),
            A(e, "legal_moves"), A(e, "legal_san"), history);
    }
}

public sealed record EngineInfo(
    string Engine,
    int Depth,
    int? SelDepth,
    bool IsMate,
    int ScoreValue,
    long? Nodes,
    long? Nps,
    long? TimeMs,
    int MultiPv,
    IReadOnlyList<string> Pv,
    IReadOnlyList<string> PvSan,
    string? Bound,
    long? Eps = null,
    int? MovesLeft = null,
    int? WdlWin = null,
    int? WdlDraw = null,
    int? WdlLoss = null,
    int? Hashfull = null,
    long? TbHits = null)
{
    public string ScoreText =>
        IsMate ? (ScoreValue > 0 ? $"#{ScoreValue}" : $"#-{Math.Abs(ScoreValue)}")
               : $"{(ScoreValue >= 0 ? "+" : "-")}{Math.Abs(ScoreValue) / 100}.{Math.Abs(ScoreValue) % 100:D2}";

    public static EngineInfo FromJson(JsonElement e)
    {
        static string S(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) ? v.ToString() : string.Empty;
        static int I(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : 0;
        static int? INull(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : null;
        static long? L(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) && v.TryGetInt64(out var n) ? n : null;
        static string[] A(JsonElement o, string k) =>
            o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Select(x => x.ToString()).ToArray() : Array.Empty<string>();

        var mate = false;
        var score = 0;
        if (e.TryGetProperty("score", out var sc) && sc.ValueKind == JsonValueKind.Object)
        {
            if (sc.TryGetProperty("mate", out var m) && m.TryGetInt32(out var mv)) { mate = true; score = mv; }
            else if (sc.TryGetProperty("cp", out var cp) && cp.TryGetInt32(out var cv)) { score = cv; }
        }
        int? wdlW = null, wdlD = null, wdlL = null;
        if (e.TryGetProperty("wdl", out var wdl) && wdl.ValueKind == JsonValueKind.Array && wdl.GetArrayLength() >= 3 &&
            wdl[0].TryGetInt32(out var w0) && wdl[1].TryGetInt32(out var w1) && wdl[2].TryGetInt32(out var w2))
        {
            wdlW = w0; wdlD = w1; wdlL = w2;
        }
        return new EngineInfo(
            S(e, "engine"), I(e, "depth"),
            INull(e, "seldepth"),
            mate, score, L(e, "nodes"), L(e, "nps"), L(e, "time_ms"),
            Math.Max(1, I(e, "multipv")), A(e, "pv"), A(e, "pv_san"),
            e.TryGetProperty("bound", out var b) ? b.GetString() : null,
            L(e, "eps"), INull(e, "movesleft"), wdlW, wdlD, wdlL,
            INull(e, "hashfull"), L(e, "tbhits"));
    }
}

public sealed record BestMove(
    string Engine, string Move, bool Ok, bool Infinite,
    string? Ponder = null, bool WasPonder = false);

public sealed record EngineOptionInfo(
    string Name, string Type, string Value, string? Min, string? Max, List<string> Vars);

public sealed record EngineLoadInfo(
    string Engine, string Name, string Author, IReadOnlyList<EngineOptionInfo> Options);

public sealed class FastChessException(string message) : Exception(message);
