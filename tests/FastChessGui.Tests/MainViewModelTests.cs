using FastChessGui.Session;
using FastChessGui.Themes;
using FastChessGui.Tournaments;
using FastChessGui.Uci;
using FastChessGui.ViewModels;

namespace FastChessGui.Tests;

public class MainViewModelTests
{
    static MainViewModel Create() =>
        new(new ThemeManager(ThemeLoader.LoadAll(
            Path.Combine(AppContext.BaseDirectory, "Themes", "themes")), "Neon Lime"));

    [Fact]
    public void ClickClick_MovesPieceAndFlipsTurnOnly()
    {
        var vm = Create();
        Assert.Null(vm.ClickSquare("e2"));          // select
        Assert.Equal("e2", vm.Selected);
        var move = vm.ClickSquare("e4");            // move
        Assert.Equal("e2e4", move);
        Assert.Null(vm.Selected);
        Assert.NotNull(vm.State["e4"]);
        Assert.Null(vm.State["e2"]);
        Assert.Equal(Models.Side.Black, vm.State.SideToMove);
        Assert.False(vm.Flipped);                   // orientation never auto-flips
    }

    [Fact]
    public void ClickEmptySquare_SelectsNothing()
    {
        var vm = Create();
        Assert.Null(vm.ClickSquare("e4"));
        Assert.Null(vm.Selected);
    }

    [Fact]
    public void Flip_TogglesOnlyViaCommand()
    {
        var vm = Create();
        vm.ClickSquare("e2");
        vm.ClickSquare("e4");
        Assert.False(vm.Flipped);
        vm.Flip();
        Assert.True(vm.Flipped);
        vm.Flip();
        Assert.False(vm.Flipped);
    }

    [Theory]
    [InlineData(false, 31, null, "+0.31")]
    [InlineData(false, -45, null, "-0.45")]
    [InlineData(false, 0, null, "+0.00")]
    [InlineData(true, 3, null, "#3")]
    [InlineData(true, -2, null, "#-2")]
    public void FormatScore_Cases(bool mate, int value, string? bound, string expected)
    {
        Assert.Equal(expected, MainViewModel.FormatScore(new UciScore(mate, value, bound)));
    }

    [Fact]
    public void ApplyInfo_UpdatesEvalAndEngineLine()
    {
        var vm = Create();
        var info = UciParser.ParseInfo("info depth 24 seldepth 40 score cp 31 nodes 1200000 nps 97000 time 12345 pv e2e4 e7e5");
        Assert.NotNull(info);
        vm.ApplyInfo(info, "Lc0");
        Assert.Equal("+0.31", vm.EvalText);
        Assert.Contains("Lc0", vm.EngineText);
        Assert.Contains("depth 24", vm.EngineText);
    }

    [Fact]
    public void ApplyEvent_MoveUpdatesBoard()
    {
        var vm = Create();
        vm.ApplyEvent(new GameStarted(1, 1, "Lc0", "Stockfish",
            "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", Array.Empty<string>()));
        vm.ApplyEvent(new MoveMade(1, 1, "white", "Lc0", "e2e4", true, "", null, 0, Array.Empty<string>()));
        Assert.NotNull(vm.State["e4"]);
        Assert.Equal(1, vm.ActiveGameId);
        vm.ApplyEvent(new GameFinished(1, "1-0", "adjudication", "TC adjudication", 60));
        Assert.Equal("1-0", vm.ScoreText);
    }

    [Fact]
    public void ApplyEvent_TwoGames_DoNotCorruptEachOther()
    {
        var vm = Create();
        const string fen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        vm.ApplyEvent(new GameStarted(1, 1, "Lc0", "SF", fen, Array.Empty<string>()));
        vm.ApplyEvent(new GameStarted(2, 1, "Lc0", "SF", fen, Array.Empty<string>()));
        Assert.Equal(2, vm.ActiveGameId);

        vm.ApplyEvent(new MoveMade(1, 1, "white", "Lc0", "e2e4", true, "", null, 0, Array.Empty<string>()));
        // Watched board is game 2: game 1's move must not leak into it.
        Assert.Null(vm.State["e4"]);
        Assert.NotNull(vm.Games[1]["e4"]);
        Assert.Null(vm.Games[2]["e4"]);

        vm.ActiveGameId = 1;
        Assert.NotNull(vm.State["e4"]);
    }

    [Fact]
    public void ApplyEvent_ThinkingScore_IsWhitePov()
    {
        var vm = Create();
        vm.ApplyEvent(new ThinkingUpdate(1, 5, "black", "SF", new UciScore(false, 31, null), null, 20, Array.Empty<string>()));
        Assert.Equal("+0.31", vm.EvalText); // NOT flipped: -events scores are White POV
    }

    [Fact]
    public void ApplyInfo_DirectUciScore_FlipsToWhitePov()
    {
        var vm = Create();
        vm.ClickSquare("e2");
        vm.ClickSquare("e4"); // Black to move: engine reports Black POV
        var info = UciParser.ParseInfo("info depth 20 score cp 31 nodes 100 time 50 pv e7e5");
        Assert.NotNull(info);
        vm.ApplyInfo(info, "SF");
        Assert.Equal("-0.31", vm.EvalText);
    }

    [Fact]
    public void NewGame_ResetsBoard()
    {
        var vm = Create();
        vm.ClickSquare("e2");
        vm.ClickSquare("e4");
        vm.NewGame();
        Assert.Equal(32, vm.State.PieceCount());
        Assert.Equal(Models.Side.White, vm.State.SideToMove);
    }

    [Fact]
    public void BoardState_HistoryScrub_AndAnalysis()
    {
        var vm = Create();
        const string start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        const string afterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
        const string afterE5 = "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 2";
        var state = new ChessBoardState(afterE5, start, "white", false, false, "ongoing", "none",
            new[] { "e2e4", "d2d4" }, new[] { "e4", "d4" },
            new[] { new HistoryEntry("e2e4", "e4", afterE4), new HistoryEntry("e7e5", "e5", afterE5) });
        vm.ApplyBoardState(state);
        Assert.Equal(2, vm.History.Count);
        Assert.Equal(2, vm.LegalMoves.Count);
        Assert.False(vm.IsViewingHistory);
        Assert.Contains("1. e4 e5", vm.MovesText);
        Assert.Contains("e4", vm.MovesText);

        vm.ShowPly(1);
        Assert.True(vm.IsViewingHistory);
        Assert.Equal(1, vm.ViewingPly);
        Assert.NotNull(vm.State["e4"]);
        Assert.Null(vm.State["e5"]);
        vm.ShowPly(2);
        Assert.False(vm.IsViewingHistory);

        vm.UpdateAnalysis(new EngineInfo("analysis", 12, 20, false, 31, 1000, 5000, 20, 2, new[] { "e2e4" }, new[] { "e4" }, null));
        vm.UpdateAnalysis(new EngineInfo("analysis", 14, 22, false, 28, 2000, 6000, 30, 1, new[] { "d2d4" }, new[] { "d4" }, null));
        Assert.Contains("1. +0.28", vm.AnalysisText);
        Assert.Contains("2. +0.31", vm.AnalysisText);
        Assert.Equal("+0.28", vm.EvalText);
    }

    [Fact]
    public void BoardState_GameOver_SetsScore()
    {
        var vm = Create();
        var state = ChessBoardState.Empty with { GameOver = true, Result = "1-0", Termination = "checkmate" };
        vm.ApplyBoardState(state);
        Assert.Equal("1-0", vm.ScoreText);
        Assert.Contains("checkmate", vm.StatusText);
    }
}
