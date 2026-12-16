using System.Text.RegularExpressions;

namespace FastChessGui.Models;

public sealed record PgnGame(
    int Index,
    string Event,
    string Round,
    string White,
    string Black,
    string Result,
    string RawPgn);

// Splits a (possibly multi-game) PGN file into lightweight header/body games
// without any move generation. Each RawPgn is a complete stand-alone game that
// can be passed straight to FastChessSession.ImportPgnAsync.
public static class PgnSplitter
{
    static readonly Regex TagRegex = new(@"^\[([A-Za-z0-9_]+)\s+""((?:[^""\\]|\\.)*)""\]\s*$", RegexOptions.Compiled);
    static readonly Regex BraceComment = new(@"\{[^}]*\}", RegexOptions.Singleline | RegexOptions.Compiled);
    static readonly Regex LineComment = new(@";[^\n]*", RegexOptions.Compiled);

    public static IReadOnlyList<PgnGame> Split(string? pgn)
    {
        if (string.IsNullOrWhiteSpace(pgn))
            return Array.Empty<PgnGame>();
        var normalized = pgn.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var games = new List<PgnGame>();
        var current = new List<string>();
        var inBody = false;
        var hasTag = false;

        void Flush()
        {
            var game = BuildGame(current, games.Count + 1);
            if (game is not null)
                games.Add(game);
            current.Clear();
            inBody = false;
            hasTag = false;
        }

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            var isTag = TagRegex.IsMatch(line.TrimEnd());
            if (isTag)
            {
                if (inBody)
                    Flush();
                hasTag = true;
                current.Add(line.TrimEnd());
                continue;
            }
            if (hasTag && !inBody && trimmed.Length > 0)
                inBody = true;
            // Ignore leading garbage/blank lines before the first tag.
            if (hasTag || current.Count > 0)
                current.Add(line);
        }
        if (current.Count > 0)
            Flush();
        return games;
    }

    static PgnGame? BuildGame(List<string> lines, int index)
    {
        var start = 0;
        while (start < lines.Count && lines[start].Trim().Length == 0)
            start++;
        var end = lines.Count - 1;
        while (end >= start && lines[end].Trim().Length == 0)
            end--;
        if (end < start)
            return null;

        var rawLines = lines.GetRange(start, end - start + 1);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bodyLines = new List<string>();
        foreach (var line in rawLines)
        {
            var m = TagRegex.Match(line.TrimEnd());
            if (m.Success)
                headers[m.Groups[1].Value] = Unescape(m.Groups[2].Value);
            else
                bodyLines.Add(line);
        }
        if (headers.Count == 0)
            return null;

        string H(string key) => headers.TryGetValue(key, out var v) ? v : string.Empty;
        var result = headers.TryGetValue("Result", out var r) && IsResult(r)
            ? r
            : DetectResult(string.Join('\n', bodyLines));
        var raw = string.Join("\n", rawLines);
        return new PgnGame(index, H("Event"), H("Round"), H("White"), H("Black"), result, raw);
    }

    static string DetectResult(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "*";
        var cleaned = BraceComment.Replace(body, " ");
        cleaned = LineComment.Replace(cleaned, " ");
        var tokens = cleaned.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length > 0 && IsResult(tokens[^1]) ? tokens[^1] : "*";
    }

    static bool IsResult(string s) => s is "1-0" or "0-1" or "1/2-1/2" or "*";

    static string Unescape(string value)
    {
        if (!value.Contains('\\'))
            return value;
        var sb = new System.Text.StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length && (value[i + 1] == '"' || value[i + 1] == '\\'))
            {
                sb.Append(value[i + 1]);
                i++;
            }
            else
            {
                sb.Append(value[i]);
            }
        }
        return sb.ToString();
    }
}
