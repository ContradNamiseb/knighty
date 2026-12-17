using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Tournaments;
using FastChessGui.Uci;
using FastChessGui.ViewModels;

namespace FastChessGui.Tests;

public class Iteration4CoreTests
{
    const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";
    const string AfterD5 = "rnbqkbnr/ppp1pppp/8/3p4/4P3/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 2";
    const string AfterExd5 = "rnbqkbnr/ppp1pppp/8/3P4/8/8/PPPP1PPP/RNBQKBNR b KQkq - 0 2";

    static EngineStanding Standing(string name, int games, int wins, int losses, int draws, double score, double elo) =>
        new(name, games, wins, losses, draws, score, elo, 0);

    static ChessBoardState State(int historyCount)
    {
        var h = new[]
        {
            new HistoryEntry("e2e4", "e4", AfterE4),
            new HistoryEntry("d7d5", "d5", AfterD5),
            new HistoryEntry("e4d5", "exd5", AfterExd5),
        };
        var entries = h.Take(historyCount).ToArray();
        var fen = historyCount == 0 ? Start : entries[^1].Fen;
        return new ChessBoardState(fen, Start, historyCount % 2 == 0 ? "white" : "black", false, false,
            "ongoing", "none", Array.Empty<string>(), Array.Empty<string>(), entries);
    }

    [Fact]
    public void Parse_StandingsSprtStatusAndH2H()
    {
        var ev = FastChessRunner.Parse(
            "{\"event\":\"standings\",\"games_played\":4,\"total_games\":10,\"sprt_enabled\":true,"
            + "\"sprt\":{\"llr\":1.42,\"lower_bound\":-2.94,\"upper_bound\":2.94,\"result\":\"continue\"},"
            + "\"engines\":[{\"name\":\"A\",\"games\":4,\"wins\":2,\"losses\":1,\"draws\":1,\"score\":62.5,\"elo\":80.0,\"elo_error\":10.0}],"
            + "\"h2h\":[{\"a\":\"A\",\"b\":\"B\",\"wins\":2,\"losses\":1,\"draws\":1}]}");
        var st = Assert.IsType<StandingsUpdate>(ev);
        Assert.True(st.SprtEnabled);
        Assert.Equal(1.42, st.SprtLlr);
        Assert.NotNull(st.Sprt);
        Assert.Equal(1.42, st.Sprt!.Llr);
        Assert.Equal(-2.94, st.Sprt.LowerBound);
        Assert.Equal(2.94, st.Sprt.UpperBound);
        Assert.Equal("continue", st.Sprt.Result);
        Assert.NotNull(st.H2H);
        Assert.Equal(new HeadToHead("A", "B", 2, 1, 1), Assert.Single(st.H2H!));

        // Backwards-compatible old shape (llr only, no h2h).
        var legacy = Assert.IsType<StandingsUpdate>(FastChessRunner.Parse(
            "{\"event\":\"standings\",\"games_played\":2,\"total_games\":2,\"sprt_enabled\":true,"
            + "\"sprt\":{\"llr\":-0.5},\"engines\":[]}"));
        Assert.Equal(-0.5, legacy.SprtLlr);
        Assert.Null(legacy.Sprt);
        Assert.Empty(legacy.H2H ?? Array.Empty<HeadToHead>());
    }

    [Fact]
    public void Crosstable_RankedRows_ReversalDiagonalUnplayed()
    {
        var update = new StandingsUpdate(4, 6, false, null,
            new[]
            {
                Standing("B", 2, 0, 1, 1, 50, 0),
                Standing("A", 2, 2, 0, 0, 75, 100),
                Standing("D", 0, 0, 0, 0, 0, -200),
            },
            null,
            new[]
            {
                new HeadToHead("A", "B", 1, 0, 1),
                new HeadToHead("C", "B", 1, 0, 1), // stored reverse order (C vs B)
            });
        var ct = CrosstableModel.Build(update);

        Assert.Equal(new[] { "A", "B", "D" }, ct.Engines);
        Assert.Equal(new[] { 1, 2, 3 }, ct.Rows.Select(r => r.Rank));
        Assert.Equal(new[] { "A", "B", "D" }, ct.Rows.Select(r => r.Engine));

        // Diagonal.
        var dA = ct.Rows[0].Cells[0];
        Assert.True(dA.Diagonal);
        Assert.Equal("—", dA.Text);

        // Row A vs B: +1 -0 =1 -> 1.5 points.
        var aB = ct.Rows[0].Cells[1];
        Assert.True(aB.Played);
        Assert.Equal("+1 -0 =1", aB.Text);
        Assert.Equal(1.5, aB.Points);
        Assert.Equal("1.5", aB.PointsText);

        // Row B vs A reverses wins/losses: +0 -1 =1 -> 0.5 points.
        var bA = ct.Rows[1].Cells[0];
        Assert.Equal("+0 -1 =1", bA.Text);
        Assert.Equal(0.5, bA.Points);

        // A vs D unplayed, B vs D unplayed, D row unplayed except diagonal.
        Assert.Equal("·", ct.Rows[0].Cells[2].Text);
        Assert.False(ct.Rows[0].Cells[2].Played);
        Assert.Equal("·", ct.Rows.RowsCell(1, 2).Text);
        Assert.Equal(3, ct.Rows[2].Cells.Count);
        Assert.All(ct.Rows[2].Cells.Select((c, i) => (c, i)), x => Assert.Equal(x.i == 2, x.c.Diagonal));
    }

    [Fact]
    public void EvalSeries_NormalizeClampMateCarryAndTooltips()
    {
        Assert.Equal(0.5, EvalSeries.Normalize(new UciScore(false, 300, null)), 6);
        Assert.Equal(1.0, EvalSeries.Normalize(new UciScore(false, 900, null)));
        Assert.Equal(-0.5, EvalSeries.Normalize(new UciScore(false, -300, null)), 6);
        Assert.Equal(1.0, EvalSeries.Normalize(new UciScore(true, 3, null)));
        Assert.Equal(-1.0, EvalSeries.Normalize(new UciScore(true, -2, null)));

        var pts = EvalSeries.Build(new UciScore?[]
        {
            new(false, 120, null),
            null,
            new(true, 3, null),
            new(false, -900, null),
            new(true, -2, null),
        });
        Assert.Equal(6, pts.Count);
        Assert.Equal(new EvalPoint(0, 0.0, "+0.00", false), pts[0]);
        Assert.Equal(1, pts[1].Ply);
        Assert.Equal(0.2, pts[1].Value, 6);
        Assert.Equal("+1.20", pts[1].Tooltip);
        Assert.True(pts[1].HasScore);
        // Missing eval carries previous value forward.
        Assert.Equal(0.2, pts[2].Value, 6);
        Assert.Equal("+1.20", pts[2].Tooltip);
        Assert.False(pts[2].HasScore);
        Assert.Equal(1.0, pts[3].Value);
        Assert.Equal("#3", pts[3].Tooltip);
        Assert.Equal(-1.0, pts[4].Value);
        Assert.Equal("-9.00", pts[4].Tooltip);
        Assert.Equal(-1.0, pts[5].Value);
        Assert.Equal("#-2", pts[5].Tooltip);
        Assert.Single(EvalSeries.Build(Array.Empty<UciScore?>()));
    }

    [Fact]
    public void TournamentGameState_PlyEvalsThinkingFallbackAndPrefixSnapshots()
    {
        var started = new GameStarted(1, 1, "Lc0", "SF", Start, Array.Empty<string>());
        var g = new TournamentGameState(started);
        var m1 = new MoveMade(1, 1, "white", "Lc0", "e2e4", true, AfterE4, new UciScore(false, 20, null), 10,
            new[] { "e2e4" }, San: "e4");
        Assert.True(g.ApplyMove(m1));
        Assert.Equal(new UciScore(false, 20, null), g.PlyEvals[0]);

        // Ply 2 has no move score: fall back to the thinking score for ply 2.
        g.ApplyThinking(new ThinkingUpdate(1, 2, "black", "SF", new UciScore(false, -45, null), null, 12,
            new[] { "d7d5" }, 1, 1000, 500));
        var m2 = new MoveMade(1, 2, "black", "SF", "d7d5", true, AfterD5, null, 0, Array.Empty<string>(),
            San: "d5");
        Assert.True(g.ApplyMove(m2));
        Assert.Equal(new UciScore(false, -45, null), g.PlyEvals[1]);

        var m3 = new MoveMade(1, 3, "white", "Lc0", "e4d5", true, AfterExd5, new UciScore(false, 35, null), 0,
            Array.Empty<string>(), San: "exd5");
        Assert.True(g.ApplyMove(m3));
        Assert.Equal(3, g.PlyEvals.Count);
        Assert.Equal(new UciScore(false, 35, null), g.PlyEvals[2]);

        var prefix1 = g.ToBoardState(1);
        Assert.Single(prefix1.History);
        Assert.Equal("e4", prefix1.History[0].San);
        Assert.Equal(AfterE4, prefix1.Fen);
        Assert.Equal("black", prefix1.Side);
        Assert.Equal("ongoing", prefix1.Result);
        Assert.False(prefix1.GameOver);
        // Live history is exposed directly; a prefix snapshot stays frozen.
        Assert.Same(g.History, g.ToBoardState().History);
        Assert.NotSame(g.History, prefix1.History);
        Assert.Equal(3, g.History.Count);
        Assert.Equal("exd5", g.History[2].San);
        Assert.Equal(AfterExd5, g.History[2].Fen);

        var prefix0 = g.ToBoardState(0);
        Assert.Empty(prefix0.History);
        Assert.Equal(Start, prefix0.Fen);
        Assert.Equal("white", prefix0.Side);

        g.Finish(new GameFinished(1, "1-0", "adjudication", "TC adjudication", 3));
        Assert.True(g.ToBoardState().GameOver);
        Assert.Equal("1-0", g.ToBoardState().Result);
        Assert.False(g.ToBoardState(2).GameOver);
    }

    [Fact]
    public void MainViewModel_EvalSeriesLiveWatchAndTransfer()
    {
        var vm = MainViewModelTestsHelpers.Create();
        vm.ApplyBoardState(State(2));
        Assert.Equal(3, vm.EvalPoints.Count);
        Assert.False(vm.EvalPoints[2].HasScore);

        // Caller/handoff hydration replaces the series.
        vm.SetPlyEvals(new UciScore?[]
        {
            new(false, 31, null),
            new(true, 2, null),
        });
        Assert.Equal(2, vm.PlyEvals.Count);
        Assert.Equal(0.0517, vm.EvalPoints[1].Value, 3);
        Assert.Equal("+0.31", vm.EvalPoints[1].Tooltip);
        Assert.Equal(1.0, vm.EvalPoints[2].Value);
        Assert.Equal("#2", vm.EvalPoints[2].Tooltip);

        // Live play info records at the current (last) ply.
        vm.ApplyPlayInfo(new EngineInfo("play", 10, null, false, 55, 1000, 1000, 100, 1,
            new[] { "d5d4" }, new[] { "d4" }, null));
        Assert.Equal(0.0917, vm.EvalPoints[2].Value, 3);
        Assert.Equal("+0.55", vm.EvalPoints[2].Tooltip);

        // Watch info (White POV score) records at the current ply too.
        vm.ApplyWatchInfo("Lc0", new UciScore(false, -30, null), 5, 1000, Array.Empty<string>());
        Assert.Equal(-0.05, vm.EvalPoints[2].Value, 6);
        Assert.Equal("-0.30", vm.EvalPoints[2].Tooltip);

        // Growing the board history keeps prefix evals and pads new plies.
        vm.ApplyBoardState(State(3));
        Assert.Equal(3, vm.PlyEvals.Count);
        Assert.Equal(new UciScore(false, -30, null), vm.PlyEvals[1]);
        Assert.Null(vm.PlyEvals[2]);
        Assert.Equal(4, vm.EvalPoints.Count);

        // Shrinking (takeback/new position) trims to history length.
        vm.ApplyBoardState(State(1));
        Assert.Single(vm.PlyEvals);
    }

    [Fact]
    public void MainViewModel_WatchThinkingSkipsGraphChurnWhenRequested()
    {
        var vm = MainViewModelTestsHelpers.Create();
        vm.ApplyBoardState(State(2));
        var changed = new List<string>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        vm.ApplyWatchInfo("Lc0", new UciScore(false, 55, null), 12, 1000,
            new[] { "e2e4", "e7e5" }, recordPlyEval: false);
        Assert.Equal("+0.55", vm.EvalText);
        Assert.Contains("depth 12", vm.EngineText);
        Assert.Null(vm.PlyEvals[1]);
        Assert.DoesNotContain(nameof(MainViewModel.EvalPoints), changed);
        Assert.Contains(nameof(MainViewModel.Arrows), changed);

        // Repeated identical info must not re-notify the labels/arrow.
        changed.Clear();
        vm.ApplyWatchInfo("Lc0", new UciScore(false, 55, null), 12, 1000,
            new[] { "e2e4", "e7e5" }, recordPlyEval: false);
        Assert.Empty(changed);

        // Recording the same current-ply score is also a no-op.
        vm.RecordEvalWhitePov(new UciScore(false, 20, null));
        var before = vm.EvalPoints[1].Value;
        changed.Clear();
        vm.RecordEvalWhitePov(new UciScore(false, 20, null));
        Assert.Equal(before, vm.EvalPoints[1].Value);
        Assert.DoesNotContain(nameof(MainViewModel.EvalPoints), changed);
    }
}

static class CrosstableRowTestExtensions
{
    public static CrosstableCell RowsCell(this IReadOnlyList<CrosstableRow> rows, int r, int c) => rows[r].Cells[c];
}
