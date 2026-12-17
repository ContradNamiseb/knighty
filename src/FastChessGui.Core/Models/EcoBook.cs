namespace FastChessGui.Models;

public sealed record EcoOpening(string Eco, string Name, int MatchedPlies)
{
    public string Label => $"{Eco} · {Name}";
}

public sealed record EcoEntry(string Eco, string Name, IReadOnlyList<string> Moves)
{
    public string Label => $"{Eco} · {Name}";
}

// Lightweight embedded ECO opening classifier (longest UCI-prefix match from
// the standard starting position). Zero move generation, zero per-move allocs.
public static class EcoBook
{
    public const string StartPosPrefix = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w";

    sealed class TrieNode
    {
        public readonly Dictionary<string, TrieNode> Next = new(StringComparer.Ordinal);
        public string? Eco;
        public string? Name;
    }

    static readonly Lazy<TrieNode> Root = new(BuildTrie);
    static readonly Lazy<IReadOnlyList<EcoEntry>> CatalogLazy = new(BuildCatalog);

    public static IReadOnlyList<EcoEntry> Catalog => CatalogLazy.Value;

    public static IReadOnlyList<EcoEntry> Search(string? query)
    {
        var all = Catalog;
        if (string.IsNullOrWhiteSpace(query))
            return all;
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var results = new List<EcoEntry>();
        foreach (var e in all)
        {
            var matched = true;
            foreach (var term in terms)
            {
                if (!e.Eco.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !e.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    matched = false;
                    break;
                }
            }
            if (matched)
                results.Add(e);
        }
        return results;
    }

    static IReadOnlyList<EcoEntry> BuildCatalog()
    {
        var list = new List<EcoEntry>(Entries.Length);
        foreach (var (eco, name, line) in Entries)
            list.Add(new EcoEntry(eco, name, line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        return list;
    }

    public static EcoOpening? Match(string? startFen, IReadOnlyList<string> uciMoves, int? upToPly = null)
    {
        if (uciMoves.Count == 0)
            return null;
        if (!string.IsNullOrWhiteSpace(startFen) &&
            !startFen.StartsWith(StartPosPrefix, StringComparison.Ordinal))
            return null;

        var limit = upToPly.HasValue ? Math.Clamp(upToPly.Value, 0, uciMoves.Count) : uciMoves.Count;
        var node = Root.Value;
        EcoOpening? best = null;
        for (var i = 0; i < limit; i++)
        {
            if (!node.Next.TryGetValue(uciMoves[i], out var next))
                break;
            node = next;
            if (node.Eco is not null && node.Name is not null)
                best = new EcoOpening(node.Eco, node.Name, i + 1);
        }
        return best;
    }

    static TrieNode BuildTrie()
    {
        var root = new TrieNode();
        foreach (var (eco, name, line) in Entries)
        {
            var cur = root;
            foreach (var mv in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!cur.Next.TryGetValue(mv, out var child))
                {
                    child = new TrieNode();
                    cur.Next[mv] = child;
                }
                cur = child;
            }
            cur.Eco = eco;
            cur.Name = name;
        }
        return root;
    }

    // Curated A00-E99 ECO opening repertoire (standard UCI moves from startpos).
    static readonly (string Eco, string Name, string Moves)[] Entries =
    {
        // A00-A39: Flank openings
        ("A00", "Sokolsky Opening", "b2b4"),
        ("A00", "Saragossa Opening", "c2c3"),
        ("A00", "Van't Kruijs Opening", "e2e3"),
        ("A00", "Grob Opening", "g2g4"),
        ("A00", "Hungarian Opening", "g2g3"),
        ("A00", "Dunst Opening", "b1c3"),
        ("A01", "Nimzo-Larsen Attack", "b2b3"),
        ("A02", "Bird Opening", "f2f4"),
        ("A03", "Bird Opening: Dutch Variation", "f2f4 d7d5"),
        ("A04", "Reti Opening", "g1f3"),
        ("A05", "Reti Opening: King's Indian Attack", "g1f3 g8f6"),
        ("A06", "Reti Opening", "g1f3 d7d5"),
        ("A07", "King's Indian Attack", "g1f3 d7d5 g2g3"),
        ("A09", "Reti Opening: Advance Variation", "g1f3 d7d5 c2c4"),
        ("A10", "English Opening", "c2c4"),
        ("A13", "English Opening: Agincourt Defense", "c2c4 e7e6"),
        ("A15", "English Opening: Anglo-Indian", "c2c4 g8f6"),
        ("A16", "English Opening: Anglo-Indian", "c2c4 g8f6 b1c3"),
        ("A20", "English Opening: Reversed Sicilian", "c2c4 e7e5"),
        ("A21", "English Opening: Reversed Sicilian", "c2c4 e7e5 b1c3"),
        ("A22", "English Opening: Two Knights", "c2c4 e7e5 b1c3 g8f6"),
        ("A25", "English Opening: Sicilian Reversed", "c2c4 e7e5 b1c3 b8c6"),
        ("A28", "English Opening: Four Knights", "c2c4 e7e5 b1c3 g8f6 g1f3 b8c6"),
        ("A30", "English Opening: Symmetrical", "c2c4 c7c5"),
        ("A34", "English Opening: Symmetrical", "c2c4 c7c5 b1c3"),
        ("A35", "English Opening: Symmetrical Four Knights", "c2c4 c7c5 b1c3 b8c6 g1f3 g8f6"),

        // A40-A99: 1.d4 sidelines, Benoni, Dutch
        ("A40", "Queen's Pawn Game", "d2d4"),
        ("A40", "Englund Gambit", "d2d4 e7e5"),
        ("A40", "Horwitz Defense", "d2d4 e7e6"),
        ("A41", "Queen's Pawn: Old Indian", "d2d4 d7d6"),
        ("A42", "Modern Defense: Averbakh", "d2d4 g7g6 c2c4 f8g7 b1c3 d7d6 e2e4"),
        ("A43", "Old Benoni", "d2d4 c7c5"),
        ("A45", "Trompowsky Attack", "d2d4 g8f6 c1g5"),
        ("A46", "Queen's Pawn: Torre / London", "d2d4 g8f6 g1f3"),
        ("A48", "London System", "d2d4 g8f6 g1f3 g7g6 c1f4"),
        ("A50", "Indian Defense", "d2d4 g8f6 c2c4"),
        ("A51", "Budapest Gambit", "d2d4 g8f6 c2c4 e7e5"),
        ("A53", "Old Indian Defense", "d2d4 g8f6 c2c4 d7d6"),
        ("A56", "Benoni Defense", "d2d4 g8f6 c2c4 c7c5"),
        ("A57", "Benko Gambit", "d2d4 g8f6 c2c4 c7c5 d4d5 b7b5"),
        ("A60", "Benoni Defense: Modern", "d2d4 g8f6 c2c4 c7c5 d4d5 e7e6"),
        ("A65", "Benoni: Modern Main Line", "d2d4 g8f6 c2c4 c7c5 d4d5 e7e6 b1c3 e6d5 c4d5 d7d6 e2e4"),
        ("A80", "Dutch Defense", "d2d4 f7f5"),
        ("A81", "Dutch Defense", "d2d4 f7f5 g2g3"),
        ("A85", "Dutch Defense: Classical", "d2d4 f7f5 c2c4 g8f6 b1c3"),
        ("A87", "Dutch Defense: Leningrad", "d2d4 f7f5 c2c4 g8f6 g2g3 g7g6 f1g2 f8g7 g1f3"),
        ("A90", "Dutch Defense: Stonewall", "d2d4 f7f5 c2c4 g8f6 g2g3 e7e6 f1g2 d7d5"),

        // B00-B99: Semi-open 1.e4 defenses (Scandinavian, Alekhine, Pirc, Caro-Kann, Sicilian)
        ("B00", "King's Pawn Game", "e2e4"),
        ("B00", "Owen's Defense", "e2e4 b7b6"),
        ("B00", "Nimzowitsch Defense", "e2e4 b8c6"),
        ("B01", "Scandinavian Defense", "e2e4 d7d5"),
        ("B01", "Scandinavian Defense: Main Line", "e2e4 d7d5 e4d5 d8d5 b1c3"),
        ("B02", "Alekhine's Defense", "e2e4 g8f6"),
        ("B03", "Alekhine's Defense: Four Pawns", "e2e4 g8f6 e4e5 f6d5 d2d4 d7d6 c2c4 d5b6 f2f4"),
        ("B04", "Alekhine's Defense: Modern", "e2e4 g8f6 e4e5 f6d5 d2d4 d7d6 g1f3"),
        ("B06", "Modern Defense", "e2e4 g7g6"),
        ("B07", "Pirc Defense", "e2e4 d7d6 d2d4 g8f6 b1c3"),
        ("B08", "Pirc Defense: Classical", "e2e4 d7d6 d2d4 g8f6 b1c3 g7g6 g1f3"),
        ("B09", "Pirc Defense: Austrian Attack", "e2e4 d7d6 d2d4 g8f6 b1c3 g7g6 f2f4"),
        ("B10", "Caro-Kann Defense", "e2e4 c7c6"),
        ("B12", "Caro-Kann Defense", "e2e4 c7c6 d2d4 d7d5"),
        ("B12", "Caro-Kann: Advance Variation", "e2e4 c7c6 d2d4 d7d5 e4e5"),
        ("B13", "Caro-Kann: Exchange Variation", "e2e4 c7c6 d2d4 d7d5 e4d5 c6d5"),
        ("B14", "Caro-Kann: Panov-Botvinnik Attack", "e2e4 c7c6 d2d4 d7d5 e4d5 c6d5 c2c4"),
        ("B15", "Caro-Kann Defense: Main Line", "e2e4 c7c6 d2d4 d7d5 b1c3"),
        ("B17", "Caro-Kann: Karpov Variation", "e2e4 c7c6 d2d4 d7d5 b1c3 d5e4 c3e4 b8d7"),
        ("B18", "Caro-Kann: Classical Variation", "e2e4 c7c6 d2d4 d7d5 b1c3 d5e4 c3e4 c8f5"),
        ("B20", "Sicilian Defense", "e2e4 c7c5"),
        ("B21", "Sicilian: Smith-Morra Gambit", "e2e4 c7c5 d2d4 c5d4 c2c3"),
        ("B22", "Sicilian: Alapin Variation", "e2e4 c7c5 c2c3"),
        ("B23", "Sicilian: Closed", "e2e4 c7c5 b1c3"),
        ("B27", "Sicilian Defense", "e2e4 c7c5 g1f3"),
        ("B28", "Sicilian: O'Kelly Variation", "e2e4 c7c5 g1f3 a7a6"),
        ("B30", "Sicilian: Rossolimo / Old Sicilian", "e2e4 c7c5 g1f3 b8c6"),
        ("B30", "Sicilian: Rossolimo Attack", "e2e4 c7c5 g1f3 b8c6 f1b5"),
        ("B32", "Sicilian: Open", "e2e4 c7c5 g1f3 b8c6 d2d4 c5d4 f3d4"),
        ("B33", "Sicilian: Sveshnikov Variation", "e2e4 c7c5 g1f3 b8c6 d2d4 c5d4 f3d4 g8f6 b1c3 e7e5"),
        ("B34", "Sicilian: Accelerated Dragon", "e2e4 c7c5 g1f3 b8c6 d2d4 c5d4 f3d4 g7g6"),
        ("B40", "Sicilian Defense", "e2e4 c7c5 g1f3 e7e6"),
        ("B41", "Sicilian: Kan Variation", "e2e4 c7c5 g1f3 e7e6 d2d4 c5d4 f3d4 a7a6"),
        ("B44", "Sicilian: Taimanov Variation", "e2e4 c7c5 g1f3 e7e6 d2d4 c5d4 f3d4 b8c6"),
        ("B50", "Sicilian Defense", "e2e4 c7c5 g1f3 d7d6"),
        ("B51", "Sicilian: Moscow Variation", "e2e4 c7c5 g1f3 d7d6 f1b5"),
        ("B54", "Sicilian: Open", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4"),
        ("B56", "Sicilian: Classical", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3"),
        ("B60", "Sicilian: Richter-Rauzer", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 b8c6 c1g5"),
        ("B70", "Sicilian: Dragon Variation", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 g7g6"),
        ("B76", "Sicilian: Dragon Yugoslav Attack", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 g7g6 c1e3 f8g7 f2f3"),
        ("B80", "Sicilian: Scheveningen", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 e7e6"),
        ("B90", "Sicilian: Najdorf Variation", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 a7a6"),
        ("B92", "Sicilian: Najdorf Opocensky", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 a7a6 f1e2"),
        ("B96", "Sicilian: Najdorf 6.Bg5", "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 a7a6 c1g5"),

        // C00-C99: French Defense & Open Games (1.e4 e5)
        ("C00", "French Defense", "e2e4 e7e6"),
        ("C00", "French Defense", "e2e4 e7e6 d2d4 d7d5"),
        ("C01", "French: Exchange Variation", "e2e4 e7e6 d2d4 d7d5 e4d5 e6d5"),
        ("C02", "French: Advance Variation", "e2e4 e7e6 d2d4 d7d5 e4e5"),
        ("C03", "French: Tarrasch Variation", "e2e4 e7e6 d2d4 d7d5 b1d2"),
        ("C10", "French: Paulsen / Rubinstein", "e2e4 e7e6 d2d4 d7d5 b1c3"),
        ("C11", "French: Classical Variation", "e2e4 e7e6 d2d4 d7d5 b1c3 g8f6"),
        ("C15", "French: Winawer Variation", "e2e4 e7e6 d2d4 d7d5 b1c3 f8b4"),
        ("C20", "King's Pawn Game", "e2e4 e7e5"),
        ("C21", "Center Game", "e2e4 e7e5 d2d4 e5d4"),
        ("C23", "Bishop's Opening", "e2e4 e7e5 f1c4"),
        ("C25", "Vienna Game", "e2e4 e7e5 b1c3"),
        ("C26", "Vienna Game: Falkbeer", "e2e4 e7e5 b1c3 g8f6"),
        ("C30", "King's Gambit", "e2e4 e7e5 f2f4"),
        ("C33", "King's Gambit Accepted", "e2e4 e7e5 f2f4 e5f4"),
        ("C40", "King's Knight Opening", "e2e4 e7e5 g1f3"),
        ("C41", "Philidor Defense", "e2e4 e7e5 g1f3 d7d6"),
        ("C42", "Petrov's Defense", "e2e4 e7e5 g1f3 g8f6"),
        ("C44", "King's Pawn Game", "e2e4 e7e5 g1f3 b8c6"),
        ("C44", "Ponziani Opening", "e2e4 e7e5 g1f3 b8c6 c2c3"),
        ("C45", "Scotch Game", "e2e4 e7e5 g1f3 b8c6 d2d4 e5d4 f3d4"),
        ("C46", "Three Knights Opening", "e2e4 e7e5 g1f3 b8c6 b1c3"),
        ("C47", "Four Knights Game", "e2e4 e7e5 g1f3 b8c6 b1c3 g8f6"),
        ("C48", "Four Knights: Spanish", "e2e4 e7e5 g1f3 b8c6 b1c3 g8f6 f1b5"),
        ("C50", "Italian Game", "e2e4 e7e5 g1f3 b8c6 f1c4"),
        ("C50", "Giuoco Piano", "e2e4 e7e5 g1f3 b8c6 f1c4 f8c5"),
        ("C51", "Evans Gambit", "e2e4 e7e5 g1f3 b8c6 f1c4 f8c5 b2b4"),
        ("C53", "Giuoco Piano: Classical", "e2e4 e7e5 g1f3 b8c6 f1c4 f8c5 c2c3"),
        ("C55", "Two Knights Defense", "e2e4 e7e5 g1f3 b8c6 f1c4 g8f6"),
        ("C57", "Two Knights: Fried Liver / Ng5", "e2e4 e7e5 g1f3 b8c6 f1c4 g8f6 f3g5"),
        ("C60", "Ruy Lopez", "e2e4 e7e5 g1f3 b8c6 f1b5"),
        ("C65", "Ruy Lopez: Berlin Defense", "e2e4 e7e5 g1f3 b8c6 f1b5 g8f6"),
        ("C67", "Ruy Lopez: Berlin Endgame", "e2e4 e7e5 g1f3 b8c6 f1b5 g8f6 e1g1 f6e4"),
        ("C68", "Ruy Lopez: Exchange Variation", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5c6"),
        ("C70", "Ruy Lopez: Morphy Defense", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6"),
        ("C78", "Ruy Lopez: Morphy Defense", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5a4 g8f6 e1g1"),
        ("C80", "Ruy Lopez: Open Defense", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5a4 g8f6 e1g1 f6e4"),
        ("C84", "Ruy Lopez: Closed", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5a4 g8f6 e1g1 f8e7"),
        ("C88", "Ruy Lopez: Closed", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5a4 g8f6 e1g1 f8e7 f1e1 b7b5 a4b3"),
        ("C89", "Ruy Lopez: Marshall Attack", "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5a4 g8f6 e1g1 f8e7 f1e1 b7b5 a4b3 e8g8 c2c3 d7d5"),

        // D00-D99: Closed Games (1.d4 d5) & Grunfeld
        ("D00", "Queen's Pawn Game", "d2d4 d7d5"),
        ("D00", "Blackmar-Diemer Gambit", "d2d4 d7d5 e2e4"),
        ("D00", "London System", "d2d4 d7d5 c1f4"),
        ("D02", "London System", "d2d4 d7d5 g1f3 g8f6 c1f4"),
        ("D02", "Queen's Pawn Game", "d2d4 d7d5 g1f3"),
        ("D04", "Colle System", "d2d4 d7d5 g1f3 g8f6 e2e3"),
        ("D06", "Queen's Gambit", "d2d4 d7d5 c2c4"),
        ("D07", "Chigorin Defense", "d2d4 d7d5 c2c4 b8c6"),
        ("D08", "Albin Countergambit", "d2d4 d7d5 c2c4 e7e5"),
        ("D10", "Slav Defense", "d2d4 d7d5 c2c4 c7c6"),
        ("D11", "Slav Defense: Modern", "d2d4 d7d5 c2c4 c7c6 g1f3"),
        ("D12", "Slav Defense: Quiet", "d2d4 d7d5 c2c4 c7c6 g1f3 g8f6 e2e3"),
        ("D13", "Slav Defense: Exchange", "d2d4 d7d5 c2c4 c7c6 c4d5 c6d5"),
        ("D15", "Slav Defense: Main Line", "d2d4 d7d5 c2c4 c7c6 g1f3 g8f6 b1c3"),
        ("D20", "Queen's Gambit Accepted", "d2d4 d7d5 c2c4 d5c4"),
        ("D25", "Queen's Gambit Accepted", "d2d4 d7d5 c2c4 d5c4 g1f3 g8f6 e2e3"),
        ("D30", "Queen's Gambit Declined", "d2d4 d7d5 c2c4 e7e6"),
        ("D31", "Queen's Gambit Declined", "d2d4 d7d5 c2c4 e7e6 b1c3"),
        ("D32", "Tarrasch Defense", "d2d4 d7d5 c2c4 e7e6 b1c3 c7c5"),
        ("D35", "Queen's Gambit Declined: Exchange", "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6 c4d5 e6d5"),
        ("D37", "Queen's Gambit Declined", "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6 g1f3"),
        ("D38", "Ragozin Defense", "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6 g1f3 f8b4"),
        ("D43", "Semi-Slav Defense", "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6 g1f3 c7c6"),
        ("D45", "Semi-Slav Defense: Main Line", "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6 g1f3 c7c6 e2e3"),
        ("D50", "Queen's Gambit Declined: 4.Bg5", "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6 c1g5"),
        ("D70", "Neo-Grunfeld Defense", "d2d4 g8f6 c2c4 g7g6 g2g3 d7d5"),
        ("D80", "Grunfeld Defense", "d2d4 g8f6 c2c4 g7g6 b1c3 d7d5"),
        ("D85", "Grunfeld Defense: Exchange", "d2d4 g8f6 c2c4 g7g6 b1c3 d7d5 c4d5 f6d5 e2e4"),
        ("D90", "Grunfeld Defense: Three Knights", "d2d4 g8f6 c2c4 g7g6 b1c3 d7d5 g1f3"),

        // E00-E99: Indian Defenses (Catalan, Nimzo, Queen's Indian, King's Indian)
        ("E00", "Catalan / Indian Game", "d2d4 g8f6 c2c4 e7e6"),
        ("E01", "Catalan Opening", "d2d4 g8f6 c2c4 e7e6 g2g3 d7d5"),
        ("E04", "Catalan Opening: Open", "d2d4 g8f6 c2c4 e7e6 g2g3 d7d5 f1g2 d5c4"),
        ("E06", "Catalan Opening: Closed", "d2d4 g8f6 c2c4 e7e6 g2g3 d7d5 f1g2 f8e7 g1f3"),
        ("E10", "Blumenfeld / Anti-Nimzo", "d2d4 g8f6 c2c4 e7e6 g1f3"),
        ("E11", "Bogo-Indian Defense", "d2d4 g8f6 c2c4 e7e6 g1f3 f8b4"),
        ("E12", "Queen's Indian Defense", "d2d4 g8f6 c2c4 e7e6 g1f3 b7b6"),
        ("E15", "Queen's Indian: 4.g3", "d2d4 g8f6 c2c4 e7e6 g1f3 b7b6 g2g3"),
        ("E20", "Nimzo-Indian Defense", "d2d4 g8f6 c2c4 e7e6 b1c3 f8b4"),
        ("E21", "Nimzo-Indian: Three Knights", "d2d4 g8f6 c2c4 e7e6 b1c3 f8b4 g1f3"),
        ("E24", "Nimzo-Indian: Samisch", "d2d4 g8f6 c2c4 e7e6 b1c3 f8b4 a2a3"),
        ("E32", "Nimzo-Indian: Classical", "d2d4 g8f6 c2c4 e7e6 b1c3 f8b4 d1c2"),
        ("E40", "Nimzo-Indian: Rubinstein", "d2d4 g8f6 c2c4 e7e6 b1c3 f8b4 e2e3"),
        ("E60", "King's Indian Defense", "d2d4 g8f6 c2c4 g7g6"),
        ("E61", "King's Indian Defense", "d2d4 g8f6 c2c4 g7g6 b1c3"),
        ("E62", "King's Indian: Fianchetto", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 g1f3 e8g8 g2g3"),
        ("E70", "King's Indian Defense", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 e2e4"),
        ("E73", "King's Indian: Averbakh", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 e2e4 d7d6 f1e2 e8g8 c1g5"),
        ("E76", "King's Indian: Four Pawns Attack", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 e2e4 d7d6 f2f4"),
        ("E80", "King's Indian: Samisch", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 e2e4 d7d6 f2f3"),
        ("E90", "King's Indian: Classical", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 e2e4 d7d6 g1f3"),
        ("E97", "King's Indian: Mar del Plata", "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7 e2e4 d7d6 g1f3 e8g8 f1e2 e7e5 e1g1 b8c6"),
    };
}
