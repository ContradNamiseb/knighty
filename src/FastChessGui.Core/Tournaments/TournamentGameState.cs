using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Uci;

namespace FastChessGui.Tournaments;

// One played move from fastchess `-events`: UCI, SAN (fallback to UCI when
// absent from older daemons), and the FEN after the move.
public sealed record TournamentMove(string Uci, string San, string Fen);

// Live state for one tournament game fed by -events. Replays the GameState so
// MaterialTracker capture lists, MovePairRow SAN notation and the shared
// BoardView/MainViewModel all work with zero C# move generation. Games are
// independent: events for other game ids never touch this state.
public sealed class TournamentGameState
{
    public const string StartPositionFen =
        "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    readonly List<TournamentMove> moves = new();
    readonly List<HistoryEntry> history = new();
    readonly IReadOnlyList<HistoryEntry> historyView;
    readonly List<string> lastPv = new();
    readonly List<UciScore?> plyEvals = new();
    readonly Dictionary<int, UciScore> thinkingByPly = new();

    public int GameId { get; }
    public int Round { get; }
    public string White { get; }
    public string Black { get; }
    public string StartFen { get; }
    public IReadOnlyList<string> Opening { get; }
    public GameState Board { get; } = new();
    public IReadOnlyList<TournamentMove> Moves => moves;
    // Live notation history (no per-call snapshot copy on the event hot path).
    public IReadOnlyList<HistoryEntry> History => historyView;
    public long? Wtime { get; private set; }
    public long? Btime { get; private set; }
    public UciScore? LastScore { get; private set; } // White POV
    public IReadOnlyList<string> LastPv => lastPv;
    public IReadOnlyList<UciScore?> PlyEvals => plyEvals;
    public int Depth { get; private set; }
    public long? Nodes { get; private set; }
    public long? Nps { get; private set; }
    public EngineTelemetry? WhiteTelemetry { get; private set; }
    public EngineTelemetry? BlackTelemetry { get; private set; }
    public bool Finished { get; private set; }
    public bool Aborted { get; private set; }
    public string Result { get; private set; } = "ongoing";
    public string Termination { get; private set; } = "none";
    public string LastEngine { get; private set; } = string.Empty;
    public string CurrentFen => moves.Count > 0 && moves[^1].Fen.Length > 0 ? moves[^1].Fen : StartFen;

    public TournamentGameState(GameStarted e)
    {
        GameId = e.Game;
        Round = e.Round;
        White = e.White;
        Black = e.Black;
        StartFen = string.IsNullOrWhiteSpace(e.StartFen) ? StartPositionFen : e.StartFen;
        Opening = e.Opening;
        Wtime = e.Wtime;
        Btime = e.Btime;
        Board.LoadFen(StartFen);
        historyView = history.AsReadOnly();
        foreach (var mv in e.Opening)
        {
            try
            {
                Board.ApplyUciMove(mv);
                moves.Add(new TournamentMove(mv, mv, string.Empty));
                history.Add(new HistoryEntry(mv, mv, string.Empty));
                plyEvals.Add(null);
            }
            catch
            {
                break;
            }
        }
    }

    // Returns true when the move was recorded as played (legal), false for an
    // illegal attempt (which fastchess may still emit before game_finished).
    public bool ApplyMove(MoveMade m)
    {
        if (m.Game != GameId)
            return false;
        if (m.Wtime is not null) Wtime = m.Wtime;
        if (m.Btime is not null) Btime = m.Btime;
        if (m.Score is not null) LastScore = m.Score;
        if (m.Depth > 0) Depth = m.Depth;
        if (!string.IsNullOrEmpty(m.Engine)) LastEngine = m.Engine;
        if (!m.Legal)
            return false;

        var san = string.IsNullOrEmpty(m.San) ? m.Move : m.San;
        try
        {
            Board.ApplyUciMove(m.Move);
        }
        catch (Exception)
        {
            // Keep the live viewer alive even if a malformed UCI slip arrives.
        }
        var eval = m.Score;
        var plyNumber = m.Ply > 0 ? m.Ply : moves.Count + 1;
        if (eval is null && thinkingByPly.TryGetValue(plyNumber, out var thinkingEval))
            eval = thinkingEval;
        moves.Add(new TournamentMove(m.Move, san, m.Fen));
        history.Add(new HistoryEntry(m.Move, san, m.Fen));
        while (plyEvals.Count < moves.Count - 1)
            plyEvals.Add(null);
        plyEvals.Add(eval);
        // The mover's PV describes the move just played; clear it until the
        // next side-to-move "thinking" event provides a fresh PV.
        lastPv.Clear();
        return true;
    }

    public void ApplyThinking(ThinkingUpdate t)
    {
        if (t.Game != GameId)
            return;
        LastScore = t.Score;
        thinkingByPly[t.Ply > 0 ? t.Ply : moves.Count + 1] = t.Score;
        if (!string.IsNullOrEmpty(t.Engine)) LastEngine = t.Engine;
        if (t.Depth > 0) Depth = t.Depth;
        if (t.Nodes is not null) Nodes = t.Nodes;
        if (t.Nps is not null) Nps = t.Nps;
        if (t.MultiPv == 1)
        {
            var tel = EngineTelemetry.FromThinking(t);
            if (string.Equals(t.Side, "white", StringComparison.OrdinalIgnoreCase))
                WhiteTelemetry = tel;
            else if (string.Equals(t.Side, "black", StringComparison.OrdinalIgnoreCase))
                BlackTelemetry = tel;
        }
        lastPv.Clear();
        for (var i = 0; i < t.Pv.Count; i++)
            lastPv.Add(t.Pv[i]);
    }

    public void Finish(GameFinished f)
    {
        if (f.Game != GameId)
            return;
        Finished = true;
        Result = f.Result;
        Termination = f.Termination;
    }

    public void Abort(GameAborted a)
    {
        if (a.Game != GameId)
            return;
        Finished = true;
        Aborted = true;
        Result = "*";
        Termination = "interrupted";
    }

    // Snapshot for MainViewModel.ApplyBoardState so the live tournament board
    // reuses the exact same replay/material/notation/arrow pipeline as local play.
    // An optional ply returns a history prefix (for graph click-to-scrub).
    public ChessBoardState ToBoardState(int? ply = null)
    {
        var count = ply is null ? moves.Count : Math.Clamp(ply.Value, 0, moves.Count);
        var side = Board.SideToMove;
        var fen = CurrentFen;
        var finished = Finished;
        var result = Result;
        var termination = Termination;
        if (count != moves.Count)
        {
            var replay = new GameState();
            replay.LoadFen(StartFen);
            for (var i = 0; i < count; i++)
            {
                try { replay.ApplyUciMove(moves[i].Uci); } catch { }
            }
            side = replay.SideToMove;
            fen = count == 0
                ? StartFen
                : moves[count - 1].Fen.Length > 0 ? moves[count - 1].Fen : StartFen;
            finished = false;
            result = "ongoing";
            termination = "none";
        }
        IReadOnlyList<HistoryEntry> historySlice;
        if (count == moves.Count)
            historySlice = historyView;
        else
        {
            var prefix = new HistoryEntry[count];
            for (var i = 0; i < count; i++)
                prefix[i] = history[i];
            historySlice = prefix;
        }
        return new ChessBoardState(fen, StartFen, side == Side.White ? "white" : "black", false, finished,
            result, termination, Array.Empty<string>(), Array.Empty<string>(), historySlice);
    }
}
