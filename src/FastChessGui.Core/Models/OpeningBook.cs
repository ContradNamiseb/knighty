using System.Text.RegularExpressions;

namespace FastChessGui.Models;

public sealed record OpeningBookEntry(
    int Index,
    string Label,
    string? Fen = null,
    string? RawPgn = null,
    IReadOnlyList<string>? UciMoves = null);

/// <summary>
/// Lightweight opening book loader for EPD and PGN books plus the embedded
/// ECO named-opening catalog. Pure and independent of chess move generation:
/// EPD positions pass their normalized FEN to fastchess --gui, PGN lines pass
/// RawPgn to import_pgn, and ECO entries pass their UCI move list to set_position.
/// </summary>
public sealed class OpeningBook
{
    static readonly Regex EpdQuotedOpcode = new(@"\b(?:id|c0)\s+""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex PgnHeaderRegex = new(@"^\[([A-Za-z0-9_]+)\s+""((?:[^""\\]|\\.)*)""\]\s*$", RegexOptions.Compiled);

    public string Name { get; }
    public string? SourcePath { get; }
    public IReadOnlyList<OpeningBookEntry> Entries { get; }

    public OpeningBook(string name, IReadOnlyList<OpeningBookEntry> entries, string? sourcePath = null)
    {
        Name = name;
        Entries = entries;
        SourcePath = sourcePath;
    }

    public static OpeningBook FromEco()
    {
        var catalog = EcoBook.Catalog;
        var entries = new List<OpeningBookEntry>(catalog.Count);
        for (var i = 0; i < catalog.Count; i++)
        {
            var e = catalog[i];
            entries.Add(new OpeningBookEntry(i + 1, e.Label, UciMoves: e.Moves));
        }
        return new OpeningBook("Built-in ECO Openings", entries);
    }

    public static OpeningBook LoadFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new FileNotFoundException("Opening book file not found.", path);
        var text = File.ReadAllText(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var fileName = Path.GetFileName(path);
        return ext == ".pgn"
            ? ParsePgn(text, fileName, path)
            : ParseEpd(text, fileName, path);
    }

    public static OpeningBook ParseEpd(string? text, string name = "EPD Book", string? sourcePath = null)
    {
        var entries = new List<OpeningBookEntry>();
        if (string.IsNullOrWhiteSpace(text))
            return new OpeningBook(name, entries, sourcePath);

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var idx = 0;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
                continue;
            var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 4)
                continue;
            // Basic sanity check on piece placement (8 ranks separated by '/') and side to move.
            if (tokens[0].Count(c => c == '/') != 7)
                continue;
            if (tokens[1] is not ("w" or "b"))
                continue;

            string fen;
            if (tokens.Length >= 6 &&
                int.TryParse(tokens[4], out _) &&
                int.TryParse(tokens[5], out _))
            {
                fen = $"{tokens[0]} {tokens[1]} {tokens[2]} {tokens[3]} {tokens[4]} {tokens[5]}";
            }
            else
            {
                fen = $"{tokens[0]} {tokens[1]} {tokens[2]} {tokens[3]} 0 1";
            }

            idx++;
            var m = EpdQuotedOpcode.Match(line);
            var label = m.Success && !string.IsNullOrWhiteSpace(m.Groups[1].Value)
                ? $"#{idx} · {m.Groups[1].Value.Trim()}"
                : $"#{idx} · {tokens[0]} ({(tokens[1] == "w" ? "White" : "Black")})";
            entries.Add(new OpeningBookEntry(idx, label, Fen: fen));
        }

        return new OpeningBook(name, entries, sourcePath);
    }

    public static OpeningBook ParsePgn(string? text, string name = "PGN Book", string? sourcePath = null)
    {
        var entries = new List<OpeningBookEntry>();
        if (string.IsNullOrWhiteSpace(text))
            return new OpeningBook(name, entries, sourcePath);

        var games = PgnSplitter.Split(text);
        if (games.Count > 0)
        {
            for (var i = 0; i < games.Count; i++)
            {
                var g = games[i];
                var label = BuildPgnEntryLabel(i + 1, g);
                entries.Add(new OpeningBookEntry(i + 1, label, RawPgn: g.RawPgn));
            }
            return new OpeningBook(name, entries, sourcePath);
        }

        // Fallback: headerless one-opening-per-line PGN move list (e.g. "1. e4 c5 2. Nf3 d6 *")
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var idx = 0;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
                continue;
            idx++;
            var pgn = $"[Event \"Book #{idx}\"]\n[Result \"*\"]\n\n{line}";
            var preview = line.Length > 48 ? line[..48].TrimEnd() + "…" : line;
            entries.Add(new OpeningBookEntry(idx, $"#{idx} · {preview}", RawPgn: pgn));
        }

        return new OpeningBook(name, entries, sourcePath);
    }

    public IReadOnlyList<OpeningBookEntry> Search(string? query, int maxResults = int.MaxValue)
    {
        if (string.IsNullOrWhiteSpace(query))
            return maxResults < Entries.Count ? Entries.Take(maxResults).ToList() : Entries;

        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var results = new List<OpeningBookEntry>();
        foreach (var e in Entries)
        {
            var ok = true;
            foreach (var term in terms)
            {
                if (!e.Label.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    ok = false;
                    break;
                }
            }
            if (ok)
            {
                results.Add(e);
                if (results.Count >= maxResults)
                    break;
            }
        }
        return results;
    }

    public OpeningBookEntry? PickRandom(Random? rng = null)
    {
        if (Entries.Count == 0)
            return null;
        return Entries[(rng ?? Random.Shared).Next(Entries.Count)];
    }

    static string BuildPgnEntryLabel(int index, PgnGame game)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in game.RawPgn.Split('\n'))
        {
            var m = PgnHeaderRegex.Match(line.TrimEnd());
            if (m.Success)
                headers[m.Groups[1].Value] = m.Groups[2].Value;
        }
        headers.TryGetValue("ECO", out var eco);
        headers.TryGetValue("Opening", out var opening);
        headers.TryGetValue("Variation", out var variation);

        if (!string.IsNullOrWhiteSpace(opening))
        {
            var full = string.IsNullOrWhiteSpace(variation) ? opening : $"{opening}: {variation}";
            return string.IsNullOrWhiteSpace(eco) ? $"#{index} · {full}" : $"#{index} · {eco} · {full}";
        }
        if (!string.IsNullOrWhiteSpace(eco))
            return $"#{index} · {eco}" + (string.IsNullOrWhiteSpace(game.Event) ? string.Empty : $" · {game.Event}");
        if (!string.IsNullOrWhiteSpace(game.Event) && game.Event != "?")
            return $"#{index} · {game.Event}";
        if (!string.IsNullOrWhiteSpace(game.White) && !string.IsNullOrWhiteSpace(game.Black))
            return $"#{index} · {game.White} vs {game.Black}";
        return $"#{index} · PGN line {index}";
    }
}
