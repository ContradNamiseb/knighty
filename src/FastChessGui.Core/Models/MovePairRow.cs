using FastChessGui.Session;

namespace FastChessGui.Models;

// One row of the 2-column notation panel. Plys are 1-based history indices
// (matching MainViewModel.ShowPly). A custom FEN can start with Black to move,
// which yields a leading "34. ... Nf6" style row with WhitePly == null.
public sealed record MovePairRow(
    int MoveNumber,
    int? WhitePly,
    string? WhiteSan,
    int? BlackPly,
    string? BlackSan)
{
    public bool HasWhite => WhiteSan is not null;
    public bool HasBlack => BlackSan is not null;

    public static IReadOnlyList<MovePairRow> Build(string startFen, IReadOnlyList<HistoryEntry> history)
    {
        var rows = new List<MovePairRow>();
        var fields = (startFen ?? string.Empty).Split(' ');
        var blackToMove = fields.Length > 1 && fields[1] == "b";
        var moveNumber = fields.Length > 5 && int.TryParse(fields[5], out var n) && n > 0 ? n : 1;

        var i = 0;
        while (i < history.Count)
        {
            int? wp = null, bp = null;
            string? ws = null, bs = null;
            if (!blackToMove && i < history.Count)
            {
                wp = i + 1;
                ws = history[i].San;
                i++;
            }
            if (i < history.Count)
            {
                bp = i + 1;
                bs = history[i].San;
                i++;
            }
            rows.Add(new MovePairRow(moveNumber, wp, ws, bp, bs));
            moveNumber++;
            blackToMove = false;
        }
        return rows;
    }
}
