using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Themes;
using FastChessGui.Tournaments;
using FastChessGui.ViewModels;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;

namespace FastChessGui;

public partial class TournamentPage : ContentPage
{
    readonly EngineRegistry registry = AppState.Registry;
    readonly ObservableCollection<string> standings = new();
    readonly Dictionary<int, TournamentGameState> games = new();
    readonly Dictionary<int, Button> gameButtons = new();
    readonly ConcurrentQueue<(long Gen, FastChessEvent Ev)> eventQueue = new();
    readonly MainViewModel watchVm = new(AppState.Themes);
    readonly NotationRowPool watchNotationPool;
    readonly Label emptyGamesLabel;
    FastChessRunner? runner;
    long runGeneration;
    int drainScheduled;
    bool running;
    bool themeSubscribed;
    bool windowHooked;
    long lastWatchInfoTick;
    bool watchBarColorsValid;
    string? watchBarTheme;
    bool watchBarTopIsWhite;
    bool watchBarTopActive;
    bool watchBarBottomActive;
    bool watchStyleValid;
    string? watchStyleTheme;
    bool watchStyleTopIsWhite;
    SolidColorBrush? watchBorderBrush;
    string? watchBrushTheme;
    long lastNotationScrollTick;
    int gamesPlayed;
    int totalGames;
    int? watchedGameId;
    bool autoFollow = true;
    int? watchPly;
    StandingsUpdate? latestStandings;
    bool showCrosstable;
    static readonly string[] LimitModes = { "TC", "Nodes", "Movetime", "Depth" };
    static readonly HashSet<string> LimitDefaults = new(StringComparer.OrdinalIgnoreCase)
        { "10+0.1", "1000", "1", "10" };

    double controlDragStart;
    double watchNotationDragStart;
    double watchGraphDragStart;
    bool limitSyncing;

    public TournamentPage()
    {
        InitializeComponent();
        TypePicker.ItemsSource = new[] { "roundrobin", "gauntlet" };
        TypePicker.SelectedIndex = 0;
        limitSyncing = true;
        LimitModePicker.ItemsSource = LimitModes;
        LimitModePicker.SelectedIndex = 0;
        limitSyncing = false;
        BookFormatPicker.ItemsSource = new[] { "epd", "pgn" };
        BookFormatPicker.SelectedIndex = 0;
        StandingsList.ItemsSource = standings;
        WatchBoard.ViewModel = watchVm;
        WatchEvalBar.ViewModel = watchVm;
        WatchEvalGraph.ViewModel = watchVm;
        WatchEvalGraph.PlySelected += OnWatchGraphPlySelected;
        watchVm.PropertyChanged += OnWatchVmPropertyChanged;
        watchNotationPool = new NotationRowPool(WatchNotationRows, OnWatchNotationCellClicked,
            "No game selected yet.", numColWidth: 28, fontSize: 11, rowHeight: 22, highlightActive: false,
            preallocateRows: NotationRowPool.MaxRenderedRows);
        emptyGamesLabel = new Label
        {
            Text = "No games yet.",
            FontSize = 11,
            Padding = new Thickness(2, 3),
        };
        GamesList.Children.Add(emptyGamesLabel);
        HookSplitters();
        ResetWatchView();
        ApplyTheme();
    }

    void HookSplitters()
    {
        TournamentRootGrid.SizeChanged += (_, _) => ApplyTournamentLayout();
        WatchBodyGrid.SizeChanged += (_, _) => ApplyWatchBodyLayout();
        WatchCardGrid.SizeChanged += (_, _) => ApplyWatchGraphLayout();

        TournamentPaneSplitter.DragStarted += () =>
            controlDragStart = ControlCard.Width > 0 ? ControlCard.Width : ControlCard.WidthRequest;
        TournamentPaneSplitter.DragDelta += delta =>
        {
            var w = TournamentRootGrid.Width;
            if (w <= 0) return;
            var (size, ratio) = SplitLayout.ApplyDrag(
                w, controlDragStart, delta, invertDelta: true,
                minTarget: 268, minOther: 380, reserved: 10);
            AppState.Layout.TournamentControlRatio = ratio;
            ControlCard.WidthRequest = size;
            WatchBoard.Repaint();
            WatchEvalBar.Repaint();
            WatchEvalGraph.Repaint();
        };
        TournamentPaneSplitter.DragCompleted += () => AppState.Layout.Save();
        TournamentPaneSplitter.ResetRequested += () =>
        {
            AppState.Layout.TournamentControlRatio = LayoutPreferences.DefaultTournamentControlRatio;
            ApplyTournamentLayout();
            AppState.Layout.Save();
        };

        WatchBoardSplitter.DragStarted += () =>
            watchNotationDragStart = WatchNotationCard.Width > 0 ? WatchNotationCard.Width : WatchNotationCard.WidthRequest;
        WatchBoardSplitter.DragDelta += delta =>
        {
            var w = WatchBodyGrid.Width;
            if (w <= 0) return;
            var (size, ratio) = SplitLayout.ApplyDrag(
                w, watchNotationDragStart, delta, invertDelta: true,
                minTarget: 145, minOther: 210, reserved: 60);
            AppState.Layout.TournamentWatchNotationRatio = ratio;
            WatchNotationCard.WidthRequest = size;
            WatchBoard.Repaint();
            WatchEvalBar.Repaint();
        };
        WatchBoardSplitter.DragCompleted += () => AppState.Layout.Save();
        WatchBoardSplitter.ResetRequested += () =>
        {
            AppState.Layout.TournamentWatchNotationRatio = LayoutPreferences.DefaultTournamentWatchNotationRatio;
            ApplyWatchBodyLayout();
            AppState.Layout.Save();
        };

        WatchGraphSplitter.DragStarted += () =>
            watchGraphDragStart = WatchEvalGraph.Height > 0 ? WatchEvalGraph.Height : WatchEvalGraph.HeightRequest;
        WatchGraphSplitter.DragDelta += delta =>
        {
            var h = WatchCardGrid.Height;
            if (h <= 0) return;
            var clamped = SplitLayout.ClampFixed(watchGraphDragStart - delta, 44, 220, h, minOther: 240);
            AppState.Layout.TournamentEvalGraphHeight = clamped;
            WatchEvalGraph.HeightRequest = clamped;
            WatchBoard.Repaint();
            WatchEvalBar.Repaint();
            WatchEvalGraph.Repaint();
        };
        WatchGraphSplitter.DragCompleted += () => AppState.Layout.Save();
        WatchGraphSplitter.ResetRequested += () =>
        {
            AppState.Layout.TournamentEvalGraphHeight = LayoutPreferences.DefaultTournamentEvalGraphHeight;
            ApplyWatchGraphLayout();
            AppState.Layout.Save();
        };
    }

    void ApplyTournamentLayout()
    {
        var w = TournamentRootGrid.Width;
        if (w <= 0) return;
        var size = SplitLayout.ResolveSize(w, AppState.Layout.TournamentControlRatio, minTarget: 268, minOther: 380, reserved: 10);
        if (Math.Abs(ControlCard.WidthRequest - size) > 0.5)
            ControlCard.WidthRequest = size;
    }

    void ApplyWatchBodyLayout()
    {
        var w = WatchBodyGrid.Width;
        if (w <= 0) return;
        var size = SplitLayout.ResolveSize(w, AppState.Layout.TournamentWatchNotationRatio, minTarget: 145, minOther: 210, reserved: 60);
        if (Math.Abs(WatchNotationCard.WidthRequest - size) > 0.5)
            WatchNotationCard.WidthRequest = size;
    }

    void ApplyWatchGraphLayout()
    {
        var h = WatchCardGrid.Height;
        if (h <= 0) return;
        var size = SplitLayout.ClampFixed(AppState.Layout.TournamentEvalGraphHeight, 44, 220, h, minOther: 240);
        if (Math.Abs(WatchEvalGraph.HeightRequest - size) > 0.5)
            WatchEvalGraph.HeightRequest = size;
    }

    void OnThemeChanged(object? sender, Theme e) => ApplyTheme();
    void OnWatchVmPropertyChanged(object? sender, PropertyChangedEventArgs e) => SyncWatchLabel(e.PropertyName);

    void OnWindowDestroying(object? sender, EventArgs e)
    {
        Interlocked.Increment(ref runGeneration);
        eventQueue.Clear();
        if (runner is { } r)
        {
            runner = null;
            try { r.DisposeAsync().AsTask().Wait(2000); } catch { }
        }
        running = false;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Shell keeps this page alive for reuse; reset transient tournament /
        // watch state on every visit so a previous run never leaks into a new one.
        if (!running && runner is null)
            ResetForEntry();
        if (!themeSubscribed)
        {
            AppState.Themes.Changed += OnThemeChanged;
            themeSubscribed = true;
        }
        if (!windowHooked && Window is not null)
        {
            Window.Destroying += OnWindowDestroying;
            windowHooked = true;
        }
        registry.Reload();
        EngineList.ItemsSource = registry.Engines.ToList();
        ApplyTournamentLayout();
        ApplyWatchBodyLayout();
        ApplyWatchGraphLayout();
        ApplyTheme();
        WatchBoard.Repaint();
        WatchEvalBar.Repaint();
    }

    void ResetForEntry()
    {
        ResetWatchView();
        standings.Clear();
        latestStandings = null;
        gamesPlayed = 0;
        totalGames = 0;
        SprtBar.Status = null;
        SprtBar.IsVisible = false;
        SprtBar.Repaint();
        showCrosstable = false;
        ApplyStandingsMode();
        RefreshCrosstable();
        StatusLabel.Text = string.Empty;
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        TypePicker.SelectedIndex = 0;
        limitSyncing = true;
        LimitModePicker.SelectedIndex = 0;
        limitSyncing = false;
        BookFormatPicker.SelectedIndex = 0;
        RoundsEntry.Text = "1";
        GamesEntry.Text = "2";
        TcEntry.Text = "10+0.1";
        TcEntry.Placeholder = "e.g. 10+0.1, 60+0.6";
        ConcEntry.Text = "1";
        BookEntry.Text = string.Empty;
        PgnEntry.Text = string.Empty;
        ConfigOutEntry.Text = string.Empty;
        ConfigEntry.Text = string.Empty;
        DrawCheck.IsChecked = false;
        DrawMoveEntry.Text = "40";
        DrawCountEntry.Text = "8";
        DrawScoreEntry.Text = "10";
        ResignCheck.IsChecked = false;
        ResignCountEntry.Text = "3";
        ResignScoreEntry.Text = "600";
        SprtCheck.IsChecked = false;
        Elo0Entry.Text = "0";
        Elo1Entry.Text = "5";
        AlphaEntry.Text = "0.05";
        BetaEntry.Text = "0.05";
    }

    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        if (themeSubscribed)
        {
            AppState.Themes.Changed -= OnThemeChanged;
            themeSubscribed = false;
        }
        if (windowHooked && Window is not null)
        {
            Window.Destroying -= OnWindowDestroying;
            windowHooked = false;
        }
        if (running || runner is not null)
            await StopRunnerAsync("Stopped (left tournament page).");
        eventQueue.Clear();
    }

    void ApplyTheme()
    {
        try
        {
            var t = AppState.Themes.Current;
            var bg = Color.FromArgb(t.Background);
            var panel = Color.FromArgb(t.Panel);
            var card = Color.FromArgb(t.Card);
            var border = new SolidColorBrush(Color.FromArgb(t.Border));
            var text = Color.FromArgb(t.Text);
            var muted = Color.FromArgb(t.Muted);
            var accent = Color.FromArgb(t.Accent);
            var accentText = Color.FromArgb(t.AccentText);

            BackgroundColor = bg;
            HeaderLabel.TextColor = text;
            StatusLabel.TextColor = muted;
            FooterLabel.TextColor = muted;
            FooterBar.BackgroundColor = panel;
            FooterBar.Stroke = border;
            foreach (var b in new[] { BackButton, FlipWatchButton, OpenAnalysisButton, BookButton, PgnButton, ConfigOutButton, ConfigInButton })
            {
                b.BackgroundColor = card;
                b.TextColor = text;
            }
            foreach (var e in new[]
                     {
                         RoundsEntry, GamesEntry, TcEntry, ConcEntry, BookEntry, PgnEntry, ConfigOutEntry, ConfigEntry,
                         DrawMoveEntry, DrawCountEntry, DrawScoreEntry, ResignCountEntry, ResignScoreEntry,
                         Elo0Entry, Elo1Entry, AlphaEntry, BetaEntry,
                     })
            {
                e.BackgroundColor = card;
                e.TextColor = text;
                e.PlaceholderColor = muted;
            }
            foreach (var p in new[] { TypePicker, LimitModePicker, BookFormatPicker })
            {
                p.BackgroundColor = card;
                p.TextColor = text;
            }
            foreach (var cardBorder in new[] { WatchCard, ControlCard, WatchNotationCard })
            {
                cardBorder.BackgroundColor = panel;
                cardBorder.Stroke = border;
            }
            EngineListCard.BackgroundColor = card;
            EngineListCard.Stroke = border;
            EngineList.BackgroundColor = Colors.Transparent;
            foreach (var h in new[] { EnginesHeaderLabel, AdjudicationHeaderLabel, StandingsHeaderLabel, GamesHeaderLabel })
                h.TextColor = text;
            foreach (var cap in new[]
                     {
                         TypeCaption, RoundsCaption, GamesCaption, TcCaption, ConcCaption,
                         BookCaption, PgnCaption, ConfigOutCaption, ConfigInCaption,
                         DrawCaption, DrawCntCaption, DrawCpCaption, ResignCaption, ResignCpCaption,
                         SprtElo0Caption, SprtElo1Caption, SprtAlphaCaption, SprtBetaCaption,
                     })
                cap.TextColor = muted;
            TournamentPaneSplitter.ApplyTheme(t);
            WatchBoardSplitter.ApplyTheme(t);
            WatchGraphSplitter.ApplyTheme(t);
            StartButton.BackgroundColor = accent;
            StartButton.TextColor = accentText;
            StopButton.BackgroundColor = card;
            StopButton.TextColor = text;
            WatchTitleLabel.TextColor = text;
            WatchOpeningLabel.TextColor = muted;
            WatchEvalLabel.TextColor = accent;
            WatchEngineLabel.TextColor = muted;
            WatchFooterLabel.TextColor = muted;
            WatchNotationScroll.BackgroundColor = panel;
            StandingsList.BackgroundColor = panel;
            SprtBar.Theme = t;
            SprtBar.Repaint();
            SyncWatchTheme();
            ApplyStandingsMode();
            if (showCrosstable)
                RefreshCrosstable();
            WatchBoard.Repaint();
            WatchEvalBar.Repaint();
            WatchEvalGraph.Repaint();
        }
        catch { }
    }

    void SyncWatchTheme()
    {
        if (watchedGameId is int id && games.TryGetValue(id, out var g))
        {
            UpdateWatchBars(g);
            RefreshWatchNotation(g);
        }
        else
        {
            ResetWatchBars();
            RefreshWatchNotation(null);
        }
        RefreshGamesList();
        WatchEvalGraph.Repaint();
    }

    void SyncWatchLabel(string? name)
    {
        switch (name)
        {
            case nameof(MainViewModel.EvalText):
                WatchEvalLabel.Text = watchVm.EvalText;
                WatchEvalBar.Repaint();
                break;
            case nameof(MainViewModel.EngineText):
                WatchEngineLabel.Text = watchVm.EngineText;
                break;
            case nameof(MainViewModel.Selected):
            case nameof(MainViewModel.State):
            case nameof(MainViewModel.Arrows):
            case nameof(MainViewModel.Theme):
                WatchBoard.Repaint();
                break;
        }
    }

    async void OnBackClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//MainPage");

    void OnFlipWatchClicked(object? sender, EventArgs e)
    {
        watchVm.Flip();
        if (watchedGameId is int id && games.TryGetValue(id, out var g))
            UpdateWatchBars(g);
        else
            ResetWatchBars();
        WatchBoard.Repaint();
        WatchEvalBar.Repaint();
    }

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

    async void OnBrowseConfigOut(object? sender, EventArgs e)
    {
        try
        {
            var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Pick a file to choose the config output folder" });
            if (r is not null)
                ConfigOutEntry.Text = Path.Combine(Path.GetDirectoryName(r.FullPath) ?? ".",
                    $"fastchess-config-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    async void OnBrowseConfigIn(object? sender, EventArgs e)
    {
        try
        {
            var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select saved fastchess config (JSON)" });
            if (r is not null)
                ConfigEntry.Text = r.FullPath;
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    string SelectedLimitModeKey() => (LimitModePicker.SelectedItem as string) switch
    {
        "Nodes" => "nodes",
        "Movetime" => "st",
        "Depth" => "depth",
        _ => "tc",
    };

    void OnLimitModeChanged(object? sender, EventArgs e)
    {
        if (limitSyncing) return;
        var mode = SelectedLimitModeKey();
        var (defVal, placeholder) = mode switch
        {
            "nodes" => ("1000", "nodes/move (e.g. 1000, 10k)"),
            "st" => ("1", "sec/move (e.g. 0.5, 1)"),
            "depth" => ("10", "plies (e.g. 8, 12)"),
            _ => ("10+0.1", "e.g. 10+0.1, 60+0.6"),
        };
        TcEntry.Placeholder = placeholder;
        var cur = (TcEntry.Text ?? string.Empty).Trim();
        if (cur.Length == 0 || LimitDefaults.Contains(cur))
            TcEntry.Text = defVal;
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
        var limitMode = SelectedLimitModeKey();
        var defaultLimit = limitMode switch
        {
            "nodes" => "1000",
            "st" => "1",
            "depth" => "10",
            _ => "10+0.1",
        };
        var options = new TournamentOptions(
            Type: TypePicker.SelectedItem as string ?? "roundrobin",
            Rounds: Math.Max(1, IntOrDefault(RoundsEntry, 1)),
            Games: Math.Max(1, IntOrDefault(GamesEntry, 2)),
            TimeControl: string.IsNullOrWhiteSpace(TcEntry.Text) ? defaultLimit : TcEntry.Text.Trim(),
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
            ConfigFile: resumeConfig,
            ConfigOut: string.IsNullOrWhiteSpace(ConfigOutEntry.Text) ? null : ConfigOutEntry.Text.Trim(),
            LimitMode: limitMode);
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
        var gen = Interlocked.Increment(ref runGeneration);
        eventQueue.Clear();
        runner = new FastChessRunner();
        runner.EventReceived += (_, ev) => EnqueueEvent(gen, ev);
        runner.ErrorReceived += (_, line) =>
        {
            if (gen == Volatile.Read(ref runGeneration) && line.Contains("error", StringComparison.OrdinalIgnoreCase))
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (gen == Volatile.Read(ref runGeneration))
                        StatusLabel.Text = line;
                });
        };
        try
        {
            await runner.StartAsync(fastchess, args);
            running = true;
            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;
            standings.Clear();
            latestStandings = null;
            SprtBar.Status = null;
            SprtBar.IsVisible = false;
            SprtBar.Repaint();
            if (showCrosstable)
                RefreshCrosstable();
            gamesPlayed = 0;
            totalGames = 0;
            ResetWatchView();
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

    void EnqueueEvent(long gen, FastChessEvent ev)
    {
        if (gen != Volatile.Read(ref runGeneration))
            return;
        eventQueue.Enqueue((gen, ev));
        if (Interlocked.Exchange(ref drainScheduled, 1) == 0)
            MainThread.BeginInvokeOnMainThread(DrainEvents);
    }

    void DrainEvents()
    {
        try
        {
            var currentGen = Volatile.Read(ref runGeneration);
            // Coalesce bursty thinking updates per game within this batch so the
            // UI repaints once per frame instead of falling behind fastchess.
            var batch = new List<FastChessEvent>(32);
            Dictionary<int, int>? lastThinkingIndex = null;
            while (eventQueue.TryDequeue(out var item))
            {
                if (item.Gen != currentGen)
                    continue;
                if (item.Ev is ThinkingUpdate tu)
                {
                    lastThinkingIndex ??= new Dictionary<int, int>();
                    if (lastThinkingIndex.TryGetValue(tu.Game, out var idx))
                        batch[idx] = tu;
                    else
                    {
                        lastThinkingIndex[tu.Game] = batch.Count;
                        batch.Add(tu);
                    }
                }
                else
                {
                    batch.Add(item.Ev);
                }
            }
            if (batch.Count == 0)
                return;
            var boardDirty = false;
            var infoDirty = false;
            var gamesDirty = false;
            foreach (var ev in batch)
                HandleEvent(ev, ref boardDirty, ref infoDirty, ref gamesDirty);

            if (boardDirty)
                SyncWatchBoard();
            else if (infoDirty && watchedGameId is int wid && games.TryGetValue(wid, out var wg))
                SyncWatchInfo(wg);
            if (gamesDirty)
                RefreshGamesList();
        }
        finally
        {
            Interlocked.Exchange(ref drainScheduled, 0);
            if (!eventQueue.IsEmpty && Interlocked.Exchange(ref drainScheduled, 1) == 0)
                MainThread.BeginInvokeOnMainThread(DrainEvents);
        }
    }

    async Task StopRunnerAsync(string message)
    {
        // Bump generation + drop queued events BEFORE disposing so no stale
        // queued updates keep allocating UI work after Stop / Abort.
        Interlocked.Increment(ref runGeneration);
        eventQueue.Clear();
        var old = runner;
        runner = null;
        running = false;
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        StatusLabel.Text = message;
        if (old is not null)
        {
            try { await old.DisposeAsync(); } catch { }
        }
        eventQueue.Clear();
    }

    void HandleEvent(FastChessEvent ev, ref bool boardDirty, ref bool infoDirty, ref bool gamesDirty)
    {
        switch (ev)
        {
            case TournamentStarted t:
                totalGames = t.TotalGames;
                StatusLabel.Text = $"Tournament started: {t.TotalGames} games, concurrency {t.Concurrency}.";
                break;
            case GameStarted g:
                games[g.Game] = new TournamentGameState(g);
                var follow = autoFollow && (watchedGameId is not int w ||
                    !games.TryGetValue(w, out var current) || current.Finished);
                if (follow)
                {
                    watchedGameId = g.Game;
                    watchPly = null;
                    boardDirty = true;
                }
                gamesDirty = true;
                break;
            case MoveMade m:
                if (games.TryGetValue(m.Game, out var moved))
                {
                    moved.ApplyMove(m);
                    if (watchedGameId == m.Game)
                    {
                        // Keep a user-selected review ply while the game runs;
                        // only auto-follow (watchPly == null) advances with play.
                        boardDirty = true;
                    }
                    gamesDirty = true;
                }
                break;
            case ThinkingUpdate t:
                if (games.TryGetValue(t.Game, out var thinking))
                {
                    thinking.ApplyThinking(t);
                    if (watchedGameId == t.Game)
                        infoDirty = true;
                }
                break;
            case GameFinished f:
                if (games.TryGetValue(f.Game, out var finished))
                    finished.Finish(f);
                if (watchedGameId == f.Game)
                {
                    boardDirty = true;
                }
                gamesDirty = true;
                break;
            case GameAborted a:
                if (games.TryGetValue(a.Game, out var aborted))
                    aborted.Abort(a);
                if (watchedGameId == a.Game)
                {
                    boardDirty = true;
                }
                gamesDirty = true;
                break;
            case StandingsUpdate st:
                gamesPlayed = st.GamesPlayed;
                totalGames = st.TotalGames;
                latestStandings = st;
                SprtBar.Status = st.SprtEnabled ? st.Sprt : null;
                SprtBar.IsVisible = st.SprtEnabled && st.Sprt is not null;
                SprtBar.Theme = AppState.Themes.Current;
                SprtBar.Repaint();
                if (showCrosstable)
                    RefreshCrosstable();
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

    // --- live watch board ----------------------------------------------------

    void ClearGameButtons()
    {
        foreach (var btn in gameButtons.Values)
        {
            btn.Clicked -= OnGameRowClicked;
            // Detach from the visual tree BEFORE disconnecting the handler:
            // removing a handlerless child from a live Layout throws
            // "MauiContext should have been set on parent." on WinUI.
            GamesList.Children.Remove(btn);
            UiHelpers.DisconnectSubtree(btn);
        }
        gameButtons.Clear();
        emptyGamesLabel.IsVisible = true;
    }

    void ResetWatchView()
    {
        games.Clear();
        ClearGameButtons();
        watchedGameId = null;
        autoFollow = true;
        watchPly = null;
        lastWatchInfoTick = 0;
        OpenAnalysisButton.IsEnabled = false;
        watchVm.ResetAnalysis();
        WatchBoard.ClearAnnotations();
        watchVm.ApplyBoardState(ChessBoardState.Empty);
        watchVm.ApplyWatchInfo(null, null, 0, null, Array.Empty<string>());
        WatchTitleLabel.Text = "Live Watch";
        WatchOpeningLabel.Text = string.Empty;
        WatchOpeningLabel.IsVisible = false;
        WatchEvalLabel.Text = watchVm.EvalText;
        WatchEngineLabel.Text = "Start a tournament to watch live games.";
        ResetWatchBars();
        RefreshWatchNotation(null);
        RefreshGamesList();
        WatchBoard.Repaint();
        WatchEvalBar.Repaint();
        WatchEvalGraph.Repaint();
    }

    void OnGameRowClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: int id } && games.ContainsKey(id))
        {
            watchedGameId = id;
            watchPly = null;
            autoFollow = false;
            SyncWatchBoard();
            RefreshGamesList();
        }
    }

    void SyncWatchBoard()
    {
        if (watchedGameId is not int id || !games.TryGetValue(id, out var g))
        {
            ResetWatchView();
            return;
        }
        var shownPly = watchPly.HasValue ? Math.Clamp(watchPly.Value, 0, g.Moves.Count) : (int?)null;
        var atLive = shownPly is null || shownPly.Value >= g.Moves.Count;
        watchVm.ApplyBoardState(g.ToBoardState(shownPly));
        if (atLive)
        {
            watchVm.ApplyWatchInfo(g.LastEngine, g.LastScore, g.Depth, g.Nodes, g.LastPv, recordPlyEval: false);
        }
        else
        {
            var eval = shownPly!.Value > 0 && shownPly.Value - 1 < g.PlyEvals.Count
                ? g.PlyEvals[shownPly.Value - 1] : null;
            watchVm.ApplyWatchInfo(g.LastEngine, eval, 0, null, Array.Empty<string>(), recordPlyEval: false);
        }
        watchVm.SetPlyEvals(g.PlyEvals);
        lastWatchInfoTick = System.Diagnostics.Stopwatch.GetTimestamp();
        WatchTitleLabel.Text = !atLive
            ? $"Review · Game {g.GameId} · {g.White} vs {g.Black} · ply {shownPly}/{g.Moves.Count}"
            : g.Finished
                ? $"Game {g.GameId} · {g.White} vs {g.Black} · {g.Result}"
                : $"Live · Game {g.GameId} · {g.White} vs {g.Black}";
        var opening = watchVm.Opening;
        WatchOpeningLabel.Text = opening?.Label ?? string.Empty;
        WatchOpeningLabel.IsVisible = opening is not null;
        OpenAnalysisButton.IsEnabled = true;
        UpdateWatchBars(g);
        RefreshWatchNotation(g);
        WatchBoard.Repaint();
        WatchEvalBar.Repaint();
        WatchEvalGraph.Repaint();
    }

    void OnWatchGraphPlySelected(int ply)
    {
        if (watchedGameId is not int id || !games.TryGetValue(id, out var g))
            return;
        watchPly = ply <= 0 ? 0 : ply >= g.Moves.Count ? null : ply;
        SyncWatchBoard();
    }

    async void OnOpenInAnalysisClicked(object? sender, EventArgs e)
    {
        if (watchedGameId is not int id || !games.TryGetValue(id, out var g))
        {
            StatusLabel.Text = "No watched game to open.";
            return;
        }
        if (running)
        {
            var confirm = await DisplayAlertAsync("Open in Analysis",
                "Stop tournament and open this game on Main Board?", "Yes", "Cancel");
            if (!confirm)
                return;
            await StopRunnerAsync("Stopped to open game on Main Board.");
        }
        AppState.PendingAnalysisGame = new PendingAnalysisGame(
            g.StartFen,
            g.Moves.Select(m => m.Uci).ToArray(),
            g.PlyEvals.ToArray(),
            g.White,
            g.Black,
            g.Result);
        await Shell.Current.GoToAsync("//MainPage");
    }

    // Thinking updates arrive every ~200ms: only refresh eval/arrow labels and
    // canvas surfaces, never rebuild the board state or notation rows. Throttle
    // the UI refresh to ~1Hz so long soak runs stay responsive and flat.
    void SyncWatchInfo(TournamentGameState g)
    {
        if (watchedGameId != g.GameId)
            return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (lastWatchInfoTick != 0 &&
            (now - lastWatchInfoTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency < 1000)
            return;
        lastWatchInfoTick = now;
        watchVm.ApplyWatchInfo(g.LastEngine, g.LastScore, g.Depth, g.Nodes, g.LastPv, recordPlyEval: false);
        var topIsWhite = watchVm.Flipped;
        var whiteStats = g.WhiteTelemetry?.FormatBarText() ?? string.Empty;
        var blackStats = g.BlackTelemetry?.FormatBarText() ?? string.Empty;
        SetText(TopWatchStatsLabel, topIsWhite ? whiteStats : blackStats);
        SetText(BottomWatchStatsLabel, topIsWhite ? blackStats : whiteStats);
    }

    static void SetText(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    static void SetTextColor(Label label, Color color)
    {
        if (!Equals(label.TextColor, color)) label.TextColor = color;
    }

    void UpdateWatchBars(TournamentGameState? g)
    {
        if (g is null)
        {
            ResetWatchBars();
            return;
        }
        var mat = MaterialTracker.Compute(watchVm.State);
        var topIsWhite = watchVm.Flipped;
        var whiteStats = g.WhiteTelemetry?.FormatBarText() ?? string.Empty;
        var blackStats = g.BlackTelemetry?.FormatBarText() ?? string.Empty;
        if (topIsWhite)
        {
            SetText(TopWatchNameLabel, g.White);
            SetText(TopWatchCapturedLabel, MaterialTracker.CapturedGlyphs(mat.WhiteCaptured, false));
            SetText(TopWatchStatsLabel, whiteStats);
            SetText(TopWatchAdvLabel, mat.MaterialBalance > 0 ? $"+{mat.MaterialBalance}" : string.Empty);
            SetText(BottomWatchNameLabel, g.Black);
            SetText(BottomWatchCapturedLabel, MaterialTracker.CapturedGlyphs(mat.BlackCaptured, true));
            SetText(BottomWatchStatsLabel, blackStats);
            SetText(BottomWatchAdvLabel, mat.MaterialBalance < 0 ? $"+{-mat.MaterialBalance}" : string.Empty);
        }
        else
        {
            SetText(TopWatchNameLabel, g.Black);
            SetText(TopWatchCapturedLabel, MaterialTracker.CapturedGlyphs(mat.BlackCaptured, true));
            SetText(TopWatchStatsLabel, blackStats);
            SetText(TopWatchAdvLabel, mat.MaterialBalance < 0 ? $"+{-mat.MaterialBalance}" : string.Empty);
            SetText(BottomWatchNameLabel, g.White);
            SetText(BottomWatchCapturedLabel, MaterialTracker.CapturedGlyphs(mat.WhiteCaptured, false));
            SetText(BottomWatchStatsLabel, whiteStats);
            SetText(BottomWatchAdvLabel, mat.MaterialBalance > 0 ? $"+{mat.MaterialBalance}" : string.Empty);
        }
        SetText(TopWatchClockLabel, ClockText(topIsWhite ? g.Wtime : g.Btime));
        SetText(BottomWatchClockLabel, ClockText(topIsWhite ? g.Btime : g.Wtime));
        ApplyWatchBarColors(g, topIsWhite);
    }

    void ResetWatchBars()
    {
        SetText(TopWatchNameLabel, "Black");
        SetText(BottomWatchNameLabel, "White");
        SetText(TopWatchCapturedLabel, string.Empty);
        SetText(BottomWatchCapturedLabel, string.Empty);
        SetText(TopWatchStatsLabel, string.Empty);
        SetText(BottomWatchStatsLabel, string.Empty);
        SetText(TopWatchAdvLabel, string.Empty);
        SetText(BottomWatchAdvLabel, string.Empty);
        SetText(TopWatchClockLabel, "--:--");
        SetText(BottomWatchClockLabel, "--:--");
        ApplyWatchBarColors(null, false);
    }

    void ApplyWatchBarColors(TournamentGameState? g, bool topIsWhite)
    {
        var t = AppState.Themes.Current;
        var atLive = watchPly is null || g is null || watchPly >= g.Moves.Count;
        var sideToMove = watchVm.State.SideToMove;
        var topActive = g is { Finished: false } && atLive && sideToMove == (topIsWhite ? Side.White : Side.Black);
        var bottomActive = g is { Finished: false } && atLive && !topActive;

        if (watchBrushTheme != t.Name || watchBorderBrush is null)
        {
            watchBrushTheme = t.Name;
            watchBorderBrush = new SolidColorBrush(Color.FromArgb(t.Border));
        }

        // Theme/flip-only styling: only touch these controls when it changes.
        if (!watchStyleValid || watchStyleTheme != t.Name || watchStyleTopIsWhite != topIsWhite)
        {
            watchStyleValid = true;
            watchStyleTheme = t.Name;
            watchStyleTopIsWhite = topIsWhite;
            var border = watchBorderBrush;
            var panel = Color.FromArgb(t.Panel);
            var card = Color.FromArgb(t.Card);
            var text = Color.FromArgb(t.Text);
            var muted = Color.FromArgb(t.Muted);
            foreach (var bar in new[] { TopWatchBar, BottomWatchBar })
            {
                if (!Equals(bar.BackgroundColor, panel)) bar.BackgroundColor = panel;
                if (!ReferenceEquals(bar.Stroke, border)) bar.Stroke = border;
            }
            SetTextColor(TopWatchNameLabel, text);
            SetTextColor(BottomWatchNameLabel, text);
            SetTextColor(TopWatchCapturedLabel, muted);
            SetTextColor(BottomWatchCapturedLabel, muted);
            SetTextColor(TopWatchStatsLabel, muted);
            SetTextColor(BottomWatchStatsLabel, muted);
            var accentColor = Color.FromArgb(t.Accent);
            SetTextColor(TopWatchAdvLabel, accentColor);
            SetTextColor(BottomWatchAdvLabel, accentColor);
            foreach (var badge in new[] { TopWatchColorBadge, BottomWatchColorBadge })
                if (!ReferenceEquals(badge.Stroke, border)) badge.Stroke = border;
            TopWatchColorLabel.Text = topIsWhite ? "♔" : "♚";
            BottomWatchColorLabel.Text = topIsWhite ? "♚" : "♔";
            TopWatchColorBadge.BackgroundColor = Color.FromArgb(topIsWhite ? t.EvalWhite : t.EvalBlack);
            TopWatchColorLabel.TextColor = Color.FromArgb(topIsWhite ? t.EvalBlack : t.EvalWhite);
            BottomWatchColorBadge.BackgroundColor = Color.FromArgb(topIsWhite ? t.EvalBlack : t.EvalWhite);
            BottomWatchColorLabel.TextColor = Color.FromArgb(topIsWhite ? t.EvalWhite : t.EvalBlack);
            foreach (var clock in new[] { TopWatchClockCard, BottomWatchClockCard })
            {
                if (!Equals(clock.BackgroundColor, card)) clock.BackgroundColor = card;
                if (!ReferenceEquals(clock.Stroke, border)) clock.Stroke = border;
            }
            SetTextColor(TopWatchClockLabel, text);
            SetTextColor(BottomWatchClockLabel, text);
        }

        if (g is not null && watchBarColorsValid && watchBarTheme == t.Name &&
            watchBarTopIsWhite == topIsWhite && watchBarTopActive == topActive && watchBarBottomActive == bottomActive)
            return;
        watchBarColorsValid = g is not null;
        watchBarTheme = t.Name;
        watchBarTopIsWhite = topIsWhite;
        watchBarTopActive = topActive;
        watchBarBottomActive = bottomActive;

        var topThickness = topActive ? 2.5 : 1;
        if (TopWatchClockCard.StrokeThickness != topThickness) TopWatchClockCard.StrokeThickness = topThickness;
        var bottomThickness = bottomActive ? 2.5 : 1;
        if (BottomWatchClockCard.StrokeThickness != bottomThickness) BottomWatchClockCard.StrokeThickness = bottomThickness;
    }

    void RefreshWatchNotation(TournamentGameState? g)
    {
        var t = AppState.Themes.Current;
        var emptyText = g is null ? "No game selected yet." : "No moves yet.";
        var rows = g is null || g.Moves.Count == 0
            ? Array.Empty<MovePairRow>()
            : MovePairRow.Build(g.StartFen, g.History);
        var activePly = g is null ? 0 : (watchPly ?? g.Moves.Count);
        watchNotationPool.Sync(rows, activePly, t, emptyText);
        if (g is not null && g.Moves.Count > 0 && watchPly is null)
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (lastNotationScrollTick == 0 ||
                (now - lastNotationScrollTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= 400)
            {
                lastNotationScrollTick = now;
                Dispatcher.Dispatch(async () =>
                {
                    try { await WatchNotationScroll.ScrollToAsync(0, WatchNotationScroll.ContentSize.Height, false); } catch { }
                });
            }
        }
    }

    void OnWatchNotationCellClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: int ply })
            OnWatchGraphPlySelected(ply);
    }

    void RefreshGamesList()
    {
        var t = AppState.Themes.Current;
        var muted = Color.FromArgb(t.Muted);
        var card = Color.FromArgb(t.Card);
        var text = Color.FromArgb(t.Text);
        var accent = Color.FromArgb(t.Accent);
        var accentText = Color.FromArgb(t.AccentText);

        if (!Equals(emptyGamesLabel.TextColor, muted)) emptyGamesLabel.TextColor = muted;
        if (emptyGamesLabel.IsVisible != (games.Count == 0)) emptyGamesLabel.IsVisible = games.Count == 0;
        if (games.Count == 0)
            return;

        foreach (var g in games.Values.OrderBy(g => g.GameId))
        {
            var selected = watchedGameId == g.GameId;
            var label = g.Finished
                ? $"#{g.GameId} {g.White} vs {g.Black} · {g.Moves.Count} plies · {g.Result}"
                : $"● #{g.GameId} {g.White} vs {g.Black} · live ply {g.Moves.Count}";
            if (!gameButtons.TryGetValue(g.GameId, out var btn))
            {
                btn = new Button
                {
                    FontSize = 11,
                    HeightRequest = 28,
                    MinimumHeightRequest = 28,
                    Padding = new Thickness(8, 0),
                    CornerRadius = 6,
                    HorizontalOptions = LayoutOptions.Fill,
                    LineBreakMode = LineBreakMode.TailTruncation,
                    CommandParameter = g.GameId,
                };
                btn.Clicked += OnGameRowClicked;
                gameButtons[g.GameId] = btn;
                GamesList.Children.Add(btn);
            }
            if (btn.Text != label) btn.Text = label;
            var bg = selected ? accent : card;
            if (!Equals(btn.BackgroundColor, bg)) btn.BackgroundColor = bg;
            var fg = selected ? accentText : g.Finished ? muted : text;
            if (!Equals(btn.TextColor, fg)) btn.TextColor = fg;
        }
    }

    // --- standings / crosstable / SPRT -------------------------------------

    void OnShowStandingsClicked(object? sender, EventArgs e)
    {
        showCrosstable = false;
        ApplyStandingsMode();
    }

    void OnShowCrosstableClicked(object? sender, EventArgs e)
    {
        showCrosstable = true;
        RefreshCrosstable();
        ApplyStandingsMode();
    }

    void ApplyStandingsMode()
    {
        if (StandingsList is null || CrosstableScroll is null)
            return;
        StandingsList.IsVisible = !showCrosstable;
        CrosstableScroll.IsVisible = showCrosstable;
        var t = AppState.Themes.Current;
        StandingsHeaderLabel.Text = showCrosstable ? "Crosstable" : "Standings";
        StandingsToggleButton.BackgroundColor = Color.FromArgb(showCrosstable ? t.Card : t.Accent);
        StandingsToggleButton.TextColor = Color.FromArgb(showCrosstable ? t.Text : t.AccentText);
        CrosstableToggleButton.BackgroundColor = Color.FromArgb(showCrosstable ? t.Accent : t.Card);
        CrosstableToggleButton.TextColor = Color.FromArgb(showCrosstable ? t.AccentText : t.Text);
    }

    void RefreshCrosstable()
    {
        if (CrosstableHost is null)
            return;
        var t = AppState.Themes.Current;
        var panel = Color.FromArgb(t.Panel);
        var card = Color.FromArgb(t.Card);
        var border = new SolidColorBrush(Color.FromArgb(t.Border));
        var text = Color.FromArgb(t.Text);
        var muted = Color.FromArgb(t.Muted);
        var accent = Color.FromArgb(t.Accent);
        UiHelpers.DisconnectAndClear(CrosstableHost);
        if (latestStandings is null)
        {
            CrosstableHost.Children.Add(new Label
            {
                Text = "No standings yet.",
                FontSize = 11,
                TextColor = muted,
                Padding = new Thickness(2, 3),
            });
            return;
        }
        var ct = CrosstableModel.Build(latestStandings);
        if (ct.Rows.Count == 0)
        {
            CrosstableHost.Children.Add(new Label
            {
                Text = "No engines in standings.",
                FontSize = 11,
                TextColor = muted,
                Padding = new Thickness(2, 3),
            });
            return;
        }
        var grid = new Grid { ColumnSpacing = 2, RowSpacing = 2 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(96)));
        foreach (var _ in ct.Engines)
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(92)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var _ in ct.Rows)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        grid.Add(new Label
        {
            Text = "Engine",
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            TextColor = muted,
            VerticalOptions = LayoutOptions.Center,
            Padding = new Thickness(2, 2),
        }, 0, 0);
        for (var c = 0; c < ct.Engines.Count; c++)
        {
            grid.Add(new Label
            {
                Text = ct.Engines[c],
                FontSize = 10,
                FontAttributes = FontAttributes.Bold,
                TextColor = text,
                HorizontalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation,
                VerticalOptions = LayoutOptions.Center,
                Padding = new Thickness(2, 2),
            }, c + 1, 0);
        }
        for (var r = 0; r < ct.Rows.Count; r++)
        {
            var row = ct.Rows[r];
            grid.Add(new Label
            {
                Text = $"{row.Rank}. {row.Engine}",
                FontSize = 10,
                FontFamily = "Consolas",
                TextColor = text,
                LineBreakMode = LineBreakMode.TailTruncation,
                VerticalOptions = LayoutOptions.Center,
                Padding = new Thickness(2, 2),
            }, 0, r + 1);
            for (var c = 0; c < row.Cells.Count; c++)
            {
                var cell = row.Cells[c];
                var label = cell.Diagonal
                    ? "—"
                    : cell.Played
                        ? $"{cell.Text}\n{cell.PointsText}"
                        : "·";
                var cellBorder = new Border
                {
                    StrokeThickness = 1,
                    Stroke = cell.Diagonal ? border : new SolidColorBrush(Color.FromArgb(t.Border)),
                    BackgroundColor = cell.Diagonal ? panel : card,
                    StrokeShape = new RoundRectangle { CornerRadius = 5 },
                    Padding = new Thickness(2, 3),
                    Content = new Label
                    {
                        Text = label,
                        FontSize = 9.5,
                        FontFamily = "Consolas",
                        TextColor = cell.Diagonal || !cell.Played ? muted : cell.Points > 0.5 ? accent : text,
                        HorizontalTextAlignment = TextAlignment.Center,
                        HorizontalOptions = LayoutOptions.Center,
                    },
                };
                grid.Add(cellBorder, c + 1, r + 1);
            }
        }
        CrosstableHost.Children.Add(grid);
    }

    static string ClockText(long? ms)
    {
        if (ms is null) return "--:--";
        var s = Math.Max(0, ms.Value) / 1000;
        return $"{s / 60}:{s % 60:D2}";
    }
}
