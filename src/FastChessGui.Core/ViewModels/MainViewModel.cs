using System.ComponentModel;
using System.Runtime.CompilerServices;
using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Themes;
using FastChessGui.Tournaments;
using FastChessGui.Uci;

namespace FastChessGui.ViewModels;

// Board + engine + tournament orchestration. Plain INotifyPropertyChanged,
// no UI framework types: the MAUI views bind to this, the tests own it.
// Orientation never auto-flips (user rule); only FlipCommand changes it.
public sealed class MainViewModel : INotifyPropertyChanged
{
    readonly GameState scratch = new();
    readonly Dictionary<int, GameState> games = new();
    readonly Dictionary<int, string> analysisLines = new();
    readonly Dictionary<int, BoardArrow> arrows = new();
    readonly List<UciScore?> plyEvals = new();
    int activeGameId = -1;
    string? selected;
    string? premoveFrom;
    string? premoveTo;
    bool flipped;
    bool showPvArrows = true;
    ChessBoardState? boardState;
    int viewingPly = -1;
    int? arrowsPly;
    IReadOnlyList<MoveQuality> moveQualities = Array.Empty<MoveQuality>();
    GameReportSummary gameReport = new(0, 0, 0, 0, 0, 0, 0);
    EcoOpening? opening;
    EngineTelemetry? whiteTelemetry;
    EngineTelemetry? blackTelemetry;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeManager Themes { get; }

    public MainViewModel(ThemeManager themes)
    {
        Themes = themes;
        Themes.Changed += (_, _) => OnPropertyChanged(nameof(Theme));
    }

    public Theme Theme => Themes.Current;

    public ChessBoardState? BoardState => boardState;
    public IReadOnlyList<string> LegalMoves => boardState?.LegalMoves ?? Array.Empty<string>();
    public IReadOnlyList<string> LegalSan => boardState?.LegalSan ?? Array.Empty<string>();
    public IReadOnlyList<HistoryEntry> History => boardState?.History ?? Array.Empty<HistoryEntry>();
    public bool InCheck => boardState?.InCheck ?? false;
    public bool GameOver => boardState?.GameOver ?? false;
    public string Result => boardState?.Result ?? "ongoing";
    public string Termination => boardState?.Termination ?? "none";
    public bool IsViewingHistory => boardState is not null && viewingPly >= 0 && viewingPly < boardState.History.Count;
    public int ViewingPly => viewingPly;
    public string StartFen => boardState?.StartFen ?? "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    public EcoOpening? Opening => opening;
    public IReadOnlyList<MoveQuality> MoveQualities => moveQualities;
    public GameReportSummary GameReport => gameReport;
    public string? PremoveFrom => premoveFrom;
    public string? PremoveTo => premoveTo;
    public EngineTelemetry? WhiteTelemetry => whiteTelemetry;
    public EngineTelemetry? BlackTelemetry => blackTelemetry;

    public void ClearTelemetry()
    {
        if (whiteTelemetry is null && blackTelemetry is null) return;
        whiteTelemetry = null;
        blackTelemetry = null;
        OnPropertyChanged(nameof(WhiteTelemetry));
        OnPropertyChanged(nameof(BlackTelemetry));
    }

    public void SetSideTelemetry(Side side, EngineTelemetry? telemetry)
    {
        if (side == Side.White)
        {
            if (Equals(whiteTelemetry, telemetry)) return;
            whiteTelemetry = telemetry;
            OnPropertyChanged(nameof(WhiteTelemetry));
        }
        else
        {
            if (Equals(blackTelemetry, telemetry)) return;
            blackTelemetry = telemetry;
            OnPropertyChanged(nameof(BlackTelemetry));
        }
    }

    public void SetPremove(string? from, string? to)
    {
        if (premoveFrom == from && premoveTo == to) return;
        premoveFrom = from;
        premoveTo = to;
        OnPropertyChanged(nameof(PremoveFrom));
        OnPropertyChanged(nameof(PremoveTo));
    }

    void RefreshOpening()
    {
        var next = boardState is null || boardState.History.Count == 0
            ? null
            : EcoBook.Match(boardState.StartFen, boardState.History.Select(h => h.Uci).ToArray(), viewingPly);
        if (!Equals(opening, next))
        {
            opening = next;
            OnPropertyChanged(nameof(Opening));
        }
    }

    void RefreshMoveQualities()
    {
        var startsWhite = !StartFen.Contains(" b ", StringComparison.Ordinal);
        var (q, report) = MoveClassifier.Analyze(plyEvals, startsWhite);
        moveQualities = q;
        gameReport = report;
        OnPropertyChanged(nameof(MoveQualities));
        OnPropertyChanged(nameof(GameReport));
    }

    // Apply the daemon's state reply (the daemon owns legal moves + history).
    public void ApplyBoardState(ChessBoardState s)
    {
        boardState = s;
        viewingPly = s.History.Count;
        selected = null;
        arrows.Clear();
        arrowsPly = null;
        if (plyEvals.Count < s.History.Count)
            while (plyEvals.Count < s.History.Count) plyEvals.Add(null);
        else if (plyEvals.Count > s.History.Count)
            plyEvals.RemoveRange(s.History.Count, plyEvals.Count - s.History.Count);
        LoadScratchAt(s, viewingPly);
        RefreshMovesText();
        RefreshOpening();
        RefreshMoveQualities();
        OnPropertyChanged(nameof(BoardState));
        OnPropertyChanged(nameof(LegalMoves));
        OnPropertyChanged(nameof(LegalSan));
        OnPropertyChanged(nameof(History));
        OnPropertyChanged(nameof(InCheck));
        OnPropertyChanged(nameof(GameOver));
        OnPropertyChanged(nameof(IsViewingHistory));
        OnPropertyChanged(nameof(ViewingPly));
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StartFen));
        OnPropertyChanged(nameof(Arrows));
        OnPropertyChanged(nameof(PlyEvals));
        OnPropertyChanged(nameof(EvalPoints));
        if (s.GameOver)
        {
            StatusText = $"Game over: {s.Result} ({s.Termination})";
            ScoreText = s.Result;
        }
    }

    public void ShowPly(int ply)
    {
        if (boardState is null)
            return;
        ply = Math.Clamp(ply, 0, boardState.History.Count);
        viewingPly = ply;
        LoadScratchAt(boardState, ply);
        selected = null;
        RefreshOpening();
        StatusText = ply == boardState.History.Count
            ? "Live position."
            : $"Viewing ply {ply} of {boardState.History.Count} — return to live to move.";
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(ViewingPly));
        OnPropertyChanged(nameof(IsViewingHistory));
    }

    // Replay from start_fen through the first `ply` history moves so the
    // scratch board carries exact capture tracking (material bars) instead of
    // reloading a bare FEN that forgets what was captured. Falls back to the
    // daemon FEN if a history move cannot be replayed.
    void LoadScratchAt(ChessBoardState s, int ply)
    {
        try
        {
            scratch.LoadFen(s.StartFen);
            var count = Math.Min(ply, s.History.Count);
            for (var i = 0; i < count; i++)
                scratch.ApplyUciMove(s.History[i].Uci);
        }
        catch
        {
            var fen = ply <= 0 ? s.StartFen
                : ply <= s.History.Count ? s.History[ply - 1].Fen
                : s.Fen;
            scratch.LoadFen(fen);
        }
    }

    public void SelectSquare(string? square)
    {
        selected = square;
        OnPropertyChanged(nameof(Selected));
    }

    public void SetStatus(string text) => StatusText = text;

    // Live tournament watch: score is already White POV (-events contract),
    // and only the primary PV arrow is shown for the side to move.
    // recordPlyEval=false lets callers that immediately SetPlyEvals avoid a
    // redundant EvalPoints/Arrows notification storm on thinking updates.
    public void ApplyWatchInfo(string? engine, UciScore? score, int depth, long? nodes,
        IReadOnlyList<string> pv, bool recordPlyEval = true)
    {
        EvalText = score is null ? "+0.00" : FormatScoreWhitePov(score, Side.White);
        if (score is not null && recordPlyEval)
            RecordEvalWhitePov(score);
        var label = string.IsNullOrEmpty(engine) ? "Waiting for engines…" : engine!;
        if (depth > 0) label += $" · depth {depth}";
        if (nodes is > 0) label += $" · {nodes.Value / 1000} kn";
        if (pv.Count > 0) label += $" · {string.Join(' ', pv.Take(6))}";
        EngineText = label;
        var arrow = BoardArrows.FromPv(1, pv);
        var old = arrows.TryGetValue(1, out var existing) ? existing : null;
        if (!Equals(old, arrow))
        {
            arrows.Clear();
            if (arrow is not null) arrows[1] = arrow;
            OnPropertyChanged(nameof(Arrows));
        }
    }

    public void ResetAnalysis()
    {
        analysisLines.Clear();
        arrows.Clear();
        arrowsPly = null;
        AnalysisText = string.Empty;
        OnPropertyChanged(nameof(Arrows));
    }

    public bool ShowPvArrows
    {
        get => showPvArrows;
        set
        {
            if (showPvArrows == value) return;
            showPvArrows = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Arrows));
        }
    }

    // Ranked PV arrows, primary (MultiPV 1) first; empty when toggle is off
    // or when arrows belong to a different ply than the currently viewed position.
    public IReadOnlyList<BoardArrow> Arrows =>
        showPvArrows && arrows.Count > 0 && (!IsViewingHistory || arrowsPly == viewingPly)
            ? arrows.Values.OrderBy(a => a.Rank).ToArray()
            : Array.Empty<BoardArrow>();

    // Per-ply White-POV evaluations (ply 1..N) + graph points (with ply 0 start).
    public IReadOnlyList<UciScore?> PlyEvals => plyEvals;
    public IReadOnlyList<EvalPoint> EvalPoints => EvalSeries.Build(plyEvals);

    public void SetPlyEvals(IReadOnlyList<UciScore?>? evals)
    {
        plyEvals.Clear();
        if (evals is not null)
            for (var i = 0; i < evals.Count; i++)
                plyEvals.Add(evals[i]);
        RefreshMoveQualities();
        OnPropertyChanged(nameof(PlyEvals));
        OnPropertyChanged(nameof(EvalPoints));
    }

    public void RecordEvalWhitePov(UciScore? score, int? atPly = null)
    {
        if (boardState is null)
            return;
        var ply = atPly ?? boardState.History.Count;
        if (ply <= 0 || ply > boardState.History.Count)
            return;
        while (plyEvals.Count < boardState.History.Count) plyEvals.Add(null);
        var old = plyEvals[ply - 1];
        if (Equals(old, score))
            return;
        plyEvals[ply - 1] = score;
        RefreshMoveQualities();
        OnPropertyChanged(nameof(PlyEvals));
        OnPropertyChanged(nameof(EvalPoints));
    }

    // Analysis dock updates (one line per MultiPV index).
    public void UpdateAnalysis(EngineInfo info)
    {
        var pv = info.PvSan.Count > 0 ? string.Join(' ', info.PvSan) : string.Join(' ', info.Pv);
        analysisLines[info.MultiPv] = $"{info.MultiPv}. {info.ScoreText}  d{info.Depth}  {pv}";
        AnalysisText = string.Join('\n', analysisLines.OrderBy(kv => kv.Key).Select(kv => kv.Value));
        var arrow = BoardArrows.FromPv(info.MultiPv, info.Pv);
        var old = arrows.TryGetValue(info.MultiPv, out var existing) ? existing : null;
        var prevPly = arrowsPly;
        arrowsPly = viewingPly;
        if (!Equals(old, arrow) || prevPly != arrowsPly)
        {
            if (arrow is null) arrows.Remove(info.MultiPv);
            else arrows[info.MultiPv] = arrow;
            OnPropertyChanged(nameof(Arrows));
        }
        // Only MultiPV line 1 drives the eval bar/engine header, otherwise
        // the bar flickers between every line as updates arrive.
        if (info.MultiPv == 1)
        {
            var tel = EngineTelemetry.FromEngineInfo(info);
            EvalText = info.ScoreText;
            var stats = tel.FormatBarText();
            EngineText = string.IsNullOrEmpty(pv) ? $"{info.Engine} · {stats}" : $"{info.Engine} · {stats} · {pv}";
            SetSideTelemetry(State.SideToMove, tel);
            RecordEvalWhitePov(new UciScore(info.IsMate, info.ScoreValue, info.Bound), atPly: viewingPly);
        }
    }

    // Playing-engine info (no MultiPV list pollution).
    public void ApplyPlayInfo(EngineInfo info, Side? explicitSide = null)
    {
        var tel = EngineTelemetry.FromEngineInfo(info);
        EvalText = info.ScoreText;
        var pv = info.PvSan.Count > 0 ? string.Join(' ', info.PvSan) : string.Join(' ', info.Pv);
        var stats = tel.FormatBarText();
        EngineText = string.IsNullOrEmpty(pv) ? $"{info.Engine} · {stats}" : $"{info.Engine} · {stats} · {pv}";
        var targetSide = explicitSide ?? (info.Engine == "engineA" ? Side.White
            : info.Engine == "engineB" ? Side.Black
            : State.SideToMove);
        SetSideTelemetry(targetSide, tel);
        RecordEvalWhitePov(new UciScore(info.IsMate, info.ScoreValue, info.Bound));
    }

    public string CurrentFen => boardState?.Fen ?? string.Empty;

    public IReadOnlyList<HistoryEntry> AnalysisHistory => boardState?.History ?? Array.Empty<HistoryEntry>();

    string analysisText = string.Empty;
    public string AnalysisText
    {
        get => analysisText;
        private set
        {
            if (analysisText == value) return;
            analysisText = value;
            OnPropertyChanged();
        }
    }

    // The board under the user's eyes: the active tournament game, or the
    // local scratch game before any GameStarted arrives. Moves from other
    // game ids never touch this state (concurrency-safe by construction).
    public GameState State =>
        activeGameId >= 0 && games.TryGetValue(activeGameId, out var g) ? g : scratch;

    public IReadOnlyDictionary<int, GameState> Games => games;

    public int ActiveGameId
    {
        get => activeGameId;
        set
        {
            if (activeGameId == value || (value >= 0 && !games.ContainsKey(value)))
                return;
            activeGameId = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(State));
            RefreshMovesText();
        }
    }
    public bool Flipped
    {
        get => flipped;
        private set { flipped = value; OnPropertyChanged(); }
    }
    public string? Selected
    {
        get => selected;
        private set { selected = value; OnPropertyChanged(); }
    }

    string evalText = "+0.00";
    public string EvalText
    {
        get => evalText;
        private set
        {
            if (evalText == value) return;
            evalText = value;
            OnPropertyChanged();
        }
    }

    string engineText = "No engine attached.";
    public string EngineText
    {
        get => engineText;
        private set
        {
            if (engineText == value) return;
            engineText = value;
            OnPropertyChanged();
        }
    }

    string statusText = "Ready.";
    public string StatusText
    {
        get => statusText;
        private set { statusText = value; OnPropertyChanged(); }
    }

    string scoreText = string.Empty;
    public string ScoreText
    {
        get => scoreText;
        private set { scoreText = value; OnPropertyChanged(); }
    }

    string movesText = string.Empty;
    public string MovesText
    {
        get => movesText;
        private set { movesText = value; OnPropertyChanged(); }
    }

    public void Flip() => Flipped = !Flipped;

    // Click a square: select own piece, or move the selected piece there.
    // Returns the UCI move applied, or null.
    public string? ClickSquare(string square)
    {
        var state = State;
        var piece = state[square];
        if (Selected is null)
        {
            if (piece is null)
                return null;
            Selected = square;
            return null;
        }
        if (square == Selected)
        {
            Selected = null;
            return null;
        }
        var uci = Selected + square;
        Selected = null;
        state.ApplyUciMove(NormalizePromotion(uci));
        RefreshMovesText();
        StatusText = $"{FormatMoveNumber()}: {uci}";
        OnPropertyChanged(nameof(State));
        return uci;
    }

    public void NewGame()
    {
        var state = State;
        state.LoadFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w");
        Selected = null;
        EvalText = "+0.00";
        plyEvals.Clear();
        OnPropertyChanged(nameof(PlyEvals));
        OnPropertyChanged(nameof(EvalPoints));
        StatusText = "New game.";
        RefreshMovesText();
        OnPropertyChanged(nameof(State));
    }

    public void ApplyInfo(UciInfo info, string engineName)
    {
        // Direct-UCI scores are side-to-move POV; the eval bar is White POV.
        if (info.Score is not null)
            EvalText = FormatScoreWhitePov(info.Score, State.SideToMove);
        EngineText = $"{engineName} · depth {info.Depth} · {info.Nodes / 1000} kn · {FormatPv(info)}";
    }

    public void ApplyEvent(FastChessEvent ev)
    {
        switch (ev)
        {
            case GameStarted g:
                var gs = new GameState();
                gs.LoadFen(g.StartFen);
                foreach (var m in g.Opening)
                {
                    try { gs.ApplyUciMove(m); } catch { break; }
                }
                games[g.Game] = gs;
                ActiveGameId = g.Game;
                StatusText = $"Game {g.Game}: {g.White} vs {g.Black}";
                break;
            case MoveMade m when games.TryGetValue(m.Game, out var target):
                target.ApplyUciMove(m.Move);
                if (m.Game == ActiveGameId)
                {
                    RefreshMovesText();
                    StatusText = $"{FormatMoveNumber()}: {m.Move}";
                }
                OnPropertyChanged(nameof(State));
                break;
            case MoveMade m:
                // Move for a game we never saw started: keep a state so the
                // move is not lost, but never touch the watched board.
                var orphan = new GameState();
                try { orphan.ApplyUciMove(m.Move); games[m.Game] = orphan; } catch { }
                break;
            case GameFinished f:
                StatusText = $"Game {f.Game} finished: {f.Result} ({f.Termination})";
                ScoreText = f.Result;
                break;
            case ThinkingUpdate t:
                // -events scores already arrive White POV: display as-is.
                EvalText = FormatScoreWhitePov(t.Score, Models.Side.White);
                break;
        }
    }

    static string FormatPv(UciInfo info) =>
        info.Pv.Count == 0 ? "no pv" : string.Join(' ', info.Pv.Take(8));

    public static string FormatScore(UciScore score) =>
        FormatScoreWhitePov(score, Models.Side.White);

    // cp and mate signs flip with the side to move; White POV keeps them.
    public static string FormatScoreWhitePov(UciScore score, Models.Side sideToMove)
    {
        var v = sideToMove == Models.Side.White ? score.Value : -score.Value;
        return score.IsMate
            ? (v > 0 ? $"#{v}" : $"#-{Math.Abs(v)}")
            : $"{(v >= 0 ? "+" : "-")}{Math.Abs(v) / 100}.{Math.Abs(v) % 100:D2}";
    }

    static string NormalizePromotion(string uci) => uci; // promotion suffix typed by the UI later

    // "1. e4 e5" pairs, one per line, for the notation panel.
    void RefreshMovesText()
    {
        var sb = new System.Text.StringBuilder();
        if (boardState is not null)
        {
            var entries = boardState.History;
            for (var i = 0; i < entries.Count; i += 2)
            {
                sb.Append($"{i / 2 + 1}. {entries[i].San}");
                if (i + 1 < entries.Count)
                    sb.Append($" {entries[i + 1].San}");
                sb.AppendLine();
            }
            MovesText = sb.ToString().TrimEnd();
            return;
        }
        var moves = State.Moves;
        for (var i = 0; i < moves.Count; i += 2)
        {
            sb.Append($"{i / 2 + 1}. {moves[i]}");
            if (i + 1 < moves.Count)
                sb.Append($" {moves[i + 1]}");
            sb.AppendLine();
        }
        MovesText = sb.ToString().TrimEnd();
    }

    string FormatMoveNumber() =>
        $"{State.Moves.Count / 2 + 1}.{(State.Moves.Count % 2 == 0 ? ".." : string.Empty)}";

    void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
