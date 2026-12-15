using FastChessGui.Services;
using FastChessGui.Session;
using FastChessGui.Themes;
using FastChessGui.ViewModels;

namespace FastChessGui;

public partial class MainPage : ContentPage
{
    const string StartPos = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    readonly MainViewModel vm;
    readonly EngineRegistry registry = AppState.Registry;
    FastChessSession? session;
    IDispatcherTimer? clockTimer;
    readonly SoundService sounds = new();
    readonly System.Text.StringBuilder console = new();

    bool sessionReady;
    bool consoleVisible;
    bool keysHooked;
    int lastHistoryCount;
    bool analysisOn;
    bool analysisLoaded;
    bool playLoaded;
    bool watchOn;
    bool watchALoaded;
    bool watchBLoaded;
    bool watchThinking;
    bool autoReply;
    bool engineThinking;
    bool localGameOver;
    bool clockRunning;
    int whiteMs = 300_000;
    int blackMs = 300_000;
    List<string> historyItems = new();

    public MainPage()
    {
        InitializeComponent();
        vm = new MainViewModel(AppState.Themes);
        BindingContext = vm;
        Board.ViewModel = vm;
        EvalBar.ViewModel = vm;
        Board.SquareTapped += OnSquareTapped;
        Board.MoveDropped += OnMoveDropped;

        ThemePicker.ItemsSource = vm.Themes.Available.Select(t => t.Name).ToList();
        ThemePicker.SelectedItem = vm.Theme.Name;
        MultiPvPicker.ItemsSource = new[] { "1", "2", "3", "4" };
        MultiPvPicker.SelectedIndex = 0;

        vm.Themes.Changed += (_, _) => ApplyTheme();
        vm.PropertyChanged += (_, e) => SyncLabel(e.PropertyName);

        ApplyTheme();
        SyncAllLabels();
    }

    bool windowHooked;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!windowHooked && Window is not null)
        {
            Window.Destroying += OnWindowDestroying;
            windowHooked = true;
        }
        RefreshEngines();
        if (clockTimer is null)
        {
            clockTimer = Dispatcher.CreateTimer();
            clockTimer.Interval = TimeSpan.FromSeconds(1);
            clockTimer.Tick += (_, _) => TickClock();
            clockTimer.Start();
        }
        if (session is null)
            await InitSessionAsync();
        HookKeyboard();
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        HookKeyboard();
    }

#if WINDOWS
    void HookKeyboard()
    {
        if (keysHooked || Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement el)
            return;
        keysHooked = true;
        void Add(Windows.System.VirtualKey key, Action action)
        {
            var accel = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = key };
            accel.Invoked += (_, e) => { e.Handled = true; action(); };
            el.KeyboardAccelerators.Add(accel);
        }
        Add(Windows.System.VirtualKey.F, FlipBoard);
        Add(Windows.System.VirtualKey.Left, () => ScrubTo(vm.ViewingPly - 1));
        Add(Windows.System.VirtualKey.Right, () => ScrubTo(vm.ViewingPly + 1));
        Add(Windows.System.VirtualKey.Home, () => ScrubTo(0));
        Add(Windows.System.VirtualKey.End, () => ScrubTo(vm.History.Count));
    }
#else
    void HookKeyboard() { }
#endif

    // --- setup -------------------------------------------------------------

    async Task InitSessionAsync()
    {
        var path = FastChessLocator.Find();
        if (path is null)
        {
            vm.SetStatus("fastchess.exe not found — set FASTCHESS_PATH or build the fork (--gui).");
            SyncAllLabels();
            return;
        }
        var s = new FastChessSession();
        s.StateChanged += (_, st) => MainThread.BeginInvokeOnMainThread(() =>
        {
            var beforePieces = vm.State.PieceCount();
            var grew = st.History.Count > lastHistoryCount;
            vm.ApplyBoardState(st);
            lastHistoryCount = st.History.Count;
            RefreshHistory();
            Board.InvalidateSurface();
            EvalBar.InvalidateSurface();
            SyncAllLabels();
            if (st.GameOver) clockRunning = false;
            if (grew)
            {
                var afterPieces = vm.State.PieceCount();
                if (st.GameOver) sounds.PlayEnd();
                else if (st.InCheck) sounds.PlayCheck();
                else if (afterPieces < beforePieces) sounds.PlayCapture();
                else sounds.PlayMove();
            }
        });
        s.RawLineReceived += (_, line) => MainThread.BeginInvokeOnMainThread(() => AppendConsole(line));
        s.EngineInfoReceived += (_, info) => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (info.Engine == "analysis") vm.UpdateAnalysis(info);
            else vm.ApplyPlayInfo(info);
            EvalBar.InvalidateSurface();
            SyncAllLabels();
        });
        s.BestMoveReceived += (_, bm) => MainThread.BeginInvokeOnMainThread(async () => await HandleBestMoveAsync(bm));
        try
        {
            await s.StartAsync(path);
            session = s;
            await s.SetPositionAsync();
            sessionReady = true;
            clockRunning = true;
            vm.SetStatus("Connected to fastchess --gui.");
            SyncAllLabels();
        }
        catch (Exception ex)
        {
            await s.DisposeAsync();
            vm.SetStatus($"fastchess --gui failed: {ex.Message}");
            SyncAllLabels();
        }
    }

    void RefreshEngines()
    {
        registry.Reload();
        var names = registry.Engines.Select(e => e.Name).ToList();
        var current = EnginePicker.SelectedItem as string;
        EnginePicker.ItemsSource = names;
        if (current is not null && names.Contains(current))
            EnginePicker.SelectedItem = current;
        else if (names.Count > 0)
            EnginePicker.SelectedIndex = 0;
        var opp = OpponentPicker.SelectedItem as string;
        OpponentPicker.ItemsSource = names;
        if (opp is not null && names.Contains(opp))
            OpponentPicker.SelectedItem = opp;
        else if (names.Count > 1)
            OpponentPicker.SelectedIndex = 1;
        else if (names.Count > 0)
            OpponentPicker.SelectedIndex = 0;
    }

    void ApplyTheme()
    {
        var t = vm.Theme;
        Root.BackgroundColor = Color.FromArgb(t.Background);
        EvalLabel.TextColor = Color.FromArgb(t.Accent);
        EngineLabel.TextColor = Color.FromArgb(t.Muted);
        AnalysisLabel.TextColor = Color.FromArgb(t.Text);
        GameLabel.TextColor = Color.FromArgb(t.Text);
        HistoryList.BackgroundColor = Color.FromArgb(t.Panel);
        ScoreLabel.TextColor = Color.FromArgb(t.Text);
        FooterLabel.TextColor = Color.FromArgb(t.Muted);
        WhiteClockLabel.TextColor = Color.FromArgb(t.Text);
        BlackClockLabel.TextColor = Color.FromArgb(t.Text);
        AutoReplyLabel.TextColor = Color.FromArgb(t.Text);
        foreach (var b in new[] { NewButton, FlipButton, EnginesButton, TournamentButton, AnalyzeButton, EngineMoveButton, MoveNowButton,
                     ConsoleButton, SoundButton, WatchButton, LiveButton, TakebackButton, ResignButton, OpenPgnButton, SavePgnButton, CopyFenButton, SetFenButton })
        {
            b.BackgroundColor = Color.FromArgb(t.Card);
            b.TextColor = Color.FromArgb(t.Text);
        }
        NewButton.BackgroundColor = Color.FromArgb(t.Accent);
        NewButton.TextColor = Color.FromArgb(t.AccentText);
        if (watchOn)
        {
            WatchButton.BackgroundColor = Color.FromArgb(t.Accent);
            WatchButton.TextColor = Color.FromArgb(t.AccentText);
        }
        AnalyzeButton.BackgroundColor = Color.FromArgb(analysisOn ? t.Accent : t.Card);
        AnalyzeButton.TextColor = Color.FromArgb(analysisOn ? t.AccentText : t.Text);
        foreach (var p in new[] { EnginePicker, OpponentPicker, MultiPvPicker, ThemePicker })
        {
            p.BackgroundColor = Color.FromArgb(t.Card);
            p.TextColor = Color.FromArgb(t.Text);
        }
        FenEntry.BackgroundColor = Color.FromArgb(t.Card);
        FenEntry.TextColor = Color.FromArgb(t.Text);
        ConsoleDock.BackgroundColor = Color.FromArgb(t.Panel);
        ConsoleLabel.TextColor = Color.FromArgb(t.Text);
        Board.InvalidateSurface();
        EvalBar.InvalidateSurface();
    }

    void AppendConsole(string line)
    {
        console.AppendLine(line);
        if (console.Length > 24000)
            console.Remove(0, console.Length - 24000);
        ConsoleLabel.Text = console.ToString();
        try { _ = ConsoleScroll.ScrollToAsync(0, ConsoleScroll.ContentSize.Height, false); } catch { }
    }

    void OnConsoleClicked(object? sender, EventArgs e)
    {
        consoleVisible = !consoleVisible;
        ConsoleDock.IsVisible = consoleVisible;
        ConsoleButton.Text = consoleVisible ? "Hide console" : "Console";
    }

    void OnSoundClicked(object? sender, EventArgs e)
    {
        sounds.Muted = !sounds.Muted;
        SoundButton.Text = sounds.Muted ? "Sound: Off" : "Sound: On";
        vm.SetStatus(sounds.Muted ? "Sounds muted." : "Sounds on.");
    }

    void SyncAllLabels()
    {
        EvalLabel.Text = vm.EvalText;
        EngineLabel.Text = vm.EngineText;
        AnalysisLabel.Text = vm.AnalysisText;
        ScoreLabel.Text = vm.ScoreText;
        FooterLabel.Text = vm.StatusText;
        UpdateClocks();
    }

    void SyncLabel(string? name)
    {
        switch (name)
        {
            case nameof(MainViewModel.EvalText): EvalLabel.Text = vm.EvalText; break;
            case nameof(MainViewModel.EngineText): EngineLabel.Text = vm.EngineText; break;
            case nameof(MainViewModel.AnalysisText): AnalysisLabel.Text = vm.AnalysisText; break;
            case nameof(MainViewModel.ScoreText): ScoreLabel.Text = vm.ScoreText; break;
            case nameof(MainViewModel.StatusText): FooterLabel.Text = vm.StatusText; break;
            case nameof(MainViewModel.Selected):
            case nameof(MainViewModel.State):
                Board.InvalidateSurface();
                break;
        }
    }

    void RefreshHistory()
    {
        historyItems = vm.History.Select((h, i) =>
            $"{i / 2 + 1}{(i % 2 == 0 ? ". " : "... ")}{h.San}").ToList();
        HistoryList.ItemsSource = historyItems;
        HistoryList.SelectedItem = null;
        GameLabel.Text = vm.GameOver
            ? $"Game over: {vm.Result} ({vm.Termination})"
            : vm.IsViewingHistory ? $"History — ply {vm.ViewingPly}/{vm.History.Count}" : "Game";
    }

    // --- board interaction ---------------------------------------------------

    void OnSquareTapped(string square)
    {
        if (!CanPlay() || vm.Selected is null)
        {
            if (CanPlay() && vm.LegalMoves.Any(m => m.StartsWith(square, StringComparison.Ordinal)))
                vm.SelectSquare(square);
            Board.InvalidateSurface();
            return;
        }
        if (square == vm.Selected)
        {
            vm.SelectSquare(null);
            Board.InvalidateSurface();
            return;
        }
        if (vm.LegalMoves.Any(m => m.Length >= 4 && m.StartsWith(vm.Selected, StringComparison.Ordinal) &&
                                   m.Substring(2, 2) == square))
        {
            var from = vm.Selected;
            _ = TryHumanMoveAsync(from, square);
            return;
        }
        if (vm.LegalMoves.Any(m => m.StartsWith(square, StringComparison.Ordinal)))
            vm.SelectSquare(square);
        else
            vm.SelectSquare(null);
        Board.InvalidateSurface();
    }

    void OnMoveDropped(string from, string to) => _ = TryHumanMoveAsync(from, to);

    bool CanPlay()
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return false; }
        if (vm.IsViewingHistory) { vm.SetStatus("Viewing history — press Live to move."); return false; }
        if (vm.GameOver || localGameOver) { vm.SetStatus("Game over — start a new game."); return false; }
        if (watchOn) { vm.SetStatus("Engine watch is running — stop the watch to play."); return false; }
        if (engineThinking) { vm.SetStatus("Engine is thinking…"); return false; }
        return true;
    }

    void OnWindowDestroying(object? sender, EventArgs e)
    {
        try { clockTimer?.Stop(); } catch { }
        if (session is not null)
        {
            try { session.DisposeAsync().AsTask().Wait(2500); } catch { }
            session = null;
            sessionReady = false;
        }
    }

    // Stop any running play search / watch match before changing position or
    // starting a new game. Clears flags BEFORE stop so stale bestmove events
    // (emitted by engine_stop) are ignored by HandleBestMoveAsync.
    async Task StopActivePlayAndWatchAsync()
    {
        if (session is null || !sessionReady)
        {
            engineThinking = false;
            watchOn = false;
            watchThinking = false;
            return;
        }
        if (engineThinking)
        {
            engineThinking = false;
            try { await session.EngineStopAsync("play"); } catch { }
        }
        if (watchOn || watchThinking)
        {
            watchOn = false;
            watchThinking = false;
            WatchButton.Text = "Watch";
            ApplyTheme();
            try { if (watchALoaded) await session.EngineStopAsync("engineA"); } catch { }
            try { if (watchBLoaded) await session.EngineStopAsync("engineB"); } catch { }
        }
    }

    async Task TryHumanMoveAsync(string from, string to)
    {
        if (!CanPlay()) { Board.InvalidateSurface(); return; }
        var candidates = vm.LegalMoves.Where(m => m.StartsWith(from + to, StringComparison.Ordinal)).ToList();
        if (candidates.Count == 0)
        {
            vm.SelectSquare(null);
            vm.SetStatus($"Illegal move: {from}{to}");
            Board.InvalidateSurface();
            return;
        }
        var uci = from + to;
        if (candidates.Any(m => m.Length == 5))
        {
            var choice = await DisplayActionSheet("Promote to", "Cancel", null, "Queen", "Rook", "Bishop", "Knight");
            if (string.IsNullOrEmpty(choice) || choice == "Cancel")
            {
                vm.SelectSquare(null);
                Board.InvalidateSurface();
                return;
            }
            uci += choice switch { "Rook" => "r", "Bishop" => "b", "Knight" => "n", _ => "q" };
        }
        vm.SelectSquare(null);
        try
        {
            await session!.ApplyMoveAsync(uci);
            Board.InvalidateSurface();
            if (analysisOn) await RestartAnalysisAsync();
            if (autoReply && !vm.GameOver && !localGameOver)
                await EngineMoveAsync();
        }
        catch (Exception ex)
        {
            vm.SetStatus(ex.Message);
            Board.InvalidateSurface();
        }
    }

    // --- engine play / analysis ---------------------------------------------

    async Task<bool> EnsureEngineLoadedAsync(string engineId, bool analysis)
    {
        if (session is null) return false;
        if (analysis ? analysisLoaded : playLoaded) return true;
        if (EnginePicker.SelectedItem is not string name || registry.Find(name) is not { } rec)
        {
            vm.SetStatus("No engine selected — add one in Engines.");
            return false;
        }
        if (!File.Exists(rec.Path))
        {
            vm.SetStatus($"Engine executable not found: {rec.Path}");
            return false;
        }
        try
        {
            var opts = rec.Options?.ToDictionary(kv => kv.Key, kv => kv.Value);
            await session.EngineLoadAsync(engineId, rec.Path, rec.Args, rec.Name, rec.Dir, opts);
            await session.EngineNewGameAsync(engineId);
            if (analysis) analysisLoaded = true; else playLoaded = true;
            return true;
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Engine load failed: {ex.Message}");
            return false;
        }
    }

    int SelectedMultiPv() => int.TryParse(MultiPvPicker.SelectedItem as string, out var n) ? n : 1;

    async void OnAnalyzeClicked(object? sender, EventArgs e)
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return; }
        if (analysisOn)
        {
            analysisOn = false;
            AnalyzeButton.Text = "Analyze";
            ApplyTheme();
            try { await session.EngineStopAsync("analysis"); } catch { }
            vm.SetStatus("Analysis stopped.");
            return;
        }
        if (!await EnsureEngineLoadedAsync("analysis", analysis: true)) return;
        try
        {
            analysisOn = true;
            AnalyzeButton.Text = "Stop analysis";
            ApplyTheme();
            vm.ResetAnalysis();
            await session.EngineGoAsync("analysis", infinite: true, multiPv: SelectedMultiPv());
            vm.SetStatus($"Analyzing with MultiPV {SelectedMultiPv()}…");
        }
        catch (Exception ex)
        {
            analysisOn = false;
            AnalyzeButton.Text = "Analyze";
            vm.SetStatus(ex.Message);
        }
    }

    async Task RestartAnalysisAsync()
    {
        if (!analysisOn || session is null || !analysisLoaded) return;
        try
        {
            await session.EngineStopAsync("analysis");
            vm.ResetAnalysis();
            await session.EngineGoAsync("analysis", infinite: true, multiPv: SelectedMultiPv());
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Analysis error: {ex.Message}");
        }
    }

    async void OnMultiPvChanged(object? sender, EventArgs e)
    {
        if (analysisOn) await RestartAnalysisAsync();
    }

    async void OnEnginePicked(object? sender, EventArgs e)
    {
        if (!sessionReady || session is null) return;
        if (watchOn)
            await StopWatchAsync("Engine changed.");
        if (analysisOn)
        {
            analysisOn = false;
            AnalyzeButton.Text = "Analyze";
            try { await session.EngineStopAsync("analysis"); } catch { }
        }
        try
        {
            if (analysisLoaded) { await session.EngineUnloadAsync("analysis"); analysisLoaded = false; }
            if (playLoaded) { await session.EngineUnloadAsync("play"); playLoaded = false; }
            if (watchALoaded) { await session.EngineUnloadAsync("engineA"); watchALoaded = false; }
        }
        catch { }
        vm.SetStatus(EnginePicker.SelectedItem is string n ? $"Engine: {n}" : "No engine selected.");
    }

    async void OnOpponentPicked(object? sender, EventArgs e)
    {
        if (!sessionReady || session is null) return;
        if (watchOn)
            await StopWatchAsync("Opponent changed.");
        try
        {
            if (watchBLoaded) { await session.EngineUnloadAsync("engineB"); watchBLoaded = false; }
        }
        catch { }
        vm.SetStatus(OpponentPicker.SelectedItem is string n ? $"Opponent: {n}" : "No opponent selected.");
    }

    void OnAutoReplyToggled(object? sender, ToggledEventArgs e)
    {
        autoReply = e.Value;
        vm.SetStatus(autoReply ? "Auto engine reply is on." : "Auto engine reply is off.");
    }

    async void OnEngineMoveClicked(object? sender, EventArgs e) => await EngineMoveAsync();

    async Task EngineMoveAsync()
    {
        if (!CanPlay() || engineThinking || session is null) return;
        if (!await EnsureEngineLoadedAsync("play", analysis: false)) return;
        engineThinking = true;
        vm.SetStatus("Engine thinking…");
        try
        {
            await session.EngineGoAsync("play", movetimeMs: 1000);
        }
        catch (Exception ex)
        {
            engineThinking = false;
            vm.SetStatus($"Engine error: {ex.Message}");
        }
    }

    async void OnMoveNowClicked(object? sender, EventArgs e)
    {
        if (session is null || !engineThinking) { vm.SetStatus("Engine is not thinking."); return; }
        try { await session.EngineStopAsync("play"); }
        catch (Exception ex) { vm.SetStatus(ex.Message); }
    }

    async Task HandleBestMoveAsync(BestMove bm)
    {
        if (bm.Engine is "engineA" or "engineB")
        {
            watchThinking = false;
            if (!watchOn || !bm.Ok || string.IsNullOrWhiteSpace(bm.Move) || session is null)
                return;
            try
            {
                await session.ApplyMoveAsync(bm.Move);
                if (watchOn && !vm.GameOver)
                    await WatchNextAsync();
                else if (vm.GameOver)
                    await StopWatchAsync("Game finished.");
            }
            catch (Exception ex)
            {
                await StopWatchAsync($"Watch error: {ex.Message}");
            }
            return;
        }
        if (bm.Engine != "play")
            return;
        if (!engineThinking)
            return; // stale bestmove from a stopped search (reset/resign)
        engineThinking = false;
        if (!bm.Ok || string.IsNullOrWhiteSpace(bm.Move) || session is null || localGameOver)
            return;
        try
        {
            await session.ApplyMoveAsync(bm.Move);
            vm.SetStatus($"Engine played {bm.Move}.");
            if (analysisOn) await RestartAnalysisAsync();
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Engine move rejected: {ex.Message}");
        }
    }

    async Task<bool> EnsureWatchEngineAsync(string engineId, bool first)
    {
        if (session is null) return false;
        if (first ? watchALoaded : watchBLoaded) return true;
        var picker = first ? EnginePicker : OpponentPicker;
        if (picker.SelectedItem is not string name || registry.Find(name) is not { } rec)
        {
            vm.SetStatus("Select both engines for the watch match.");
            return false;
        }
        if (!File.Exists(rec.Path))
        {
            vm.SetStatus($"Engine executable not found: {rec.Path}");
            return false;
        }
        try
        {
            var opts = rec.Options?.ToDictionary(kv => kv.Key, kv => kv.Value);
            await session.EngineLoadAsync(engineId, rec.Path, rec.Args, rec.Name, rec.Dir, opts);
            await session.EngineNewGameAsync(engineId);
            if (first) watchALoaded = true; else watchBLoaded = true;
            return true;
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Watch engine load failed: {ex.Message}");
            return false;
        }
    }

    async void OnWatchClicked(object? sender, EventArgs e)
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return; }
        if (watchOn)
        {
            await StopWatchAsync("Stopped watching.");
            return;
        }
        if (EnginePicker.SelectedItem is not string white || OpponentPicker.SelectedItem is not string black)
        {
            vm.SetStatus("Select engines for both sides first.");
            return;
        }
        if (!await EnsureWatchEngineAsync("engineA", first: true)) return;
        if (!await EnsureWatchEngineAsync("engineB", first: false)) return;
        try
        {
            await session.EngineNewGameAsync("engineA");
            await session.EngineNewGameAsync("engineB");
            await session.SetPositionAsync();
            localGameOver = false;
            clockRunning = false;
            watchOn = true;
            WatchButton.Text = "Stop watch";
            ApplyTheme();
            vm.SetStatus($"Watching {white} (White) vs {black} (Black)…");
            await WatchNextAsync();
        }
        catch (Exception ex)
        {
            await StopWatchAsync($"Watch failed: {ex.Message}");
        }
    }

    async Task WatchNextAsync()
    {
        if (!watchOn || session is null || vm.GameOver || watchThinking)
            return;
        var engineId = vm.State.SideToMove == Models.Side.White ? "engineA" : "engineB";
        watchThinking = true;
        try
        {
            await session.EngineGoAsync(engineId, movetimeMs: 500);
        }
        catch (Exception ex)
        {
            watchThinking = false;
            await StopWatchAsync($"Watch error: {ex.Message}");
        }
    }

    async Task StopWatchAsync(string message)
    {
        watchOn = false;
        watchThinking = false;
        WatchButton.Text = "Watch";
        ApplyTheme();
        if (session is not null && sessionReady)
        {
            try { if (watchALoaded) await session.EngineStopAsync("engineA"); } catch { }
            try { if (watchBLoaded) await session.EngineStopAsync("engineB"); } catch { }
        }
        vm.SetStatus(message);
    }

    // --- toolbar / history / files ------------------------------------------

    async void OnNewClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        try
        {
            await StopActivePlayAndWatchAsync();
            await session.SetPositionAsync();
            localGameOver = false;
            clockRunning = true;
            whiteMs = blackMs = 300_000;
            vm.ResetAnalysis();
            if (playLoaded) await session.EngineNewGameAsync("play");
            if (analysisOn) await RestartAnalysisAsync();
            vm.SetStatus("New game.");
            UpdateClocks();
        }
        catch (Exception ex) { vm.SetStatus(ex.Message); }
    }

    void FlipBoard()
    {
        vm.Flip();
        Board.InvalidateSurface();
    }

    void OnFlipClicked(object? sender, EventArgs e) => FlipBoard();

    void ScrubTo(int ply)
    {
        if (vm.BoardState is null) return;
        vm.ShowPly(ply);
        RefreshHistory();
        Board.InvalidateSurface();
    }

    async void OnEnginesClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(EnginesPage));
    }

    async void OnTournamentClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(TournamentPage));
    }

    void OnHistorySelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not string item) return;
        var idx = historyItems.IndexOf(item);
        if (idx >= 0)
        {
            vm.ShowPly(idx + 1);
            RefreshHistory();
            Board.InvalidateSurface();
        }
    }

    void OnLiveClicked(object? sender, EventArgs e) => ScrubTo(vm.History.Count);

    void Scrub(int delta) => ScrubTo(vm.ViewingPly + delta);

    void OnScrubFirst(object? sender, EventArgs e) => ScrubTo(0);

    void OnScrubPrev(object? sender, EventArgs e) => Scrub(-1);

    void OnScrubNext(object? sender, EventArgs e) => Scrub(1);

    void OnScrubLast(object? sender, EventArgs e) => ScrubTo(vm.History.Count);

    async void OnTakebackClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady || vm.BoardState is null) return;
        var moves = vm.History.Select(h => h.Uci).ToList();
        if (moves.Count == 0) { vm.SetStatus("Nothing to take back."); return; }
        var remove = moves.Count >= 2 ? 2 : 1;
        moves.RemoveRange(moves.Count - remove, remove);
        try
        {
            await StopActivePlayAndWatchAsync();
            var start = vm.StartFen == StartPos ? null : vm.StartFen;
            await session.SetPositionAsync(start, moves);
            localGameOver = false;
            if (playLoaded) await session.EngineNewGameAsync("play");
            if (analysisOn) await RestartAnalysisAsync();
            vm.SetStatus($"Took back {remove} plies.");
        }
        catch (Exception ex) { vm.SetStatus(ex.Message); }
    }

    async void OnResignClicked(object? sender, EventArgs e)
    {
        if (!sessionReady || vm.GameOver || localGameOver) return;
        await StopActivePlayAndWatchAsync();
        localGameOver = true;
        clockRunning = false;
        vm.SetStatus("You resigned.");
        SyncAllLabels();
    }

    async void OnOpenPgnClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open PGN" });
            if (result is null) return;
            var pgn = await File.ReadAllTextAsync(result.FullPath);
            await StopActivePlayAndWatchAsync();
            await session.ImportPgnAsync(pgn);
            localGameOver = false;
            if (playLoaded) await session.EngineNewGameAsync("play");
            if (analysisOn) await RestartAnalysisAsync();
            vm.SetStatus($"Loaded PGN: {result.FileName}");
        }
        catch (Exception ex) { vm.SetStatus($"PGN import failed: {ex.Message}"); }
    }

    async void OnSavePgnClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        try
        {
            var pgn = await session.ExportPgnAsync("FastChess GUI", "Human", vm.EngineText.Length > 0 ? "Engine" : "?");
            var dir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var path = Path.Combine(dir, $"fastchess-{DateTime.Now:yyyyMMdd-HHmmss}.pgn");
            await File.WriteAllTextAsync(path, pgn);
            vm.SetStatus($"Saved PGN: {path}");
        }
        catch (Exception ex) { vm.SetStatus($"PGN save failed: {ex.Message}"); }
    }

    async void OnCopyFenClicked(object? sender, EventArgs e)
    {
        var fen = vm.CurrentFen;
        if (string.IsNullOrEmpty(fen)) { vm.SetStatus("No FEN yet."); return; }
        await Clipboard.Default.SetTextAsync(fen);
        vm.SetStatus("FEN copied.");
    }

    async void OnSetFenClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        var fen = FenEntry.Text?.Trim();
        if (string.IsNullOrEmpty(fen)) { vm.SetStatus("Paste a FEN first."); return; }
        try
        {
            await StopActivePlayAndWatchAsync();
            await session.SetPositionAsync(fen);
            localGameOver = false;
            if (playLoaded) await session.EngineNewGameAsync("play");
            if (analysisOn) await RestartAnalysisAsync();
            vm.SetStatus("Position set from FEN.");
        }
        catch (Exception ex) { vm.SetStatus($"FEN rejected: {ex.Message}"); }
    }

    async void OnThemePicked(object? sender, EventArgs e)
    {
        if (ThemePicker.SelectedItem is string name)
            vm.Themes.Apply(name);
        ApplyTheme();
    }

    // --- clocks --------------------------------------------------------------

    void TickClock()
    {
        if (!clockRunning || !sessionReady || vm.GameOver || localGameOver || vm.BoardState is null)
            return;
        if (vm.State.SideToMove == Models.Side.White) whiteMs = Math.Max(0, whiteMs - 1000);
        else blackMs = Math.Max(0, blackMs - 1000);
        if (whiteMs == 0 || blackMs == 0)
        {
            clockRunning = false;
            localGameOver = true;
            vm.SetStatus(whiteMs == 0 ? "White lost on time." : "Black lost on time.");
        }
        UpdateClocks();
    }

    void UpdateClocks()
    {
        WhiteClockLabel.Text = FormatClock(whiteMs);
        BlackClockLabel.Text = FormatClock(blackMs);
    }

    static string FormatClock(int ms)
    {
        var total = ms / 1000;
        return $"{total / 60}:{total % 60:D2}";
    }
}
