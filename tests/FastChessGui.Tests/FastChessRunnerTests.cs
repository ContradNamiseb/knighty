using FastChessGui.Tournaments;
using FastChessGui.Uci;

namespace FastChessGui.Tests;

public class FastChessRunnerTests
{
    [Fact]
    public void Parse_AllKnownShapes()
    {
        var ts = Assert.IsType<TournamentStarted>(FastChessRunner.Parse(
            "{\"event\": \"tournament_started\", \"schema\": 1, \"version\": \"1.8\", "
            + "\"engines\": [\"Lc0\", \"SF\"], \"total_games\": 10, \"concurrency\": 2, \"sprt\": false}"));
        Assert.Equal(1, ts.Schema);
        Assert.Equal("1.8", ts.Version);
        Assert.Equal(new[] { "Lc0", "SF" }, ts.Engines);
        Assert.Equal(10, ts.TotalGames);
        Assert.Equal(2, ts.Concurrency);
        Assert.False(ts.Sprt);

        var gs = Assert.IsType<GameStarted>(FastChessRunner.Parse(
            "{\"event\": \"game_started\", \"game\": 3, \"round\": 2, \"white\": \"Lc0\", \"black\": \"SF\", "
            + "\"start_fen\": \"rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1\", "
            + "\"opening\": [\"e2e4\"], \"wtime\": 60000, \"btime\": 60000}"));
        Assert.Equal(3, gs.Game);
        Assert.Equal(2, gs.Round);
        Assert.Equal("Lc0", gs.White);
        Assert.Equal(new[] { "e2e4" }, gs.Opening);

        var mv = Assert.IsType<MoveMade>(FastChessRunner.Parse(
            "{\"event\": \"move\", \"game\": 3, \"ply\": 1, \"side\": \"white\", \"engine\": \"Lc0\", "
            + "\"move\": \"e2e4\", \"legal\": true, \"fen\": \"...\", \"time_ms\": 120, "
            + "\"score\": {\"cp\": 31}, \"depth\": 24, \"pv\": [\"e2e4\", \"e7e5\"]}"));
        Assert.Equal(3, mv.Game);
        Assert.Equal("e2e4", mv.Move);
        Assert.True(mv.Legal);
        Assert.Equal(new UciScore(false, 31, null), mv.Score);
        Assert.Equal(24, mv.Depth);
        Assert.Equal(new[] { "e2e4", "e7e5" }, mv.Pv);

        var th = Assert.IsType<ThinkingUpdate>(FastChessRunner.Parse(
            "{\"event\": \"thinking\", \"game\": 3, \"ply\": 5, \"side\": \"black\", \"engine\": \"SF\", "
            + "\"score\": {\"mate\": -2}, \"bound\": \"upper\", \"depth\": 20, \"pv\": [\"d7d5\"]}"));
        Assert.Equal(new UciScore(true, -2, null), th.Score);
        Assert.Equal("upper", th.Bound);
        Assert.Equal(new[] { "d7d5" }, th.Pv);

        var gf = Assert.IsType<GameFinished>(FastChessRunner.Parse(
            "{\"event\": \"game_finished\", \"game\": 3, \"result\": \"1-0\", "
            + "\"termination\": \"adjudication\", \"reason\": \"TC adjudication\", \"plies\": 60}"));
        Assert.Equal("1-0", gf.Result);
        Assert.Equal("adjudication", gf.Termination);
        Assert.Equal(60, gf.Plies);
        Assert.Equal(
            new GameAborted(3, "Game interrupted"),
            FastChessRunner.Parse("{\"event\": \"game_aborted\", \"game\": 3, \"reason\": \"Game interrupted\"}"));
        Assert.Equal(
            new TournamentFinished("games completed", false),
            FastChessRunner.Parse("{\"event\": \"tournament_finished\", \"reason\": \"games completed\", \"resumable\": false}"));
    }

    [Fact]
    public void Parse_UnknownAndGarbage()
    {
        var unknown = FastChessRunner.Parse("{\"event\": \"weird_future_event\", \"x\": 1}");
        Assert.IsType<UnknownEvent>(unknown);

        Assert.Null(FastChessRunner.Parse("Elo diff: 12.3"));
        Assert.Null(FastChessRunner.Parse("{\"event\": "));
    }

    [Fact]
    public async Task LiveFeed_TwoGamesStaySeparate()
    {
        var runner = new FastChessRunner();
        var got = new List<FastChessEvent>();
        var errors = new List<string>();
        runner.EventReceived += (_, e) => { lock (got) got.Add(e); };
        runner.ErrorReceived += (_, e) => { lock (errors) errors.Add(e); };

        var fake = Path.Combine(AppContext.BaseDirectory, "TestData", "fake_fastchess.py");
        await runner.StartAsync("python", $"\"{fake}\"");
        await runner.WaitForExitAsync();
        await runner.DisposeAsync();

        List<FastChessEvent> events;
        lock (got) events = got.ToList();
        // 1 tournament_started + 2 game_started + 2 moves + 1 thinking +
        // 1 unknown + 1 finished + 1 aborted + 1 tournament_finished = 10
        Assert.Equal(10, events.Count);
        Assert.IsType<TournamentStarted>(events[0]);
        Assert.IsType<UnknownEvent>(events[6]);
        Assert.IsType<TournamentFinished>(events[9]);

        var move1 = Assert.IsType<MoveMade>(events[3]);
        Assert.Equal(1, move1.Game);
        Assert.Equal("e2e4", move1.Move);
        Assert.Equal(new UciScore(false, 31, null), move1.Score);
        Assert.Equal(new[] { "e2e4", "e7e5" }, move1.Pv);

        List<string> errLines;
        lock (errors) errLines = errors.ToList();
        Assert.Contains("fake warning on stderr", errLines);
    }

    [Fact]
    public async Task DisposeAsync_RequestsGracefulStop()
    {
        var runner = new FastChessRunner();
        var finished = new TaskCompletionSource<TournamentFinished>(TaskCreationOptions.RunContinuationsAsynchronously);
        runner.EventReceived += (_, e) =>
        {
            if (e is TournamentFinished f) finished.TrySetResult(f);
        };

        var fake = Path.Combine(AppContext.BaseDirectory, "TestData", "fake_fastchess_control.py");
        await runner.StartAsync("python", $"\"{fake}\"");
        await runner.DisposeAsync();

        Assert.True(finished.Task.IsCompletedSuccessfully);
        var ev = await finished.Task;
        Assert.Equal("interrupted", ev.Reason);
        Assert.True(ev.Resumable);
    }
}
