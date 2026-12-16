using System.Collections.ObjectModel;
using FastChessGui.Session;
using FastChessGui.Tournaments;

namespace FastChessGui;

public partial class TournamentPage : ContentPage
{
    sealed class ActiveGame
    {
        public string White = string.Empty;
        public string Black = string.Empty;
        public int Plies;
        public string LastMove = string.Empty;
        public long? Wtime;
        public long? Btime;
    }

    readonly EngineRegistry registry = AppState.Registry;
    readonly ObservableCollection<string> standings = new();
    readonly ObservableCollection<string> activeLines = new();
    readonly Dictionary<int, ActiveGame> activeGames = new();
    FastChessRunner? runner;
    bool running;
    int gamesPlayed;
    int totalGames;

    public TournamentPage()
    {
        InitializeComponent();
        TypePicker.ItemsSource = new[] { "roundrobin", "gauntlet" };
        TypePicker.SelectedIndex = 0;
        BookFormatPicker.ItemsSource = new[] { "epd", "pgn" };
        BookFormatPicker.SelectedIndex = 0;
        StandingsList.ItemsSource = standings;
        ActiveList.ItemsSource = activeLines;
        ApplyTheme();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        registry.Reload();
        EngineList.ItemsSource = registry.Engines.ToList();
        ApplyTheme();
    }

    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        if (running)
            await StopRunnerAsync("Stopped (left tournament page).");
    }

    void ApplyTheme()
    {
        try
        {
            var t = AppState.Themes.Current;
            var panel = Color.FromArgb(t.Panel);
            var border = new SolidColorBrush(Color.FromArgb(t.Border));
            BackgroundColor = Color.FromArgb(t.Background);
            HeaderLabel.TextColor = Color.FromArgb(t.Text);
            StatusLabel.TextColor = Color.FromArgb(t.Muted);
            FooterLabel.TextColor = Color.FromArgb(t.Muted);
            StartButton.BackgroundColor = Color.FromArgb(t.Accent);
            StartButton.TextColor = Color.FromArgb(t.AccentText);
            StopButton.BackgroundColor = Color.FromArgb(t.Card);
            StopButton.TextColor = Color.FromArgb(t.Text);
            foreach (var card in new[] { EnginesCard, ConfigCard, StandingsCard, ActiveCard })
            {
                card.BackgroundColor = panel;
                card.Stroke = border;
            }
            StandingsList.BackgroundColor = panel;
            ActiveList.BackgroundColor = panel;
        }
        catch { }
    }

    async void OnBackClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("..");

    async void OnBrowseBook(object? sender, EventArgs e)
    {
        try
        {
            var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Opening book (EPD/PGN)" });
            if (r is not null)
            {
                BookEntry.Text = r.FullPath;
                BookFormatPicker.SelectedItem = r.FileName.EndsWith(".pgn", StringComparison.OrdinalIgnoreCase) ? "pgn" : "epd";
            }
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    async void OnBrowsePgn(object? sender, EventArgs e)
    {
        try
        {
            var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Any file to choose PGN output folder" });
            if (r is not null)
                PgnEntry.Text = Path.Combine(Path.GetDirectoryName(r.FullPath) ?? ".", $"fastchess-{DateTime.Now:yyyyMMdd-HHmmss}.pgn");
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    int IntOrDefault(Entry entry, int fallback) => int.TryParse(entry.Text, out var v) ? v : fallback;
    double DoubleOrDefault(Entry entry, double fallback) =>
        double.TryParse(entry.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    async void OnStart(object? sender, EventArgs e)
    {
        if (running) return;
        var selected = EngineList.SelectedItems?.Cast<EngineRecord>().ToList() ?? new List<EngineRecord>();
        var resumeConfig = string.IsNullOrWhiteSpace(ConfigEntry.Text) ? null : ConfigEntry.Text.Trim();
        if (resumeConfig is null && selected.Count < 2)
        {
            StatusLabel.Text = "Select at least two engines (or enter a config file to resume).";
            return;
        }
        var fastchess = FastChessLocator.Find();
        if (fastchess is null)
        {
            StatusLabel.Text = "fastchess.exe not found (set FASTCHESS_PATH or build the fork).";
            return;
        }
        var options = new TournamentOptions(
            Type: TypePicker.SelectedItem as string ?? "roundrobin",
            Rounds: Math.Max(1, IntOrDefault(RoundsEntry, 1)),
            Games: Math.Max(1, IntOrDefault(GamesEntry, 2)),
            TimeControl: string.IsNullOrWhiteSpace(TcEntry.Text) ? "10+0.1" : TcEntry.Text.Trim(),
            Concurrency: Math.Max(1, IntOrDefault(ConcEntry, 1)),
            BookPath: string.IsNullOrWhiteSpace(BookEntry.Text) ? null : BookEntry.Text.Trim(),
            BookFormat: BookFormatPicker.SelectedItem as string,
            DrawAdjudication: DrawCheck.IsChecked,
            DrawMoveNumber: IntOrDefault(DrawMoveEntry, 40),
            DrawMoveCount: IntOrDefault(DrawCountEntry, 8),
            DrawScore: IntOrDefault(DrawScoreEntry, 10),
            ResignAdjudication: ResignCheck.IsChecked,
            ResignMoveCount: IntOrDefault(ResignCountEntry, 3),
            ResignScore: IntOrDefault(ResignScoreEntry, 600),
            Sprt: SprtCheck.IsChecked,
            Elo0: DoubleOrDefault(Elo0Entry, 0),
            Elo1: DoubleOrDefault(Elo1Entry, 5),
            Alpha: DoubleOrDefault(AlphaEntry, 0.05),
            Beta: DoubleOrDefault(BetaEntry, 0.05),
            PgnOut: string.IsNullOrWhiteSpace(PgnEntry.Text) ? null : PgnEntry.Text.Trim(),
            ConfigFile: resumeConfig);
        string args;
        try
        {
            args = TournamentArgs.Build(selected, options);
        }
        catch (Exception ex)
        {
            StatusLabel.Text = ex.Message;
            return;
        }
        runner = new FastChessRunner();
        runner.EventReceived += (_, ev) => MainThread.BeginInvokeOnMainThread(() => HandleEvent(ev));
        runner.ErrorReceived += (_, line) => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (line.Contains("error", StringComparison.OrdinalIgnoreCase))
                StatusLabel.Text = line;
        });
        try
        {
            await runner.StartAsync(fastchess, args);
            running = true;
            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;
            standings.Clear();
            activeLines.Clear();
            activeGames.Clear();
            gamesPlayed = 0;
            totalGames = 0;
            StatusLabel.Text = "Tournament starting…";
            var started = runner;
            _ = MonitorExitAsync(started);
        }
        catch (Exception ex)
        {
            running = false;
            StatusLabel.Text = $"Failed to start: {ex.Message}";
        }
    }

    // If fastchess.exe exits early (bad TC/book/args) without tournament_finished,
    // reset the UI so Start is usable again.
    async Task MonitorExitAsync(FastChessRunner r)
    {
        try { await r.WaitForExitAsync(); } catch { }
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!ReferenceEquals(runner, r))
                return; // stopped/replaced deliberately
            if (running)
            {
                running = false;
                StartButton.IsEnabled = true;
                StopButton.IsEnabled = false;
                StatusLabel.Text = "fastchess exited before finishing (check engine/book/TC paths).";
            }
            runner = null;
        });
    }

    async void OnStop(object? sender, EventArgs e) => await StopRunnerAsync("Stopped.");

    async Task StopRunnerAsync(string message)
    {
        if (runner is not null)
        {
            try { await runner.DisposeAsync(); } catch { }
            runner = null;
        }
        running = false;
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        StatusLabel.Text = message;
    }

    void HandleEvent(FastChessEvent ev)
    {
        switch (ev)
        {
            case TournamentStarted t:
                totalGames = t.TotalGames;
                StatusLabel.Text = $"Tournament started: {t.TotalGames} games, concurrency {t.Concurrency}.";
                break;
            case GameStarted g:
                activeGames[g.Game] = new ActiveGame
                {
                    White = g.White, Black = g.Black, Wtime = g.Wtime, Btime = g.Btime,
                };
                RefreshActive();
                break;
            case MoveMade m:
                if (activeGames.TryGetValue(m.Game, out var ag))
                {
                    ag.Plies = m.Ply;
                    ag.LastMove = m.Move;
                    ag.Wtime = m.Wtime ?? ag.Wtime;
                    ag.Btime = m.Btime ?? ag.Btime;
                    RefreshActive();
                }
                break;
            case GameFinished f:
                activeGames.Remove(f.Game);
                RefreshActive();
                break;
            case GameAborted a:
                activeGames.Remove(a.Game);
                RefreshActive();
                break;
            case StandingsUpdate st:
                gamesPlayed = st.GamesPlayed;
                totalGames = st.TotalGames;
                standings.Clear();
                var ordered = st.Engines.OrderByDescending(e => e.Score).ThenByDescending(e => e.Elo).ToList();
                for (var i = 0; i < ordered.Count; i++)
                {
                    var e = ordered[i];
                    standings.Add($"{i + 1}. {e.Name,-16} {e.Games,3}g  {e.Wins}-{e.Draws}-{e.Losses}  {e.Score,5:0.0}%  Elo {e.Elo:+0.0;-0.0} ± {e.EloError:0.0}");
                }
                var sprtText = st.SprtEnabled && st.SprtLlr is not null ? $" · SPRT LLR {st.SprtLlr:0.00}" : string.Empty;
                StatusLabel.Text = $"Games {gamesPlayed}/{totalGames}{sprtText}";
                break;
            case TournamentFinished f:
                running = false;
                StartButton.IsEnabled = true;
                StopButton.IsEnabled = false;
                StatusLabel.Text = $"Tournament finished: {f.Reason} (resumable: {f.Resumable})";
                break;
        }
    }

    void RefreshActive()
    {
        activeLines.Clear();
        foreach (var kv in activeGames.OrderBy(k => k.Key))
        {
            var g = kv.Value;
            var wt = g.Wtime is null ? "--" : Clock(g.Wtime.Value);
            var bt = g.Btime is null ? "--" : Clock(g.Btime.Value);
            activeLines.Add($"#{kv.Key} {g.White} vs {g.Black} · ply {g.Plies} · {wt}/{bt} · last {g.LastMove}");
        }
        if (activeLines.Count == 0 && running)
            activeLines.Add("No active games right now.");
    }

    static string Clock(long ms)
    {
        var s = Math.Max(0, ms) / 1000;
        return $"{s / 60}:{s % 60:D2}";
    }
}
