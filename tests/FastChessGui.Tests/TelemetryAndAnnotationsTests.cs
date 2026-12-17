using System.Text.Json;
using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Tournaments;
using FastChessGui.Uci;

namespace FastChessGui.Tests;

public class TelemetryAndAnnotationsTests
{
    [Fact]
    public void EngineTelemetry_FormatsLc0AndStockfishStats()
    {
        var lc0 = new EngineTelemetry(
            Score: new UciScore(false, 42, null),
            Depth: 12,
            SelDepth: 28,
            Nodes: 15000,
            Nps: 14200,
            Eps: 9800,
            WdlWin: 542,
            WdlDraw: 410,
            WdlLoss: 48,
            MovesLeft: 38);

        var text = lc0.FormatBarText();
        Assert.Contains("+0.42", text);
        Assert.Contains("depth 12/28", text);
        Assert.Contains("WDL 542/410/48", text);
        Assert.Contains("14.2k nps", text);
        Assert.Contains("9.8k eps", text);
        Assert.Contains("M 38", text);

        var sf = new EngineTelemetry(
            Score: new UciScore(true, 4, null),
            Depth: 24,
            SelDepth: 36,
            Nodes: 4_500_000,
            Nps: 2_350_000,
            WdlWin: 1000,
            WdlDraw: 0,
            WdlLoss: 0);

        var sfText = sf.FormatBarText();
        Assert.Contains("#M4", sfText);
        Assert.Contains("depth 24/36", sfText);
        Assert.Contains("WDL 1000/0/0", sfText);
        Assert.Contains("2.35M nps", sfText);
        Assert.DoesNotContain("eps", sfText);
        Assert.DoesNotContain("· M ", sfText);
    }

    [Fact]
    public void EngineInfo_AndThinkingUpdate_ParseWdlEpsMovesLeft()
    {
        var guiJson = """
            {"event":"engine_info","engine":"engineA","depth":10,"seldepth":22,
             "score":{"cp":35},"nodes":4000,"nps":12500,"eps":8400,"movesleft":41,
             "wdl":[520,430,50],"hashfull":12,"tbhits":0,"multipv":1,"pv":["e2e4"]}
            """;
        using var doc = JsonDocument.Parse(guiJson);
        var info = EngineInfo.FromJson(doc.RootElement);
        Assert.Equal(22, info.SelDepth);
        Assert.Equal(12500, info.Nps);
        Assert.Equal(8400, info.Eps);
        Assert.Equal(41, info.MovesLeft);
        Assert.Equal(520, info.WdlWin);
        Assert.Equal(430, info.WdlDraw);
        Assert.Equal(50, info.WdlLoss);
        Assert.Equal(12, info.Hashfull);

        var tourneyJson = """
            {"event":"thinking","game":1,"ply":5,"side":"white","engine":"Lc0",
             "score":{"cp":25},"depth":9,"seldepth":20,"nodes":3000,"nps":11000,
             "eps":7500,"movesleft":44,"wdl":[510,440,50],"pv":["g1f3"]}
            """;
        var ev = Assert.IsType<ThinkingUpdate>(FastChessRunner.Parse(tourneyJson));
        Assert.Equal(20, ev.SelDepth);
        Assert.Equal(7500, ev.Eps);
        Assert.Equal(44, ev.MovesLeft);
        Assert.Equal(510, ev.WdlWin);

        var game = new TournamentGameState(new GameStarted(1, 1, "Lc0", "Stockfish", "", Array.Empty<string>()));
        game.ApplyThinking(ev);
        Assert.NotNull(game.WhiteTelemetry);
        Assert.Null(game.BlackTelemetry);
        Assert.Contains("7.5k eps", game.WhiteTelemetry!.FormatBarText());
        Assert.Contains("M 44", game.WhiteTelemetry!.FormatBarText());
    }

    [Fact]
    public void BoardAnnotations_ToggleRecolorClearAndKnightDetection()
    {
        var ann = new BoardAnnotations();
        Assert.True(ann.IsEmpty);

        ann.ToggleArrow("e2", "e4", AnnotationColor.Orange);
        Assert.Single(ann.Arrows);
        Assert.Equal(AnnotationColor.Orange, ann.Arrows[0].Color);

        // Different color on same squares recolors
        ann.ToggleArrow("e2", "e4", AnnotationColor.Red);
        Assert.Single(ann.Arrows);
        Assert.Equal(AnnotationColor.Red, ann.Arrows[0].Color);

        // Same color again removes it
        ann.ToggleArrow("e2", "e4", AnnotationColor.Red);
        Assert.Empty(ann.Arrows);

        // Square highlights toggle & recolor
        ann.ToggleSquare("d5", AnnotationColor.Red);
        Assert.Single(ann.Highlights);
        ann.ToggleSquare("d5", AnnotationColor.Green);
        Assert.Equal(AnnotationColor.Green, ann.Highlights[0].Color);
        ann.ToggleSquare("d5", AnnotationColor.Green);
        Assert.Empty(ann.Highlights);

        // Knight move detection for L-shaped arrows
        Assert.True(BoardAnnotations.IsKnightMove("g1", "f3"));
        Assert.True(BoardAnnotations.IsKnightMove("d4", "f5"));
        Assert.False(BoardAnnotations.IsKnightMove("e2", "e4"));
        Assert.False(BoardAnnotations.IsKnightMove("c1", "g5"));

        ann.ToggleArrow("g1", "f3", AnnotationColor.Orange);
        ann.ToggleSquare("e4", AnnotationColor.Red);
        Assert.True(ann.Clear());
        Assert.True(ann.IsEmpty);
        Assert.False(ann.Clear());
    }
}
