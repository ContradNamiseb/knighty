namespace FastChessGui.Tournaments;

public sealed record CrosstableCell(
    int Wins, int Losses, int Draws, double Points, string Text, bool Played, bool Diagonal)
{
    public string PointsText => Diagonal || !Played ? string.Empty : Points.ToString("0.##");
}

public sealed record CrosstableRow(
    int Rank, string Engine, double ScorePercent, double Elo, IReadOnlyList<CrosstableCell> Cells);

public sealed record Crosstable(IReadOnlyList<string> Engines, IReadOnlyList<CrosstableRow> Rows);

// Pure N×N head-to-head builder from a StandingsUpdate. Rows and columns follow
// the ranked engine order; every cell is from the row engine's POV (+W -L =D
// and score points: win 1, draw 0.5, loss 0). Missing pairs show "·".
public static class CrosstableModel
{
    static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public static Crosstable Build(StandingsUpdate update)
    {
        var ranked = update.Engines
            .OrderByDescending(e => e.Score)
            .ThenByDescending(e => e.Elo)
            .ThenBy(e => e.Name, Names)
            .ToList();
        var engines = ranked.Select(e => e.Name).ToList();
        var lookup = new Dictionary<string, HeadToHead>(Names);
        if (update.H2H is not null)
        {
            foreach (var h in update.H2H)
                lookup[$"{h.A}\u001f{h.B}"] = h;
        }

        CrosstableCell Cell(string row, string col)
        {
            if (Names.Equals(row, col))
                return new CrosstableCell(0, 0, 0, 0, "—", false, true);
            HeadToHead? pair = null;
            int wins = 0, losses = 0, draws = 0;
            if (lookup.TryGetValue($"{row}\u001f{col}", out var direct))
            {
                pair = direct;
                wins = direct.Wins;
                losses = direct.Losses;
                draws = direct.Draws;
            }
            else if (lookup.TryGetValue($"{col}\u001f{row}", out var reverse))
            {
                pair = reverse;
                wins = reverse.Losses;
                losses = reverse.Wins;
                draws = reverse.Draws;
            }
            if (pair is null || wins + losses + draws == 0)
                return new CrosstableCell(0, 0, 0, 0, "·", false, false);
            var points = wins + draws * 0.5;
            return new CrosstableCell(wins, losses, draws, points, $"+{wins} -{losses} ={draws}", true, false);
        }

        var rows = new List<CrosstableRow>(ranked.Count);
        for (var i = 0; i < ranked.Count; i++)
        {
            var engine = ranked[i];
            var cells = new List<CrosstableCell>(engines.Count);
            foreach (var col in engines)
                cells.Add(Cell(engine.Name, col));
            rows.Add(new CrosstableRow(i + 1, engine.Name, engine.Score, engine.Elo, cells));
        }
        return new Crosstable(engines, rows);
    }
}
