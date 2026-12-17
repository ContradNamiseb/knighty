using FastChessGui.Uci;

namespace FastChessGui.Models;

public enum MoveQuality
{
    Normal,
    Inaccuracy,
    Mistake,
    Blunder,
}

public sealed record GameReportSummary(
    int WhiteInaccuracies,
    int WhiteMistakes,
    int WhiteBlunders,
    int BlackInaccuracies,
    int BlackMistakes,
    int BlackBlunders,
    int EvaluatedPlies)
{
    public bool HasData => EvaluatedPlies > 0;

    public string CompactText =>
        $"W: {WhiteBlunders}?? {WhiteMistakes}? {WhiteInaccuracies}?!  ·  B: {BlackBlunders}?? {BlackMistakes}? {BlackInaccuracies}?!";
}

// Classifies per-ply move quality from White-POV engine evaluations using
// win-probability loss (standard Lichess logistic curve).
public static class MoveClassifier
{
    public static double WinProbability(UciScore? score)
    {
        if (score is null)
            return 50.0;
        if (score.IsMate)
            return score.Value >= 0 ? 100.0 : 0.0;
        var cp = Math.Clamp(score.Value, -1500, 1500);
        return 50.0 + 50.0 * (2.0 / (1.0 + Math.Exp(-0.00368208 * cp)) - 1.0);
    }

    public static (IReadOnlyList<MoveQuality> Qualities, GameReportSummary Summary) Analyze(
        IReadOnlyList<UciScore?> plyEvals, bool startsWithWhite = true)
    {
        var count = plyEvals.Count;
        if (count == 0)
            return (Array.Empty<MoveQuality>(), new GameReportSummary(0, 0, 0, 0, 0, 0, 0));

        var qualities = new MoveQuality[count];
        int wi = 0, wm = 0, wb = 0, bi = 0, bm = 0, bb = 0, evaluated = 0;

        // Ply 0 starts from ~equal (50% win probability) when no prior eval exists.
        double? prevWp = 50.0;
        for (var i = 0; i < count; i++)
        {
            var cur = plyEvals[i];
            if (cur is null)
            {
                qualities[i] = MoveQuality.Normal;
                prevWp = null;
                continue;
            }
            var curWp = WinProbability(cur);
            evaluated++;
            var whiteMoved = startsWithWhite ? (i % 2 == 0) : (i % 2 == 1);
            if (prevWp.HasValue)
            {
                // Loss from the moving side's perspective (0..100).
                var loss = whiteMoved ? (prevWp.Value - curWp) : (curWp - prevWp.Value);
                var q = loss >= 20.0 ? MoveQuality.Blunder
                      : loss >= 10.0 ? MoveQuality.Mistake
                      : loss >= 5.0  ? MoveQuality.Inaccuracy
                      : MoveQuality.Normal;
                qualities[i] = q;
                if (whiteMoved)
                {
                    if (q == MoveQuality.Blunder) wb++;
                    else if (q == MoveQuality.Mistake) wm++;
                    else if (q == MoveQuality.Inaccuracy) wi++;
                }
                else
                {
                    if (q == MoveQuality.Blunder) bb++;
                    else if (q == MoveQuality.Mistake) bm++;
                    else if (q == MoveQuality.Inaccuracy) bi++;
                }
            }
            prevWp = curWp;
        }

        return (qualities, new GameReportSummary(wi, wm, wb, bi, bm, bb, evaluated));
    }

    public static string Glyph(MoveQuality q) => q switch
    {
        MoveQuality.Blunder => "??",
        MoveQuality.Mistake => "?",
        MoveQuality.Inaccuracy => "?!",
        _ => string.Empty,
    };
}
