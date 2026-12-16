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
    readonly List<string> lastPv = new();

    public int GameId { get; }
    public int Round { get; }
    public string White { get; }
    public string Black { get; }
    public string StartFen { get; }
    public IReadOnlyList<string> Opening { get; }
    public GameState Board { get; } = new();
    public IReadOnlyList<TournamentMove> Moves => moves;
    public long? Wtime { get; private set; }
    public long? Btime { get; private set; }
    public UciScore? LastScore { get; private set; } // White POV
    public IReadOnlyList<string> LastPv => lastPv;
    public int Depth { get; private set; }
    public long? Nodes { get; private set; }
    public long? Nps { get; private set; }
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
        moves.Add(new TournamentMove(m.Move, san, m.Fen));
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
        if (!string.IsNullOrEmpty(t.Engine)) LastEngine = t.Engine;
        if (t.Depth > 0) Depth = t.Depth;
        if (t.Nodes is not null) Nodes = t.Nodes;
        if (t.Nps is not null) Nps = t.Nps;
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
    public ChessBoardState ToBoardState()
    {
        var history = new HistoryEntry[moves.Count];
        for (var i = 0; i < moves.Count; i++)
            history[i] = new HistoryEntry(moves[i].Uci, moves[i].San, moves[i].Fen);
        var side = Board.SideToMove == Side.White ? "white" : "black";
        return new ChessBoardState(CurrentFen, StartFen, side, false, Finished, Result, Termination,
            Array.Empty<string>(), Array.Empty<string>(), history);
    }
}
