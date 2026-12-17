namespace FastChessGui.Models;

public sealed record MaterialSummary(
    IReadOnlyList<PieceKind> WhiteCaptured,
    IReadOnlyList<PieceKind> BlackCaptured,
    int MaterialBalance);

// Uses exact captures tracked by GameState.ApplyUciMove (works for custom FENs
// and promotions; no board-count guessing). Captured lists are ordered by
// value Q,R,B,N,P. Balance is White's captured value minus Black's; P=1 N=3 B=3 R=5 Q=9.
public static class MaterialTracker
{
    static readonly (PieceKind Kind, int Value)[] Order =
    {
        (PieceKind.Queen, 9), (PieceKind.Rook, 5), (PieceKind.Bishop, 3),
        (PieceKind.Knight, 3), (PieceKind.Pawn, 1),
    };

    static int Value(PieceKind kind) => kind switch
    {
        PieceKind.Queen => 9,
        PieceKind.Rook => 5,
        PieceKind.Bishop => 3,
        PieceKind.Knight => 3,
        PieceKind.Pawn => 1,
        _ => 0,
    };

    static List<PieceKind> Ordered(IReadOnlyList<PieceKind> captured)
    {
        var list = new List<PieceKind>(captured.Count);
        foreach (var (kind, _) in Order)
            for (var i = 0; i < captured.Count; i++)
                if (captured[i] == kind) list.Add(kind);
        return list;
    }

    public static MaterialSummary Compute(GameState state)
    {
        var white = Ordered(state.WhiteCaptured);
        var black = Ordered(state.BlackCaptured);
        var balance = 0;
        foreach (var k in white) balance += Value(k);
        foreach (var k in black) balance -= Value(k);
        return new MaterialSummary(white, black, balance);
    }

    // Unicode chess glyphs for captured pieces, e.g. a Black pawn captured by
    // White renders as the Black pawn glyph (not the Queen glyph).
    public static string CapturedGlyphs(IReadOnlyList<PieceKind> list, bool capturedWhitePieces)
    {
        if (list.Count == 0) return string.Empty;
        var sb = new System.Text.StringBuilder(list.Count);
        foreach (var kind in list)
        {
            sb.Append((kind, capturedWhitePieces) switch
            {
                (PieceKind.King, true) => "♔",
                (PieceKind.Queen, true) => "♕",
                (PieceKind.Rook, true) => "♖",
                (PieceKind.Bishop, true) => "♗",
                (PieceKind.Knight, true) => "♘",
                (PieceKind.Pawn, true) => "♙",
                (PieceKind.King, false) => "♚",
                (PieceKind.Queen, false) => "♛",
                (PieceKind.Rook, false) => "♜",
                (PieceKind.Bishop, false) => "♝",
                (PieceKind.Knight, false) => "♞",
                _ => "♟",
            });
        }
        return sb.ToString();
    }
}
