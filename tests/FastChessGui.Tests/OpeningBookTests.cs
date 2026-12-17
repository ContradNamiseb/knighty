using FastChessGui.Models;

namespace FastChessGui.Tests;

public class OpeningBookTests
{
    [Fact]
    public void EcoBook_Search_FindsOpeningsByNameOrCode()
    {
        var sicilians = EcoBook.Search("sicilian najdorf");
        Assert.NotEmpty(sicilians);
        Assert.All(sicilians, e =>
        {
            Assert.Contains("Sicilian", e.Name, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Najdorf", e.Name, StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(e.Moves);
        });

        var byCode = EcoBook.Search("C65");
        Assert.Contains(byCode, e => e.Eco == "C65" && e.Name.Contains("Berlin", StringComparison.OrdinalIgnoreCase));

        var all = EcoBook.Search(null);
        Assert.True(all.Count > 100);
    }

    [Fact]
    public void OpeningBook_FromEco_WrapsCatalogAndPicksRandom()
    {
        var book = OpeningBook.FromEco();
        Assert.Equal(EcoBook.Catalog.Count, book.Entries.Count);
        var filtered = book.Search("London");
        Assert.NotEmpty(filtered);
        Assert.All(filtered, e => Assert.NotNull(e.UciMoves));
        var rnd = book.PickRandom(new Random(42));
        Assert.NotNull(rnd);
    }

    [Fact]
    public void OpeningBook_ParseEpd_NormalizesFenAndExtractsLabels()
    {
        var epd = """
            # comment line
            rnbqkbnr/pp1ppppp/8/2p5/4P3/8/PPPP1PPP/RNBQKBNR w KQkq c6 id "Sicilian Defense";
            rnbqkbnr/ppp1pppp/8/3p4/2PP4/8/PP2PPPP/RNBQKBNR b KQkq - 0 2 c0 "Queen's Gambit";
            rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq -
            invalid line without fen
            """;

        var book = OpeningBook.ParseEpd(epd, "sample.epd");
        Assert.Equal(3, book.Entries.Count);
        Assert.Contains("Sicilian Defense", book.Entries[0].Label);
        Assert.Equal("rnbqkbnr/pp1ppppp/8/2p5/4P3/8/PPPP1PPP/RNBQKBNR w KQkq c6 0 1", book.Entries[0].Fen);
        Assert.Contains("Queen's Gambit", book.Entries[1].Label);
        Assert.Equal("rnbqkbnr/ppp1pppp/8/3p4/2PP4/8/PP2PPPP/RNBQKBNR b KQkq - 0 2", book.Entries[1].Fen);
        Assert.Equal("rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 0 1", book.Entries[2].Fen);

        var matches = book.Search("Sicilian");
        Assert.Single(matches);
    }

    [Fact]
    public void OpeningBook_ParsePgn_HandlesTaggedAndHeaderlessBooks()
    {
        var pgn = """
            [Event "Book"]
            [ECO "C50"]
            [Opening "Italian Game"]
            [Result "*"]

            1. e4 e5 2. Nf3 Nc6 3. Bc4 Bc5 *

            [Event "Book"]
            [ECO "D30"]
            [Opening "Queen's Gambit Declined"]
            [Variation "Orthodox"]
            [Result "*"]

            1. d4 d5 2. c4 e6 *
            """;

        var book = OpeningBook.ParsePgn(pgn, "openings.pgn");
        Assert.Equal(2, book.Entries.Count);
        Assert.Contains("C50 · Italian Game", book.Entries[0].Label);
        Assert.Contains("D30 · Queen's Gambit Declined: Orthodox", book.Entries[1].Label);
        Assert.NotNull(book.Entries[0].RawPgn);
        Assert.Single(book.Search("Italian"));

        var bare = OpeningBook.ParsePgn("1. e4 c5 2. Nf3 d6 *\n1. d4 Nf6 2. c4 g6 *\n", "bare.pgn");
        Assert.Equal(2, bare.Entries.Count);
        Assert.All(bare.Entries, e => Assert.Contains("[Event", e.RawPgn));
    }

    [Fact]
    public void OpeningBook_LoadFile_ReadsEpdFromDisk()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"fastchess-book-{Guid.NewGuid():N}.epd");
        try
        {
            File.WriteAllText(tmp, "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - id \"King's Pawn\";\n");
            var book = OpeningBook.LoadFile(tmp);
            Assert.Single(book.Entries);
            Assert.Contains("King's Pawn", book.Entries[0].Label);
            Assert.Equal(tmp, book.SourcePath);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
