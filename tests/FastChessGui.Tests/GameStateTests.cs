using FastChessGui.Models;

namespace FastChessGui.Tests;

public class GameStateTests
{
    [Fact]
    public void StartPosition_Has32PiecesWhiteToMove()
    {
        var g = new GameState();
        Assert.Equal(32, g.PieceCount());
        Assert.Equal(Side.White, g.SideToMove);
        Assert.Equal(new Piece(Side.White, PieceKind.King), g["e1"]);
        Assert.Equal(new Piece(Side.Black, PieceKind.Queen), g["d8"]);
        Assert.Null(g["e4"]);
    }

    [Fact]
    public void RuyLopez_MovesApplyAndTurnFlips()
    {
        var g = new GameState();
        foreach (var m in new[] { "e2e4", "e7e5", "g1f3", "b8c6", "f1b5" })
            g.ApplyUciMove(m);
        Assert.Equal(new Piece(Side.White, PieceKind.Bishop), g["b5"]);
        Assert.Equal(new Piece(Side.Black, PieceKind.Pawn), g["e5"]);
        Assert.Equal(new Piece(Side.Black, PieceKind.Knight), g["c6"]);
        Assert.Null(g["f1"]);
        Assert.Equal(Side.Black, g.SideToMove);
        Assert.Equal(5, g.Moves.Count);
    }

    [Fact]
    public void Castling_MovesKingAndRook()
    {
        var g = new GameState();
        foreach (var m in new[] { "e2e4", "e7e5", "g1f3", "b8c6", "f1c4", "f8c5", "e1g1" })
            g.ApplyUciMove(m);
        Assert.Equal(new Piece(Side.White, PieceKind.King), g["g1"]);
        Assert.Equal(new Piece(Side.White, PieceKind.Rook), g["f1"]);
        Assert.Null(g["e1"]);
        Assert.Null(g["h1"]);
    }

    [Fact]
    public void Promotion_ReplacesPawn()
    {
        var g = new GameState();
        g.LoadFen("8/P7/8/8/8/8/8/4K2k w");
        g.ApplyUciMove("a7a8q");
        Assert.Equal(new Piece(Side.White, PieceKind.Queen), g["a8"]);
        Assert.Equal(3, g.PieceCount());
    }

    [Fact]
    public void SquareName_RoundTrips()
    {
        Assert.Equal("e4", GameState.SquareName(GameState.Square("e4")));
        Assert.Equal("a1", GameState.SquareName(0));
        Assert.Equal("h8", GameState.SquareName(63));
    }

    [Fact]
    public void BadInput_Throws()
    {
        var g = new GameState();
        Assert.Throws<ArgumentException>(() => g.ApplyUciMove("e9"));
        Assert.Throws<InvalidOperationException>(() => g.ApplyUciMove("e4e5"));
        Assert.Throws<ArgumentException>(() => GameState.Square("z9"));
    }

    [Fact]
    public void CapturedGlyphs_MapEveryPieceKindToItsOwnGlyph()
    {
        // Regression: the glyph table used to be ordered Q,R,B,N,P but indexed
        // by PieceKind (Pawn=0, Knight=1, ...), so captured pawns rendered as queens.
        var all = new[]
        {
            PieceKind.Pawn, PieceKind.Knight, PieceKind.Bishop,
            PieceKind.Rook, PieceKind.Queen, PieceKind.King,
        };
        Assert.Equal("♙♘♗♖♕♔", MaterialTracker.CapturedGlyphs(all, capturedWhitePieces: true));
        Assert.Equal("♟♞♝♜♛♚", MaterialTracker.CapturedGlyphs(all, capturedWhitePieces: false));
        Assert.Equal("♟", MaterialTracker.CapturedGlyphs(new[] { PieceKind.Pawn }, capturedWhitePieces: false));
        Assert.Equal("♙", MaterialTracker.CapturedGlyphs(new[] { PieceKind.Pawn }, capturedWhitePieces: true));
        Assert.Equal(string.Empty, MaterialTracker.CapturedGlyphs(Array.Empty<PieceKind>(), capturedWhitePieces: false));
    }
}
