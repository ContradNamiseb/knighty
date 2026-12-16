using FastChessGui.Models;
using FastChessGui.Session;

namespace FastChessGui.Tests;

public class Iteration2CoreTests
{
    [Fact]
    public void Material_StartPosition_EmptyAndBalanced()
    {
        var m = MaterialTracker.Compute(new GameState());
        Assert.Empty(m.WhiteCaptured);
        Assert.Empty(m.BlackCaptured);
        Assert.Equal(0, m.MaterialBalance);
    }

    [Fact]
    public void Material_CapturesOrderedAndBalance()
    {
        var g = new GameState();
        foreach (var mv in new[] { "e2e4", "d7d5", "e4d5", "d8d5", "b1c3", "d5a2" })
            g.ApplyUciMove(mv);
        // White captured a black pawn (e4xd5), then black Qxd5 and Qxa2 captured two white pawns.
        var m = MaterialTracker.Compute(g);
        Assert.Equal(new[] { PieceKind.Pawn }, m.WhiteCaptured);
        Assert.Equal(new[] { PieceKind.Pawn, PieceKind.Pawn }, m.BlackCaptured);
        Assert.Equal(-1, m.MaterialBalance);
    }

    [Fact]
    public void Material_QueenCapture_OrderedFirst()
    {
        var g = new GameState();
        g.LoadFen("4k3/8/8/3q4/4P3/8/8/4K3 w - - 0 1");
        g.ApplyUciMove("e4d5"); // white pawn captures black queen
        var m = MaterialTracker.Compute(g);
        Assert.Equal(new[] { PieceKind.Queen }, m.WhiteCaptured);
        Assert.Equal(9, m.MaterialBalance);
    }

    [Fact]
    public void Material_Promotion_NeverNegativeOrExcess()
    {
        var g = new GameState();
        g.LoadFen("4k3/P7/8/8/8/8/8/4K3 w - - 0 1");
        g.ApplyUciMove("a7a8q");
        var m = MaterialTracker.Compute(g);
        // Promoted pawn is not a capture; counts must stay sane (non-negative).
        Assert.All(m.WhiteCaptured, _ => Assert.True(true));
        Assert.Empty(m.WhiteCaptured);
        Assert.Empty(m.BlackCaptured);
        Assert.Equal(0, m.MaterialBalance);
    }

    [Fact]
    public void BoardArrow_FromPv_PrimarySecondaryAndInvalid()
    {
        var a = BoardArrows.FromPv(1, new[] { "e2e4", "e7e5" });
        Assert.Equal(new BoardArrow("e2", "e4", 1, true), a);
        var b = BoardArrows.FromPv(2, new[] { "d2d4" });
        Assert.Equal(new BoardArrow("d2", "d4", 2, false), b);
        Assert.Null(BoardArrows.FromPv(1, Array.Empty<string>()));
        Assert.Null(BoardArrows.FromPv(1, new[] { "xx" }));
        Assert.Null(BoardArrows.FromPv(1, new[] { "z2z4" }));
    }

    [Fact]
    public void MovePairRows_WhiteStart()
    {
        const string fen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        var h = new[]
        {
            new HistoryEntry("e2e4", "e4", "f1"),
            new HistoryEntry("e7e5", "e5", "f2"),
            new HistoryEntry("g1f3", "Nf3", "f3"),
        };
        var rows = MovePairRow.Build(fen, h);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new MovePairRow(1, 1, "e4", 2, "e5"), rows[0]);
        Assert.Equal(new MovePairRow(2, 3, "Nf3", null, null), rows[1]);
        Assert.True(rows[0].HasWhite && rows[0].HasBlack && rows[1].HasWhite && !rows[1].HasBlack);
    }

    [Fact]
    public void MovePairRows_BlackToMoveCustomFen()
    {
        const string fen = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 34";
        var h = new[]
        {
            new HistoryEntry("g8f6", "Nf6", "f1"),
            new HistoryEntry("e4e5", "e5", "f2"),
            new HistoryEntry("f6g8", "Ng8", "f3"),
        };
        var rows = MovePairRow.Build(fen, h);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new MovePairRow(34, null, null, 1, "Nf6"), rows[0]);
        Assert.Equal(new MovePairRow(35, 2, "e5", 3, "Ng8"), rows[1]);
    }

    [Fact]
    public void EngineRegistry_OptionSchemaRoundTrip()
    {
        var file = Path.Combine(Path.GetTempPath(), $"engines-schema-{Guid.NewGuid():N}.json");
        try
        {
            var schema = new List<EngineOptionInfo>
            {
                new("Hash", "spin", "16", "1", "1024", new List<string>()),
                new("Style", "combo", "Normal", null, null, new List<string> { "Solid", "Normal" }),
                new("WeightsFile", "string", "C:/net.pb.gz", null, null, new List<string>()),
            };
            var reg = new EngineRegistry(file);
            reg.AddOrUpdate(new EngineRecord("Lc0", @"C:\lc0.exe", OptionSchema: schema));
            var loaded = new EngineRegistry(file).Find("lc0");
            Assert.NotNull(loaded?.OptionSchema);
            Assert.Equal(3, loaded!.OptionSchema!.Count);
            Assert.Equal("spin", loaded.OptionSchema[0].Type);
            Assert.Equal(new[] { "Solid", "Normal" }, loaded.OptionSchema[1].Vars);
            Assert.Equal(@"C:\lc0.exe", loaded.Path);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public void MainViewModel_LocalGame_TracksCapturedMaterialThroughScrub()
    {
        const string start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        const string afterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";
        const string afterD5 = "rnbqkbnr/ppp1pppp/8/3p4/4P3/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 2";
        const string afterExd5 = "rnbqkbnr/ppp1pppp/8/3P4/8/8/PPPP1PPP/RNBQKBNR b KQkq - 0 2";
        var history = new[]
        {
            new HistoryEntry("e2e4", "e4", afterE4),
            new HistoryEntry("d7d5", "d5", afterD5),
            new HistoryEntry("e4d5", "exd5", afterExd5),
        };
        var state = new ChessBoardState(afterExd5, start, "black", false, false, "ongoing", "none",
            Array.Empty<string>(), Array.Empty<string>(), history);
        var vm = MainViewModelTestsHelpers.Create();
        vm.ApplyBoardState(state);
        var live = MaterialTracker.Compute(vm.State);
        Assert.Equal(new[] { PieceKind.Pawn }, live.WhiteCaptured);
        Assert.Empty(live.BlackCaptured);
        Assert.Equal(1, live.MaterialBalance);

        vm.ShowPly(1);
        Assert.Empty(MaterialTracker.Compute(vm.State).WhiteCaptured);
        Assert.Equal(0, MaterialTracker.Compute(vm.State).MaterialBalance);

        vm.ShowPly(3);
        Assert.Equal(new[] { PieceKind.Pawn }, MaterialTracker.Compute(vm.State).WhiteCaptured);
        Assert.False(vm.IsViewingHistory);
    }

    [Fact]
    public void MainViewModel_Arrows_ToggleAndClear()
    {
        var vm = MainViewModelTestsHelpers.Create();
        vm.UpdateAnalysis(new EngineInfo("analysis", 20, 30, false, 31, 1000, 5000, 10, 1,
            new[] { "e2e4", "e7e5" }, new[] { "e4", "e5" }, null));
        vm.UpdateAnalysis(new EngineInfo("analysis", 18, 28, false, 20, 900, 4000, 9, 2,
            new[] { "d2d4", "d7d5" }, new[] { "d4", "d5" }, null));
        Assert.Equal(2, vm.Arrows.Count);
        Assert.True(vm.Arrows[0].IsPrimary);
        Assert.Equal("e2", vm.Arrows[0].From);
        Assert.Equal("d2", vm.Arrows[1].From);
        Assert.False(vm.Arrows[1].IsPrimary);

        vm.ShowPvArrows = false;
        Assert.Empty(vm.Arrows);
        vm.ShowPvArrows = true;
        Assert.Equal(2, vm.Arrows.Count);

        vm.ResetAnalysis();
        Assert.Empty(vm.Arrows);
    }
}

public static class MainViewModelTestsHelpers
{
    public static FastChessGui.ViewModels.MainViewModel Create() =>
        new(new FastChessGui.Themes.ThemeManager(FastChessGui.Themes.ThemeLoader.LoadAll(
            Path.Combine(AppContext.BaseDirectory, "Themes", "themes")), "Neon Lime"));
}
