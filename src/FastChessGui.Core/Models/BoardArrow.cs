namespace FastChessGui.Models;

public sealed record BoardArrow(string From, string To, int Rank, bool IsPrimary);

public static class BoardArrows
{
    // Extracts the first PV move (UCI) of a MultiPV line as a board arrow.
    public static BoardArrow? FromPv(int rank, IReadOnlyList<string> pv)
    {
        if (pv.Count == 0)
            return null;
        var move = pv[0];
        if (move.Length < 4)
            return null;
        var a = move[0];
        var b = move[2];
        if (a is < 'a' or > 'h' || b is < 'a' or > 'h')
            return null;
        return new BoardArrow(move[..2], move.Substring(2, 2), rank, rank == 1);
    }
}
