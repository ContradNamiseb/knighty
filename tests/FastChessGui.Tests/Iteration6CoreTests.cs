using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Themes;
using FastChessGui.Uci;
using FastChessGui.ViewModels;

namespace FastChessGui.Tests;

public class Iteration6CoreTests
{
    const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    [Fact]
    public void EcoBook_MatchesLongestPrefix_AndScrubPly()
    {
        var najdorf = new[] { "e2e4", "c7c5", "g1f3", "d7d6", "d2d4", "c5d4", "f3d4", "g8f6", "b1c3", "a7a6", "h2h3" };
        var full = EcoBook.Match(Start, najdorf);
        Assert.NotNull(full);
        Assert.Equal("B90", full!.Eco);
        Assert.Contains("Najdorf", full.Name);
        Assert.Equal(10, full.MatchedPlies);

        // Scrubbing back to ply 2 reports Sicilian Defense (B20).
        var ply2 = EcoBook.Match(Start, najdorf, upToPly: 2);
        Assert.NotNull(ply2);
        Assert.Equal("B20", ply2!.Eco);
        Assert.Equal("Sicilian Defense", ply2.Name);

        // Non-startpos FEN never misclassifies an opening.
        Assert.Null(EcoBook.Match("8/8/8/4k3/8/8/4K3/8 w - - 0 1", new[] { "e2e4" }));
    }

    [Fact]
    public void MoveClassifier_DetectsInaccuracyMistakeBlunder_AndMate()
    {
        // Ply 1 (White): +30 (normal)
        // Ply 2 (Black): +30 -> +160 (White wp rises ~12%: Black Mistake)
        // Ply 3 (White): +160 -> -250 (White wp drops >35%: White Blunder)
        // Ply 4 (Black): -250 -> -170 (Black wp drops ~6%: Black Inaccuracy)
        var evals = new UciScore?[]
        {
            new(false, 30, null),
            new(false, 160, null),
            new(false, -250, null),
            new(false, -170, null),
        };
        var (qualities, report) = MoveClassifier.Analyze(evals, startsWithWhite: true);
        Assert.Equal(4, qualities.Count);
        Assert.Equal(MoveQuality.Normal, qualities[0]);
        Assert.Equal(MoveQuality.Mistake, qualities[1]);
        Assert.Equal(MoveQuality.Blunder, qualities[2]);
        Assert.Equal(MoveQuality.Inaccuracy, qualities[3]);

        Assert.True(report.HasData);
        Assert.Equal(1, report.WhiteBlunders);
        Assert.Equal(1, report.BlackMistakes);
        Assert.Equal(1, report.BlackInaccuracies);
        Assert.Contains("W: 1?? 0? 0?!", report.CompactText);
        Assert.Contains("B: 0?? 1? 1?!", report.CompactText);

        Assert.Equal(100.0, MoveClassifier.WinProbability(new UciScore(true, 3, null)));
        Assert.Equal(0.0, MoveClassifier.WinProbability(new UciScore(true, -2, null)));
    }

    [Fact]
    public void BoardSetupModel_BuildsFen_SanitizesCastling_AndValidates()
    {
        var model = new BoardSetupModel();
        Assert.Equal(BoardSetupModel.StartPositionFen, model.ToFen());
        Assert.Null(model.ValidateBasic());

        // Clear fails validation (no kings).
        model.Clear();
        Assert.Contains("White king", model.ValidateBasic());

        model["e1"] = new Piece(Side.White, PieceKind.King);
        Assert.Contains("Black king", model.ValidateBasic());

        model["e8"] = new Piece(Side.Black, PieceKind.King);
        model["a1"] = new Piece(Side.White, PieceKind.Pawn);
        Assert.Contains("rank 1 or rank 8", model.ValidateBasic());

        // Replace rank-1 pawn with rook and enable White Q-side castling only.
        model["a1"] = new Piece(Side.White, PieceKind.Rook);
        model.WhiteCastleK = true; // no h1 rook -> sanitized out
        model.WhiteCastleQ = true;
        model.SideToMove = Side.Black;
        Assert.Null(model.ValidateBasic());
        Assert.Equal("4k3/8/8/8/8/8/8/R3K3 b Q - 0 1", model.ToFen());
    }

    [Fact]
    public void MainViewModel_TracksOpening_Premove_AndGameReport()
    {
        var vm = new MainViewModel(new ThemeManager(ThemeLoader.LoadEmbedded()));
        var hist = new[]
        {
            new HistoryEntry("d2d4", "d4", "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - 0 1"),
            new HistoryEntry("d7d5", "d5", "rnbqkbnr/ppp1pppp/8/3p4/3P4/8/PPP1PPPP/RNBQKBNR w KQkq - 0 2"),
            new HistoryEntry("c2c4", "c4", "rnbqkbnr/ppp1pppp/8/3p4/2PP4/8/PP2PPPP/RNBQKBNR b KQkq - 0 2"),
        };
        vm.ApplyBoardState(new ChessBoardState(
            hist[^1].Fen, Start, "black", false, false, "ongoing", "none",
            Array.Empty<string>(), Array.Empty<string>(), hist));

        Assert.NotNull(vm.Opening);
        Assert.Equal("D06", vm.Opening!.Eco);
        Assert.Equal("Queen's Gambit", vm.Opening.Name);

        vm.ShowPly(1);
        Assert.Equal("A40", vm.Opening!.Eco);

        vm.SetPremove("g1", "f3");
        Assert.Equal("g1", vm.PremoveFrom);
        Assert.Equal("f3", vm.PremoveTo);
        vm.SetPremove(null, null);
        Assert.Null(vm.PremoveFrom);

        vm.SetPlyEvals(new UciScore?[] { new(false, 20, null), new(false, 25, null), new(false, -300, null) });
        Assert.True(vm.GameReport.HasData);
        Assert.Equal(1, vm.GameReport.WhiteBlunders);
    }
}
