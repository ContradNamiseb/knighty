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
}
