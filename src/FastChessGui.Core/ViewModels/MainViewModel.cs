using System.ComponentModel;
using System.Runtime.CompilerServices;
using FastChessGui.Models;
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
    int activeGameId = -1;
    string? selected;
    bool flipped;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeManager Themes { get; }

    public MainViewModel(ThemeManager themes)
    {
        Themes = themes;
        Themes.Changed += (_, _) => OnPropertyChanged(nameof(Theme));
    }

    public Theme Theme => Themes.Current;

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
        private set { evalText = value; OnPropertyChanged(); }
    }

    string engineText = "No engine attached.";
    public string EngineText
    {
        get => engineText;
        private set { engineText = value; OnPropertyChanged(); }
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
