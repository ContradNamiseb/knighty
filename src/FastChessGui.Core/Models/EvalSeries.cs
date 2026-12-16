using FastChessGui.Uci;

namespace FastChessGui.Models;

public sealed record EvalPoint(int Ply, double Value, string Tooltip, bool HasScore);

// Pure mapping of per-ply White-POV evaluations (ply 1..N) into graph points
// normalized to [-1, +1]. A synthetic start point at ply 0 is always included;
// missing evals carry the previous value forward (mate is pinned to ±1.0).
public static class EvalSeries
{
    public const double CpClamp = 600.0;

    public static double Normalize(UciScore? score)
    {
        if (score is null)
            return 0.0;
        if (score.IsMate)
            return score.Value > 0 ? 1.0 : score.Value < 0 ? -1.0 : 0.0;
        return Math.Clamp(score.Value / CpClamp, -1.0, 1.0);
    }

    public static string Format(UciScore? score)
    {
        if (score is null)
            return "+0.00";
        if (score.IsMate)
            return score.Value > 0 ? $"#{score.Value}" : $"#-{Math.Abs(score.Value)}";
        var v = score.Value;
        return $"{(v >= 0 ? "+" : "-")}{Math.Abs(v) / 100}.{Math.Abs(v) % 100:D2}";
    }

    public static IReadOnlyList<EvalPoint> Build(IReadOnlyList<UciScore?>? plies)
    {
        var points = new List<EvalPoint> { new(0, 0.0, "+0.00", false) };
        var value = 0.0;
        var tooltip = "+0.00";
        if (plies is not null)
        {
            for (var i = 0; i < plies.Count; i++)
            {
                var score = plies[i];
                if (score is not null)
                {
                    value = Normalize(score);
                    tooltip = Format(score);
                }
                points.Add(new EvalPoint(i + 1, value, tooltip, score is not null));
            }
        }
        return points;
    }
}
