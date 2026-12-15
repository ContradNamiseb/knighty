namespace FastChessGui.Uci;

// Pure parsing of UCI engine output lines. Kept static and allocation-light
// so the reader loop and the unit tests share exactly one implementation.
public static class UciParser
{
    public static UciOption? ParseOption(string line)
    {
        // option name Hash type spin default 16 min 1 max 131072
        // option name Style type combo default Normal var Solid var Normal
        // option name Ponder type check default false
        // option name Clear Hash type button
        var tokens = Tokenize(line);
        if (tokens.Count < 4 || tokens[0] != "option" || tokens[1] != "name")
            return null;

        var typeIdx = tokens.IndexOf("type");
        if (typeIdx < 0 || typeIdx + 1 >= tokens.Count)
            return null;

        var name = string.Join(' ', tokens.GetRange(2, typeIdx - 2));
        var type = tokens[typeIdx + 1];
        string? def = null, min = null, max = null;
        List<string>? vars = null;

        for (var i = typeIdx + 2; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case "default" when i + 1 < tokens.Count:
                    def = ReadValue(tokens, ref i);
                    break;
                case "min" when i + 1 < tokens.Count:
                    min = tokens[++i];
                    break;
                case "max" when i + 1 < tokens.Count:
                    max = tokens[++i];
                    break;
                case "var" when i + 1 < tokens.Count:
                    vars ??= new List<string>();
                    vars.Add(ReadValue(tokens, ref i));
                    break;
            }
        }

        return new UciOption(name, type, def, min, max, vars);
    }

    public static UciInfo? ParseInfo(string line)
    {
        // info depth 24 seldepth 40 score cp 31 ... pv e2e4
        // info multipv 2 depth 24 score cp 28 ... pv d2d4  (depth is NOT first)
        // info string ...  -> null (not a search update)
        var tokens = Tokenize(line);
        if (tokens.Count < 2 || tokens[0] != "info" || tokens[1] == "string")
            return null;
        var depthIdx = tokens.IndexOf("depth");
        if (depthIdx < 0 || depthIdx + 1 >= tokens.Count || !int.TryParse(tokens[depthIdx + 1], out var depth))
            return null;

        int? selDepth = null;
        UciScore? score = null;
        long? nodes = null, nps = null, timeMs = null;
        var pv = new List<string>();
        var multiPv = 1;

        for (var i = 1; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case "seldepth" when Next(tokens, i, out var v) && int.TryParse(v, out var sd):
                    selDepth = sd; i++;
                    break;
                case "score" when i + 2 < tokens.Count:
                    score = ParseScore(tokens, ref i);
                    break;
                case "nodes" when Next(tokens, i, out var vn) && long.TryParse(vn, out var n):
                    nodes = n; i++;
                    break;
                case "nps" when Next(tokens, i, out var vs) && long.TryParse(vs, out var s):
                    nps = s; i++;
                    break;
                case "time" when Next(tokens, i, out var vt) && long.TryParse(vt, out var t):
                    timeMs = t; i++;
                    break;
                case "multipv" when Next(tokens, i, out var vm) && int.TryParse(vm, out var m):
                    multiPv = m; i++;
                    break;
                case "pv":
                    for (var j = i + 1; j < tokens.Count && IsMoveToken(tokens[j]); j++)
                        pv.Add(tokens[j]);
                    i = tokens.Count; // pv runs to end of line
                    break;
            }
        }

        return new UciInfo(depth, selDepth, score, nodes, nps, timeMs, pv, multiPv);
    }

    public static (string Move, string? Ponder)? ParseBestMove(string line)
    {
        // bestmove e2e4 ponder e7e5   |   bestmove e2e4   |   bestmove (none)
        var tokens = Tokenize(line);
        if (tokens.Count < 2 || tokens[0] != "bestmove")
            return null;
        string? ponder = null;
        var ponderIdx = tokens.IndexOf("ponder");
        if (ponderIdx >= 0 && ponderIdx + 1 < tokens.Count)
            ponder = tokens[ponderIdx + 1];
        return (tokens[1], ponder);
    }

    static UciScore? ParseScore(List<string> tokens, ref int i)
    {
        // i points at "score"; consumes through the optional bound token.
        var kind = tokens[i + 1];
        if (!int.TryParse(tokens[i + 2], out var value))
            return null;
        string? bound = null;
        if (i + 3 < tokens.Count && (tokens[i + 3] == "upperbound" || tokens[i + 3] == "lowerbound"))
        {
            bound = tokens[i + 3];
            i++;
        }
        i += 2;
        return kind switch
        {
            "cp" => new UciScore(false, value, bound),
            "mate" => new UciScore(true, value, bound),
            _ => null,
        };
    }

    static string ReadValue(List<string> tokens, ref int i)
    {
        // Value runs until the next known keyword or end of line.
        var start = i + 1;
        var end = start;
        while (end < tokens.Count && !IsKeyword(tokens[end]))
            end++;
        i = end - 1;
        return string.Join(' ', tokens.GetRange(start, end - start));
    }

    static bool IsKeyword(string t) =>
        t is "default" or "min" or "max" or "var" or "type";

    static bool IsMoveToken(string t)
    {
        // UCI moves: e2e4, e7e8q, e1g1. Anything else ends the pv.
        if (t.Length is < 4 or > 5)
            return false;
        return t[0] is >= 'a' and <= 'h' && t[2] is >= 'a' and <= 'h';
    }

    static bool Next(List<string> tokens, int i, out string value)
    {
        value = string.Empty;
        if (i + 1 >= tokens.Count)
            return false;
        value = tokens[i + 1];
        return true;
    }

    static List<string> Tokenize(string line) =>
        line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
}
