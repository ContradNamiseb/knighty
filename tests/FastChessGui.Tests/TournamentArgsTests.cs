using FastChessGui.Session;
using FastChessGui.Tournaments;

namespace FastChessGui.Tests;

public class TournamentArgsTests
{
    static List<EngineRecord> Engines => new()
    {
        new EngineRecord("Lc0", @"C:\engines\lc0.exe", "--weights=net.pb.gz", @"C:\engines", new Dictionary<string, string> { ["Threads"] = "2" }),
        new EngineRecord("Stockfish", @"C:\engines\stockfish.exe"),
    };

    [Fact]
    public void Build_RoundRobin_WithBookAdjudicationSprtPgn()
    {
        var args = TournamentArgs.Build(Engines, new TournamentOptions(
            Type: "roundrobin", Rounds: 2, Games: 4, TimeControl: "40/60+0.1", Concurrency: 2,
            BookPath: @"C:\books\open.epd", BookFormat: "epd",
            DrawAdjudication: true, ResignAdjudication: true,
            Sprt: true, Elo0: 0, Elo1: 5, Alpha: 0.05, Beta: 0.05,
            PgnOut: @"C:\out\match.pgn"));
        Assert.Contains(@"-engine cmd=C:\engines\lc0.exe name=Lc0 args=--weights=net.pb.gz dir=C:\engines option.Threads=2", args);
        Assert.Contains("-engine cmd=C:\\engines\\stockfish.exe name=Stockfish", args);
        Assert.Contains("-each tc=40/60+0.1", args);
        Assert.Contains("-tournament roundrobin", args);
        Assert.Contains("-rounds 2 -games 4 -concurrency 2", args);
        Assert.Contains(@"-openings file=C:\books\open.epd format=epd", args);
        Assert.Contains("-draw movenumber=40 movecount=8 score=10", args);
        Assert.Contains("-resign movecount=3 score=600", args);
        Assert.Contains("-sprt elo0=0 elo1=5 alpha=0.05 beta=0.05", args);
        Assert.Contains(@"-pgnout file=C:\out\match.pgn", args);
        Assert.Contains("-events file=- info=true multipv=true interval=200 control=true", args);
    }

    [Fact]
    public void Build_Gauntlet_ResumeConfig_NoOptionalSections()
    {
        var args = TournamentArgs.Build(Array.Empty<EngineRecord>(), new TournamentOptions(
            Type: "gauntlet", ConfigFile: @"C:\cfg\resume.json"));
        Assert.StartsWith(@"-config file=C:\cfg\resume.json", args);
        Assert.Contains("-events file=- info=true multipv=true interval=200 control=true", args);
        Assert.DoesNotContain("-engine", args);
        Assert.DoesNotContain("-each", args);
        Assert.DoesNotContain("-rounds", args);
        Assert.DoesNotContain("-openings", args);
        Assert.DoesNotContain("-draw", args);
        Assert.DoesNotContain("-resign", args);
        Assert.DoesNotContain("-sprt", args);
        Assert.DoesNotContain("-pgnout", args);
    }

    [Fact]
    public void Build_OptionNameWithSpace_QuotesWholeToken()
    {
        var engines = new List<EngineRecord>
        {
            new("Lc0", @"C:\engines\lc0.exe", null, null, new Dictionary<string, string> { ["Move Overhead"] = "10" }),
            Engines[1],
        };
        var args = TournamentArgs.Build(engines, new TournamentOptions());
        Assert.Contains("\"option.Move Overhead=10\"", args);
    }

    [Fact]
    public void Build_RequiresTwoEngines()
    {
        Assert.Throws<ArgumentException>(() => TournamentArgs.Build(new[] { Engines[0] }, new TournamentOptions()));
    }

    [Fact]
    public void Build_QuotesNamesWithSpaces()
    {
        var engines = new List<EngineRecord> { new("My Engine", @"C:\a b\eng.exe"), Engines[1] };
        var args = TournamentArgs.Build(engines, new TournamentOptions());
        Assert.Contains("\"cmd=C:\\a b\\eng.exe\" \"name=My Engine\"", args);
    }

    [Fact]
    public void Build_FixedNodes_Movetime_AndDepthLimits()
    {
        var nodesArgs = TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "1000", LimitMode: "nodes"));
        Assert.Contains("-each nodes=1000 ", nodesArgs);
        Assert.DoesNotContain("tc=", nodesArgs);

        var shorthandArgs = TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "10k", LimitMode: "nodes"));
        Assert.Contains("-each nodes=10000 ", shorthandArgs);

        var commaArgs = TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "10,000", LimitMode: "nodes"));
        Assert.Contains("-each nodes=10000 ", commaArgs);

        var prefixedArgs = TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "nodes=2500", LimitMode: "tc"));
        Assert.Contains("-each nodes=2500 ", prefixedArgs);

        var stArgs = TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "0.5", LimitMode: "st"));
        Assert.Contains("-each st=0.5 ", stArgs);

        var depthArgs = TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "12", LimitMode: "depth"));
        Assert.Contains("-each depth=12 ", depthArgs);

        Assert.Throws<ArgumentException>(() => TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "0", LimitMode: "nodes")));
        Assert.Throws<ArgumentException>(() => TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "abc", LimitMode: "nodes")));
        Assert.Throws<ArgumentException>(() => TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "-5", LimitMode: "depth")));
        Assert.Throws<ArgumentException>(() => TournamentArgs.Build(Engines, new TournamentOptions(TimeControl: "0", LimitMode: "st")));
    }

    [Fact]
    public void TryParseNodeCount_SupportsPlainAndShorthand()
    {
        Assert.True(TournamentArgs.TryParseNodeCount("1000", out var a));
        Assert.Equal(1000, a);
        Assert.True(TournamentArgs.TryParseNodeCount("10k", out var b));
        Assert.Equal(10_000, b);
        Assert.True(TournamentArgs.TryParseNodeCount("1.5m", out var c));
        Assert.Equal(1_500_000, c);
        Assert.True(TournamentArgs.TryParseNodeCount("25_000", out var d));
        Assert.Equal(25_000, d);
        Assert.False(TournamentArgs.TryParseNodeCount("0", out _));
        Assert.False(TournamentArgs.TryParseNodeCount("-100", out _));
        Assert.False(TournamentArgs.TryParseNodeCount("10x", out _));
    }

    [Fact]
    public void Parse_StandingsEvent()
    {
        var ev = FastChessRunner.Parse(
            "{\"event\":\"standings\",\"games_played\":2,\"total_games\":10,\"sprt_enabled\":true,"
            + "\"sprt\":{\"llr\":1.25},\"engines\":[{\"name\":\"Alice\",\"games\":2,\"wins\":1,\"losses\":0,"
            + "\"draws\":1,\"score\":75.0,\"elo\":180.5,\"elo_error\":120.2},{\"name\":\"Bob\",\"games\":2,"
            + "\"wins\":0,\"losses\":1,\"draws\":1,\"score\":25.0,\"elo\":-180.5,\"elo_error\":120.2}]}");
        var st = Assert.IsType<StandingsUpdate>(ev);
        Assert.Equal(2, st.GamesPlayed);
        Assert.Equal(10, st.TotalGames);
        Assert.True(st.SprtEnabled);
        Assert.Equal(1.25, st.SprtLlr);
        Assert.Equal(2, st.Engines.Count);
        Assert.Equal("Alice", st.Engines[0].Name);
        Assert.Equal(180.5, st.Engines[0].Elo);
        Assert.Equal(120.2, st.Engines[0].EloError);
    }
}
