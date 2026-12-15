using FastChessGui.Session;

namespace FastChessGui.Tests;

public class FastChessSessionTests : IAsyncLifetime
{
    readonly FastChessSession session = new();
    readonly List<ChessBoardState> states = new();
    readonly List<EngineInfo> infos = new();
    readonly TaskCompletionSource<BestMove> bestMove = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<string> errors = new();

    public async Task InitializeAsync()
    {
        session.StateChanged += (_, s) => { lock (states) states.Add(s); };
        session.EngineInfoReceived += (_, i) => { lock (infos) infos.Add(i); };
        session.BestMoveReceived += (_, b) => bestMove.TrySetResult(b);
        session.ErrorReceived += (_, e) => { lock (errors) errors.Add(e); };
        var fake = Path.Combine(AppContext.BaseDirectory, "TestData", "fake_gui_server.py");
        await session.StartAsync("python", $"\"{fake}\"");
    }

    public async Task DisposeAsync() => await session.DisposeAsync();

    [Fact]
    public async Task PingAndSetPosition_RoundTrip()
    {
        await session.PingAsync();
        var s = await session.SetPositionAsync();
        Assert.Equal("white", s.Side);
        Assert.Equal(2, s.LegalMoves.Count);
        Assert.Equal("e4", s.LegalSan[0]);
        Assert.False(s.InCheck);
        lock (states) Assert.NotEmpty(states);
    }

    [Fact]
    public async Task ApplyMove_AndIllegalError()
    {
        await session.SetPositionAsync();
        var s = await session.ApplyMoveAsync("e2e4");
        Assert.Equal("black", s.Side);
        Assert.Single(s.History);
        Assert.Equal("e2e4", s.History[0].Uci);
        var ex = await Assert.ThrowsAsync<FastChessException>(() => session.ApplyMoveAsync("e2e5"));
        Assert.Contains("illegal", ex.Message);
    }

    [Fact]
    public async Task EngineLifecycle_AndAsyncEvents()
    {
        await session.SetPositionAsync();
        var load = await session.EngineLoadAsync("fake", "python", options: new Dictionary<string, string> { ["WeightsFile"] = "C:/net.pb.gz" });
        Assert.Equal("FakeEngine 1.0", load.Name);
        Assert.Contains(load.Options, o => o.Name == "Hash" && o.Min == "1" && o.Max == "1024");
        Assert.Contains(load.Options, o => o.Name == "Style" && o.Vars.SequenceEqual(new[] { "Solid", "Normal" }));
        Assert.Contains(load.Options, o => o.Name == "WeightsFile" && o.Value == "C:/net.pb.gz");

        await session.EngineNewGameAsync("fake");
        await session.EngineSetOptionAsync("fake", "Hash", "32");
        await session.EngineGoAsync("fake", nodes: 10);
        var bm = await bestMove.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("e2e4", bm.Move);
        Assert.True(bm.Ok);
        List<EngineInfo> got;
        lock (infos) got = infos.ToList();
        Assert.NotEmpty(got);
        Assert.Equal(31, got[0].ScoreValue);
        Assert.Equal("+0.31", got[0].ScoreText);
        Assert.Equal(new[] { "e4", "e5" }, got[0].PvSan);

        await session.EngineStopAsync("fake");
        Assert.True(await session.EngineComplianceAsync("fake"));
        await session.EngineUnloadAsync("fake");
    }

    [Fact]
    public async Task PgnImportExport()
    {
        await session.SetPositionAsync();
        var pgn = await session.ExportPgnAsync(eventName: "E", white: "A", black: "B");
        Assert.Contains("1. e4 e5", pgn);
        var s = await session.ImportPgnAsync("1. e4 e5 2. Nf3 *");
        Assert.Equal(3, s.History.Count);
        await Assert.ThrowsAsync<FastChessException>(() => session.ImportPgnAsync("ILLEGAL"));
    }
}

public class EngineRegistryTests : IDisposable
{
    readonly string file = Path.Combine(Path.GetTempPath(), $"engines-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(file)) File.Delete(file);
    }

    [Fact]
    public void AddUpdateRemove_Persists()
    {
        var reg = new EngineRegistry(file);
        reg.AddOrUpdate(new EngineRecord("Lc0", @"C:\lc0.exe", "--weights=n.pb.gz"));
        reg.AddOrUpdate(new EngineRecord("Stockfish", @"C:\sf.exe"));
        reg.AddOrUpdate(new EngineRecord("Lc0", @"C:\lc0-new.exe")); // update
        Assert.Equal(2, reg.Engines.Count);
        Assert.Equal(@"C:\lc0-new.exe", reg.Find("lc0")!.Path);

        var reloaded = new EngineRegistry(file);
        Assert.Equal(2, reloaded.Engines.Count);
        Assert.True(reloaded.Remove("Stockfish"));
        Assert.Single(new EngineRegistry(file).Engines);
    }

    [Fact]
    public void CorruptFile_LoadsEmpty()
    {
        File.WriteAllText(file, "{not json");
        var reg = new EngineRegistry(file);
        Assert.Empty(reg.Engines);
    }
}
