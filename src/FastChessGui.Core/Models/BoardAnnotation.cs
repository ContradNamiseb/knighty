namespace FastChessGui.Models;

public enum AnnotationColor
{
    Orange, // Default Chess.com / GothamChess arrow
    Red,    // Default Chess.com / GothamChess square highlight (Ctrl+drag for red arrow)
    Green,  // Shift+drag / Shift+click
    Blue,   // Alt+drag / Alt+click
}

public sealed record UserArrow(string From, string To, AnnotationColor Color);

public sealed record SquareHighlight(string Square, AnnotationColor Color);

/// <summary>
/// Chess.com / Lichess / GothamChess-style board annotations drawn with right-click
/// (square highlights) and right-drag (arrows, including L-shaped knight arrows).
/// </summary>
public sealed class BoardAnnotations
{
    readonly List<UserArrow> arrows = new();
    readonly List<SquareHighlight> highlights = new();

    public IReadOnlyList<UserArrow> Arrows => arrows;
    public IReadOnlyList<SquareHighlight> Highlights => highlights;
    public bool IsEmpty => arrows.Count == 0 && highlights.Count == 0;

    public void ToggleArrow(string from, string to, AnnotationColor color)
    {
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || from == to)
            return;
        for (var i = 0; i < arrows.Count; i++)
        {
            if (arrows[i].From == from && arrows[i].To == to)
            {
                if (arrows[i].Color == color)
                    arrows.RemoveAt(i);
                else
                    arrows[i] = new UserArrow(from, to, color);
                return;
            }
        }
        arrows.Add(new UserArrow(from, to, color));
    }

    public void ToggleSquare(string square, AnnotationColor color)
    {
        if (string.IsNullOrEmpty(square))
            return;
        for (var i = 0; i < highlights.Count; i++)
        {
            if (highlights[i].Square == square)
            {
                if (highlights[i].Color == color)
                    highlights.RemoveAt(i);
                else
                    highlights[i] = new SquareHighlight(square, color);
                return;
            }
        }
        highlights.Add(new SquareHighlight(square, color));
    }

    public bool Clear()
    {
        if (IsEmpty) return false;
        arrows.Clear();
        highlights.Clear();
        return true;
    }

    public static bool IsKnightMove(string from, string to)
    {
        if (from.Length != 2 || to.Length != 2)
            return false;
        var df = Math.Abs(to[0] - from[0]);
        var dr = Math.Abs(to[1] - from[1]);
        return (df == 1 && dr == 2) || (df == 2 && dr == 1);
    }
}
