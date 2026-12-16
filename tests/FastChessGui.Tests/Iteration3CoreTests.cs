using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Tournaments;
using FastChessGui.Uci;
using FastChessGui.ViewModels;

namespace FastChessGui.Tests;

public class Iteration3CoreTests
{
    const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";
    const string AfterD5 = "rnbqkbnr/ppp1pppp/8/3p4/4P3/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 2";
    const string AfterExd5 = "rnbqkbnr/ppp1pppp/8/3P4/8/8/PPPP1PPP/RNBQKBNR b KQkq - 0 2";

    static GameStarted Started(int id, string white = "Lc0", string black = "SF") =>
        new(id, 1, white, black, Start, Array.Empty<string>(), 60_000, 60_000);

    static MoveMade Move(int id, int ply, string side, string engine, string uci, string san, string fen,
        UciScore? score = null, long? wt = null, long? bt = null) =>
        new(id, ply, side, engine, uci, true, fen, score, 20, new[] { uci }, wt, bt, san);

    [Fact]
    public void Parse_MoveSan_AndThinkingNodesNps()
    {
        var mv = Assert.IsType<MoveMade>(FastChessRunner.Parse(
            "{\"event\":\"move\",\"game\":1,\"ply\":1,\"side\":\"white\",\"engine\":\"Lc0\","
            + "\"move\":\"g1f3\",\"legal\":true,\"san\":\"Nf3\",\"fen\":\"fen1\","
            + "\"time_ms\":12,\"wtime\":59900,\"btime\":60000,\"depth\":5}"));
        Assert.Equal("Nf3", mv.San);
        Assert.Equal(59_900, mv.Wtime);
        Assert.Equal(60_000, mv.Btime);

        var legacy = Assert.IsType<MoveMade>(FastChessRunner.Parse(
            "{\"event\":\"move\",\"game\":1,\"ply\":2,\"side\":\"black\",\"engine\":\"SF\","
            + "\"move\":\"e7e5\",\"legal\":true,\"fen\":\"fen2\"}"));
        Assert.Equal(string.Empty, legacy.San);

        var th = Assert.IsType<ThinkingUpdate>(FastChessRunner.Parse(
            "{\"event\":\"thinking\",\"game\":2,\"ply\":9,\"side\":\"black\",\"engine\":\"SF\","
            + "\"score\":{\"cp\":-15},\"depth\":22,\"nodes\":1500000,\"nps\":80000,"
            + "\"multipv\":2,\"pv\":[\"e7e5\",\"g1f3\"]}"));
        Assert.Equal(2, th.MultiPv);
        Assert.Equal(1_500_000, th.Nodes);
        Assert.Equal(80_000, th.Nps);
        Assert.Equal(new UciScore(false, -15, null), th.Score);
    }

    [Fact]
    public void TournamentGameState_InterleavedGames_IndependentCaptureAndClocks()
    {
        var g1 = new TournamentGameState(Started(1, "Lc0", "SF"));
        var g2 = new TournamentGameState(Started(2, "SF", "Lc0"));

        Assert.True(g1.ApplyMove(Move(1, 1, "white", "Lc0", "e2e4", "e4", AfterE4, new UciScore(false, 20, null), 59_500, 60_000)));
        Assert.True(g2.ApplyMove(Move(2, 1, "white", "SF", "d2d4", "d4", "x", null, 59_000, 60_000)));
        Assert.True(g1.ApplyMove(Move(1, 2, "black", "SF", "d7d5", "d5", AfterD5, new UciScore(false, 10, null), 59_500, 58_700)));
        Assert.True(g1.ApplyMove(Move(1, 3, "white", "Lc0", "e4d5", "exd5", AfterExd5, new UciScore(false, 35, null), 59_100, 58_700)));
        Assert.True(g2.ApplyMove(Move(2, 2, "black", "Lc0", "g8f6", "Nf6", "y", null, 59_000, 59_200)));

        // Wrong game id is ignored.
        Assert.False(g1.ApplyMove(Move(2, 3, "white", "SF", "c2c4", "c4", "z")));

        Assert.Equal(3, g1.Moves.Count);
        Assert.Equal(2, g2.Moves.Count);
        Assert.Equal("exd5", g1.Moves[2].San);
        Assert.Equal(AfterExd5, g1.CurrentFen);
        Assert.Equal("Nf6", g2.Moves[1].San);

        // Capture tracking works through replayed GameState.
        var m1 = MaterialTracker.Compute(g1.Board);
        Assert.Equal(new[] { PieceKind.Pawn }, m1.WhiteCaptured);
        Assert.Empty(m1.BlackCaptured);
        Assert.Equal(1, m1.MaterialBalance);
        Assert.Equal(0, MaterialTracker.Compute(g2.Board).MaterialBalance);
        Assert.Equal(Side.Black, g1.Board.SideToMove);
        Assert.Equal(Side.White, g2.Board.SideToMove);

        Assert.Equal(59_100, g1.Wtime);
        Assert.Equal(58_700, g1.Btime);
        Assert.Equal(59_000, g2.Wtime);
        Assert.Equal(59_200, g2.Btime);

        var s1 = g1.ToBoardState();
        Assert.Equal(AfterExd5, s1.Fen);
        Assert.Equal(Start, s1.StartFen);
        Assert.Equal("black", s1.Side);
        Assert.Equal(3, s1.History.Count);
        Assert.Equal("exd5", s1.History[2].San);
        Assert.False(s1.GameOver);
    }

    [Fact]
    public void TournamentGameState_ThinkingFinishAbort_AndWatchViewModel()
    {
        var g = new TournamentGameState(Started(1));
        Assert.True(g.ApplyMove(Move(1, 1, "white", "Lc0", "e2e4", "e4", AfterE4, new UciScore(false, 20, null))));
        Assert.Empty(g.LastPv);

        g.ApplyThinking(new ThinkingUpdate(1, 2, "black", "SF", new UciScore(false, -45, null), "upper", 18,
            new[] { "e7e5", "g1f3" }, 1, 240_000, 75_000));
        Assert.Equal(-45, g.LastScore!.Value);
        Assert.Equal(18, g.Depth);
        Assert.Equal(240_000, g.Nodes);
        Assert.Equal(75_000, g.Nps);
        Assert.Equal("SF", g.LastEngine);
        Assert.Equal(new[] { "e7e5", "g1f3" }, g.LastPv);
        Assert.Equal("e7e5", g.LastPv[0]);

        var vm = MainViewModelTestsHelpers.Create();
        vm.ApplyBoardState(g.ToBoardState());
        vm.ApplyWatchInfo(g.LastEngine, g.LastScore, g.Depth, g.Nodes, g.LastPv);
        Assert.Equal("-0.45", vm.EvalText);
        Assert.Contains("SF", vm.EngineText);
        Assert.Contains("depth 18", vm.EngineText);
        Assert.Contains("240 kn", vm.EngineText);
        Assert.Single(vm.Arrows);
        Assert.Equal(new BoardArrow("e7", "e5", 1, true), vm.Arrows[0]);

        // A move clears the stale PV until the next thinking update.
        g.ApplyMove(Move(1, 2, "black", "SF", "e7e5", "e5", AfterD5));
        Assert.Empty(g.LastPv);
        vm.ApplyBoardState(g.ToBoardState());
        vm.ApplyWatchInfo(g.LastEngine, g.LastScore, g.Depth, g.Nodes, g.LastPv);
        Assert.Empty(vm.Arrows);
        Assert.Equal("-0.45", vm.EvalText); // last known score kept until next info
        vm.ApplyWatchInfo(null, null, 0, null, Array.Empty<string>());
        Assert.Equal("+0.00", vm.EvalText);
        Assert.Contains("Waiting for engines", vm.EngineText);

        g.Finish(new GameFinished(1, "1-0", "adjudication", "TC adjudication", 40));
        Assert.True(g.Finished);
        Assert.Equal("1-0", g.Result);
        Assert.Equal("adjudication", g.Termination);
        var fin = g.ToBoardState();
        Assert.True(fin.GameOver);
        Assert.Equal("1-0", fin.Result);

        var aborted = new TournamentGameState(Started(2));
        aborted.Abort(new GameAborted(2, "timeout"));
        Assert.True(aborted.Finished);
        Assert.True(aborted.Aborted);
        Assert.Equal("*", aborted.Result);
        Assert.Equal("interrupted", aborted.Termination);
        Assert.Equal("Passed\nStep 1", ComplianceRunner.CleanOutput("\u001b[1;32mPassed\u001b[0m\r\nStep 1"));
    }

    [Theory]
    [InlineData("1+0", TimeControlKind.Clock, 1000, 0, 0)]
    [InlineData("3+2", TimeControlKind.Clock, 3000, 2000, 0)]
    [InlineData("5+0", TimeControlKind.Clock, 5000, 0, 0)]
    [InlineData("5:00+0", TimeControlKind.Clock, 300000, 0, 0)]
    [InlineData("3:00+2", TimeControlKind.Clock, 180000, 2000, 0)]
    [InlineData("5m+0", TimeControlKind.Clock, 300000, 0, 0)]
    [InlineData("3m+2s", TimeControlKind.Clock, 180000, 2000, 0)]
    [InlineData("10+0.1", TimeControlKind.Clock, 10000, 100, 0)]
    [InlineData("0:30+1", TimeControlKind.Clock, 30000, 1000, 0)]
    [InlineData("1:30.5+0.5", TimeControlKind.Clock, 90500, 500, 0)]
    [InlineData("3", TimeControlKind.Clock, 3000, 0, 0)]
    [InlineData("movetime=1000", TimeControlKind.Movetime, 0, 0, 1000)]
    [InlineData("NODES=400", TimeControlKind.Nodes, 0, 0, 400)]
    public void TimeControlSpec_Parses(string text, TimeControlKind kind, int initial, int inc, int fixedLimit)
    {
        var spec = TimeControlSpec.Parse(text);
        Assert.Equal(kind, spec.Kind);
        Assert.Equal(initial, spec.InitialMs);
        Assert.Equal(inc, spec.IncrementMs);
        Assert.Equal(fixedLimit, spec.FixedLimit);
        Assert.Equal(kind == TimeControlKind.Clock, spec.IsClock);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0+0")]
    [InlineData("-1+0")]
    [InlineData("1+")]
    [InlineData("movetime=")]
    [InlineData("movetime=0")]
    [InlineData("nodes=0")]
    [InlineData("1+2+3")]
    [InlineData("1:70+0")]
    public void TimeControlSpec_RejectsInvalid(string text)
    {
        Assert.False(TimeControlSpec.TryParse(text, out _));
    }

    [Fact]
    public void TimeControlSpec_LabelsAndPresets()
    {
        Assert.Contains("5:00+0", TimeControlSpec.Presets);
        Assert.Contains("3:00+2", TimeControlSpec.Presets);
        Assert.Contains("nodes=400", TimeControlSpec.Presets);
        Assert.Equal("400n", TimeControlSpec.Parse("nodes=400").ClockLabel);
        Assert.Equal("1s", TimeControlSpec.Parse("movetime=1000").ClockLabel);
        Assert.Equal("3+2", TimeControlSpec.Parse("3+2").ClockLabel);
        Assert.Equal(300_000, TimeControlSpec.Default.InitialMs);
        Assert.Equal("5:00+0", TimeControlSpec.Default.Raw);
    }

    [Fact]
    public void TournamentGameState_ReplaysOpeningMoves_BeforeFirstEngineMove()
    {
        var g = new TournamentGameState(new GameStarted(
            1, 1, "Lc0", "SF", Start, new[] { "e2e4", "d7d5" }, 60_000, 60_000));
        Assert.Equal(2, g.Moves.Count);
        Assert.Equal(2, g.PlyEvals.Count);
        Assert.Equal(Side.White, g.Board.SideToMove);
        Assert.True(g.ApplyMove(Move(1, 3, "white", "Lc0", "e4d5", "exd5", AfterExd5, new UciScore(false, 40, null), 59_000, 60_000)));
        Assert.Equal(3, g.Moves.Count);
        Assert.Equal(1, MaterialTracker.Compute(g.Board).MaterialBalance);
    }

    [Fact]
    public void PgnSplitter_SplitsMultiGamePgn()
    {
        const string pgn = """
            [Event "Test Cup"]
            [Round "1"]
            [White "A"]
            [Black "B"]
            [Result "1-0"]

            1. e4 { [%clk 0:05:00] } e5 2. Nf3 Nc6 1-0

            [Event "A \"quoted\" Cup"]
            [Round "2"]
            [White "B"]
            [Black "A"]
            [Result "1/2-1/2"]

            1. d4 d5 1/2-1/2

            [Event "No Result Header"]
            [White "C"]
            [Black "D"]

            1. c4 c5 0-1
            """;
        var games = PgnSplitter.Split(pgn);
        Assert.Equal(3, games.Count);
        Assert.Equal(new[] { 1, 2, 3 }, games.Select(g => g.Index));
        Assert.Equal("Test Cup", games[0].Event);
        Assert.Equal("1", games[0].Round);
        Assert.Equal("A", games[0].White);
        Assert.Equal("B", games[0].Black);
        Assert.Equal("1-0", games[0].Result);
        Assert.Contains("Nf3", games[0].RawPgn);
        Assert.Equal("A \"quoted\" Cup", games[1].Event);
        Assert.Equal("1/2-1/2", games[1].Result);
        Assert.Equal(string.Empty, games[2].Round);
        Assert.Equal("C", games[2].White);
        Assert.Equal("0-1", games[2].Result); // fallback from movetext
        Assert.DoesNotContain("No Result Header", games[0].RawPgn);
        Assert.Contains("No Result Header", games[2].RawPgn);
    }

    [Fact]
    public void PgnSplitter_SingleGameAnonymous_AndGarbage()
    {
        Assert.Empty(PgnSplitter.Split(""));
        Assert.Empty(PgnSplitter.Split(null));
        Assert.Empty(PgnSplitter.Split("1. e4 e5 1-0"));

        var one = PgnSplitter.Split("[Event \"Solo\"]\n[Result \"1-0\"]\n\n1. e4 e5 1-0");
        Assert.Single(one);
        Assert.Equal("Solo", one[0].Event);
        Assert.Equal("1-0", one[0].Result);
    }
}
