using FastChessGui.Themes;
using FastChessGui.Uci;

namespace FastChessGui.Tests;

public class ThemeTests
{
    static string ThemesDir =>
        Path.Combine(AppContext.BaseDirectory, "Themes", "themes");

    [Fact]
    public void LoadAll_SixBundledThemesValidate()
    {
        var themes = ThemeLoader.LoadAll(ThemesDir);
        Assert.Equal(6, themes.Count);
        Assert.Contains(themes, t => t.Name == "Neon Lime");
    }

    [Fact]
    public void Manager_DefaultIsNeonLime_ApplySwitchesAndFires()
    {
        var manager = new ThemeManager(ThemeLoader.LoadAll(ThemesDir));
        Assert.Equal("Neon Lime", manager.Current.Name);

        Theme? seen = null;
        manager.Changed += (_, t) => seen = t;

        Assert.True(manager.Apply("Ultraviolet"));
        Assert.Equal("Ultraviolet", manager.Current.Name);
        Assert.Equal("Ultraviolet", seen?.Name);

        Assert.False(manager.Apply("No Such Theme"));
        Assert.Equal("Ultraviolet", manager.Current.Name);
    }
}

public class UciEngineTests : IAsyncLifetime
{
    UciEngine engine = new();
    readonly List<UciInfo> infos = new();
    readonly List<string> errors = new();

    static string FakeEngine =>
        Path.Combine(AppContext.BaseDirectory, "TestData", "fake_uci_engine.py");

    public async Task InitializeAsync()
    {
        engine.InfoReceived += (_, i) => { lock (infos) infos.Add(i); };
        engine.ErrorReceived += (_, e) => { lock (errors) errors.Add(e); };
        await engine.StartAsync("python", $"\"{FakeEngine}\"");
        await engine.HandshakeAsync();
    }

    public async Task DisposeAsync() => await engine.DisposeAsync();

    [Fact]
    public void Handshake_ReadsIdAndOptions()
    {
        Assert.Equal("FakeEngine 1.0", engine.Name);
        Assert.Equal("FastChessGui Tests", engine.Author);
        Assert.Equal(4, engine.Options.Count);
        var hash = engine.Options.Single(o => o.Name == "Hash");
        Assert.Equal("spin", hash.Type);
        Assert.Equal("16", hash.Default);
    }

    [Fact]
    public void Stderr_IsDrainedToEvent()
    {
        List<string> got;
        lock (errors) got = errors.ToList();
        Assert.Contains("fake engine stderr", got);
    }

    [Fact]
    public async Task RoundTrip_PositionGoBestmove()
    {        await engine.NewGameAsync();
        await engine.SetPositionAsync(new[] { "e2e4", "e7e5" });
        await engine.ReadyAsync();

        var best = await engine.GoAsync(60000, 60000, 0, 0);
        Assert.Equal("e2e4", best.Move);
        Assert.Equal("e7e5", best.Ponder);

        List<UciInfo> got;
        lock (infos) got = infos.ToList();
        Assert.True(got.Count >= 2);
        var last = got.Last(i => i.Score is { IsMate: false });
        Assert.Equal(31, last.Score!.Value);
        Assert.Contains(got, i => i.Score is { IsMate: true, Value: 3 });
    }
}
