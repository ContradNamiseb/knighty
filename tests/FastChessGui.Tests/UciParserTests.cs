using FastChessGui.Uci;

namespace FastChessGui.Tests;

public class UciParserTests
{
    [Fact]
    public void ParseOption_Spin()
    {
        var opt = UciParser.ParseOption("option name Hash type spin default 16 min 1 max 131072");
        Assert.NotNull(opt);
        Assert.Equal("Hash", opt.Name);
        Assert.Equal("spin", opt.Type);
        Assert.Equal("16", opt.Default);
        Assert.Equal("1", opt.Min);
        Assert.Equal("131072", opt.Max);
        Assert.Null(opt.Vars);
    }

    [Fact]
    public void ParseOption_ComboWithSpaces()
    {
        var opt = UciParser.ParseOption("option name Style type combo default Normal var Solid var Dark Normal");
        Assert.NotNull(opt);
        Assert.Equal("Style", opt.Name);
        Assert.Equal("Normal", opt.Default);
        Assert.Equal(new[] { "Solid", "Dark Normal" }, opt.Vars);
    }

    [Fact]
    public void ParseOption_CheckAndButton()
    {
        var check = UciParser.ParseOption("option name Ponder type check default false");
        Assert.NotNull(check);
        Assert.Equal("check", check.Type);

        var button = UciParser.ParseOption("option name Clear Hash type button");
        Assert.NotNull(button);
        Assert.Equal("Clear Hash", button.Name);
        Assert.Null(button.Default);
    }

    [Fact]
    public void ParseInfo_FullLine()
    {
        var info = UciParser.ParseInfo(
            "info depth 24 seldepth 40 score cp 31 nodes 1200000 nps 97000 time 12345 pv e2e4 e7e5 g1f3");
        Assert.NotNull(info);
        Assert.Equal(24, info.Depth);
        Assert.Equal(40, info.SelDepth);
        Assert.NotNull(info.Score);
        Assert.False(info.Score.IsMate);
        Assert.Equal(31, info.Score.Value);
        Assert.Null(info.Score.Bound);
        Assert.Equal(1200000, info.Nodes);
        Assert.Equal(97000, info.Nps);
        Assert.Equal(12345, info.TimeMs);
        Assert.Equal(new[] { "e2e4", "e7e5", "g1f3" }, info.Pv);
        Assert.Equal(1, info.MultiPv);
    }

    [Fact]
    public void ParseInfo_MateWithBound()
    {
        var info = UciParser.ParseInfo("info depth 18 score mate 3 lowerbound pv g2g4");
        Assert.NotNull(info);
        Assert.NotNull(info.Score);
        Assert.True(info.Score.IsMate);
        Assert.Equal(3, info.Score.Value);
        Assert.Equal("lowerbound", info.Score.Bound);
    }

    [Fact]
    public void ParseInfo_PromotionMoveInPv()
    {
        var info = UciParser.ParseInfo("info depth 10 score cp 900 pv e7e8q");
        Assert.NotNull(info);
        Assert.Equal(new[] { "e7e8q" }, info.Pv);
    }

    [Fact]
    public void ParseBestMove_WithAndWithoutPonder()
    {
        var full = UciParser.ParseBestMove("bestmove e2e4 ponder e7e5");
        Assert.NotNull(full);
        Assert.Equal("e2e4", full.Value.Move);
        Assert.Equal("e7e5", full.Value.Ponder);

        var bare = UciParser.ParseBestMove("bestmove g1f3");
        Assert.NotNull(bare);
        Assert.Equal("g1f3", bare.Value.Move);
        Assert.Null(bare.Value.Ponder);
    }

    [Fact]
    public void ParseInfo_MultipvFirst_Parses()
    {
        var info = UciParser.ParseInfo(
            "info multipv 2 depth 24 seldepth 40 score cp 28 nodes 900000 time 9000 pv d2d4 d7d5");
        Assert.NotNull(info);
        Assert.Equal(24, info.Depth);
        Assert.Equal(2, info.MultiPv);
        Assert.Equal(28, info.Score!.Value);
    }

    [Fact]
    public void ParseInfo_InfoString_ReturnsNull()
    {
        Assert.Null(UciParser.ParseInfo("info string Lc0 v0.34"));
    }

    [Fact]
    public void ParseGarbage_ReturnsNull()
    {
        Assert.Null(UciParser.ParseOption("hello world"));
        Assert.Null(UciParser.ParseInfo("info string hello"));
        Assert.Null(UciParser.ParseBestMove("bestmove"));
    }
}
