using System.Collections.Concurrent;
using System.Diagnostics;
using FastChessGui.Models;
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
    readonly SoundService sounds = new();
    readonly System.Text.StringBuilder console = new();
    readonly ConcurrentQueue<string> pendingConsoleLines = new();
    readonly ConcurrentDictionary<(string Engine, int MultiPv), EngineInfo> pendingEngineInfo = new();
    readonly NotationRowPool notationPool;
    int consoleFlushScheduled;
    int infoFlushScheduled;
    long lastInfoFlushTicks;
    const int EngineInfoFlushMs = 500;
    FastChessSession? session;
    IDispatcherTimer? clockTimer;

    bool sessionReady;
    bool pageVisible;
    bool consoleVisible;
    bool keysHooked;
    bool refreshingEngines;
    bool windowHooked;
    int seenRegistryVersion = AppState.RegistryVersion;

    bool analysisOn;
    bool analysisLoaded;
    int analysisRestartGen;
    readonly SemaphoreSlim analysisGate = new(1, 1);
    bool playLoaded;
    bool watchOn;
    bool watchPaused;
    bool watchShown;
    bool watchALoaded;
    bool watchBLoaded;
    bool watchThinking;
    string? watchLoadedWhiteName;
    string? watchLoadedBlackName;
    string? customBookOpeningLabel;
    readonly OpeningBook ecoOpeningBook = OpeningBook.FromEco();
    OpeningBook? loadedFileBook;
    OpeningBookEntry? selectedEvEOpening;
    bool eveSyncing;
    bool autoReply;
    bool ponderOn;
    bool enginePondering;
    string? activePonderMove;
    bool engineThinking;
    string? premoveSelectSquare;
    (string From, string To)? queuedPremove;
    bool setupSyncing;
    readonly List<(Button Btn, Piece? Piece)> setupPaletteButtons = new();
    bool localGameOver;
    string? localGameOverReason;
    string? localGameOverResult;
    bool clockRunning;
    int whiteMs = TimeControlSpec.Default.InitialMs;
    int blackMs = TimeControlSpec.Default.InitialMs;
    TimeControlSpec tcSpec = TimeControlSpec.Default;
    string playAsChoice = "White";
    Side playerSide = Side.White;
    long lastClockTickTicks;
    bool pickerInitializing;
    List<PgnGame> pendingPgnGames = new();
    string? importedWhiteName;
    string? importedBlackName;
    double rightDockDragStart;
    double consoleDragStart;

    public MainPage()
    {
        InitializeComponent();
        vm = new MainViewModel(AppState.Themes);
        BindingContext = vm;
        Board.ViewModel = vm;
        EvalBar.ViewModel = vm;
        EvalGraph.ViewModel = vm;
        EvalGraph.PlySelected += ply => ScrubTo(ply);
        Board.SquareTapped += OnSquareTapped;
        Board.MoveDropped += OnMoveDropped;
        Board.RightClicked += CancelPremove;
        SetupBoardCanvas.BoardEdited += RefreshSetupPreview;
        SetupSidePicker.ItemsSource = new[] { "White", "Black" };
        SetupSidePicker.SelectedIndex = 0;
        BuildSetupPalette();
        InitEvEControls();

        ThemePicker.ItemsSource = vm.Themes.Available.Select(t => t.Name).ToList();
        ThemePicker.SelectedItem = vm.Theme.Name;
        MultiPvPicker.ItemsSource = new List<string> { "1", "2", "3", "4" };
        MultiPvPicker.SelectedItem = "1";
        ArrowsSwitch.IsToggled = vm.ShowPvArrows;
        pickerInitializing = true;
        TcPicker.ItemsSource = TimeControlSpec.Presets.Concat(new[] { "Custom…" }).ToList();
        TcPicker.SelectedItem = tcSpec.Raw;
        PlayAsPicker.ItemsSource = new[] { "White", "Black", "Random" };
        PlayAsPicker.SelectedItem = playAsChoice;
        pickerInitializing = false;

        vm.Themes.Changed += (_, _) => ApplyTheme();
        vm.PropertyChanged += (_, e) => SyncLabel(e.PropertyName);

        HookSplitters();
        ApplyTheme();
        SyncAllLabels();
        UpdatePlayerBars();
        UpdateClocks();
        notationPool = new NotationRowPool(NotationRows, OnPlyCellClicked, "No moves yet.",
            numColWidth: 34, fontSize: 12, rowHeight: 26);
        RefreshHistory();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        pageVisible = true;
        if (!windowHooked && Window is not null)
        {
            Window.Destroying += OnWindowDestroying;
            windowHooked = true;
        }
        RefreshEngines();
        ApplyMainLayout();
        UpdatePlayerBars();
        UpdateClocks();
        if (clockTimer is null)
        {
            clockTimer = Dispatcher.CreateTimer();
            clockTimer.Interval = TimeSpan.FromMilliseconds(100);
            clockTimer.Tick += (_, _) => TickClock();
            clockTimer.Start();
        }
        if (session is null)
            await InitSessionAsync();
        else if (seenRegistryVersion != AppState.RegistryVersion)
            await UnloadStaleEnginesAsync();
        await ConsumePendingAnalysisAsync();
        HookKeyboard();
    }

    async Task UnloadStaleEnginesAsync()
    {
        seenRegistryVersion = AppState.RegistryVersion;
        if (session is null || !sessionReady) return;
        await StopActivePlayAndWatchAsync();
        if (analysisOn)
        {
            analysisOn = false;
            Interlocked.Increment(ref analysisRestartGen);
            AnalyzeButton.Text = "Analyze";
            try { await session.EngineStopAsync("analysis"); } catch { }
            ResetAnalysisUi();
            ApplyTheme();
        }
        try
        {
            if (analysisLoaded) { await session.EngineUnloadAsync("analysis"); analysisLoaded = false; }
            if (playLoaded) { await session.EngineUnloadAsync("play"); playLoaded = false; }
            if (watchALoaded) { await session.EngineUnloadAsync("engineA"); watchALoaded = false; watchLoadedWhiteName = null; }
            if (watchBLoaded) { await session.EngineUnloadAsync("engineB"); watchBLoaded = false; }
        }
        catch { }
    }

    // TournamentPage "Open in Analysis" handoff: load start FEN + moves, show
    // the tournament player names/result, hydrate per-ply evals for the graph.
    async Task ConsumePendingAnalysisAsync()
    {
        if (AppState.PendingAnalysisGame is not { } game)
            return;
        if (session is null || !sessionReady)
            return;
        AppState.PendingAnalysisGame = null;
        try
        {
            await StopActivePlayAndWatchAsync();
            watchShown = false;
            ClearLocalGameOver();
            importedWhiteName = game.White;
            importedBlackName = game.Black;
            var start = game.StartFen == StartPos || string.IsNullOrWhiteSpace(game.StartFen) ? null : game.StartFen;
            var st = await session.SetPositionAsync(start, game.Moves);
            ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
            vm.SetPlyEvals(game.PlyEvals);
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            EvalGraph.Repaint();
            vm.SetStatus($"{game.White} vs {game.Black} ({game.Result}) — ready on Main Board.");
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Open in Analysis failed: {ex.Message}");
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        pageVisible = false;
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
        // Prevent WinUI from showing an automatic "F" hover tooltip across the whole page.
        el.KeyboardAcceleratorPlacementMode = Microsoft.UI.Xaml.Input.KeyboardAcceleratorPlacementMode.Hidden;
        static bool TextInputFocused(Microsoft.UI.Xaml.UIElement root)
        {
            if (root.XamlRoot is not { } xamlRoot)
                return false;
            var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(xamlRoot);
            // Let text entries and pickers handle their own keys (typing 'f' or
            // Home/End/arrows inside a text box must not flip or scrub the board).
            return focused is Microsoft.UI.Xaml.Controls.TextBox
                or Microsoft.UI.Xaml.Controls.PasswordBox
                or Microsoft.UI.Xaml.Controls.AutoSuggestBox
                or Microsoft.UI.Xaml.Controls.ComboBox;
        }
        void Add(Windows.System.VirtualKey key, Action action)
        {
            var accel = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = key };
            accel.Invoked += (_, e) =>
            {
                if (TextInputFocused(el))
                    return;
                e.Handled = true;
                action();
            };
            el.KeyboardAccelerators.Add(accel);
        }
        Add(Windows.System.VirtualKey.F, FlipBoard);
        Add(Windows.System.VirtualKey.Left, () => ScrubTo(vm.ViewingPly - 1));
        Add(Windows.System.VirtualKey.Right, () => ScrubTo(vm.ViewingPly + 1));
        Add(Windows.System.VirtualKey.Home, () => ScrubTo(0));
        Add(Windows.System.VirtualKey.End, () => ScrubTo(vm.History.Count));
        Add(Windows.System.VirtualKey.Escape, () =>
        {
            if (EngineMatchOverlay.IsVisible) OnEvECancelClicked(null, EventArgs.Empty);
            else if (BoardSetupOverlay.IsVisible) OnSetupCancelClicked(null, EventArgs.Empty);
            else if (PgnPickerOverlay.IsVisible) OnPgnPickerCancel(null, EventArgs.Empty);
            else CancelPremove();
        });
    }
#else
    void HookKeyboard() { }
#endif

    // --- setup ---------------------------------------------------------------

    void ClearLocalGameOver()
    {
        localGameOver = false;
        localGameOverReason = null;
        localGameOverResult = null;
    }

    // Apply a daemon board reply synchronously on the UI thread so callers
    // (AutoReply, WatchNextAsync, history/PGN/FEN loads) never race with a
    // deferred StateChanged callback.
    void ApplyDaemonState(ChessBoardState st, bool isMove)
    {
        var beforePieces = vm.State.PieceCount();
        vm.ApplyBoardState(st);
        RefreshHistory();
        UpdatePlayerBars();
        UpdateClocks();
        Board.Repaint();
        EvalBar.Repaint();
        EvalGraph.Repaint();
        SyncAllLabels();
        if (isMove)
        {
            if (!st.GameOver && tcSpec.IsClock)
            {
                var mover = vm.State.SideToMove == Side.White ? Side.Black : Side.White;
                AddIncrement(mover);
                StartClock();
                UpdateClocks();
            }
            else if (st.GameOver)
            {
                clockRunning = false;
                UpdateClocks();
            }
            var afterPieces = vm.State.PieceCount();
            if (st.GameOver) sounds.PlayEnd();
            else if (st.InCheck) sounds.PlayCheck();
            else if (afterPieces < beforePieces) sounds.PlayCapture();
            else sounds.PlayMove();
        }
    }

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
        s.RawLineReceived += (_, line) => QueueConsoleLine(line);
        s.EngineInfoReceived += (_, info) => QueueEngineInfo(info);
        s.BestMoveReceived += (_, bm) => MainThread.BeginInvokeOnMainThread(async () => await HandleBestMoveAsync(bm));
        try
        {
            await s.StartAsync(path);
            session = s;
            var st = await s.SetPositionAsync();
            sessionReady = true;
            seenRegistryVersion = AppState.RegistryVersion;
            ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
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
        refreshingEngines = true;
        try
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
        finally
        {
            refreshingEngines = false;
        }
    }

    void ApplyTheme()
    {
        var t = vm.Theme;
        var bg = Color.FromArgb(t.Background);
        var panel = Color.FromArgb(t.Panel);
        var card = Color.FromArgb(t.Card);
        var border = Color.FromArgb(t.Border);
        var text = Color.FromArgb(t.Text);
        var muted = Color.FromArgb(t.Muted);
        var accent = Color.FromArgb(t.Accent);
        var accentText = Color.FromArgb(t.AccentText);

        if (Application.Current is { } app)
        {
            var res = app.Resources;
            res["ThemeBackground"] = bg;
            res["ThemePanel"] = panel;
            res["ThemeCard"] = card;
            res["ThemeBorder"] = border;
            res["ThemeText"] = text;
            res["ThemeMuted"] = muted;
            res["ThemeAccent"] = accent;
            res["ThemeAccentText"] = accentText;
        }

        Root.BackgroundColor = bg;
        EngineBar.BackgroundColor = panel;
        EngineBar.Stroke = new SolidColorBrush(border);

        foreach (var caption in new[] { EngineCaption, MultiPvCaption, AutoReplyCaption, PonderCaption, OpponentCaption, ArrowsCaption, ThemeCaption, TcCaption, PlayAsCaption })
            caption.TextColor = muted;

        foreach (var bar in new[] { TopPlayerBar, BottomPlayerBar })
        {
            bar.BackgroundColor = panel;
            bar.Stroke = new SolidColorBrush(border);
        }
        TopNameLabel.TextColor = text;
        BottomNameLabel.TextColor = text;
        TopCapturedLabel.TextColor = muted;
        BottomCapturedLabel.TextColor = muted;
        TopAdvLabel.TextColor = accent;
        BottomAdvLabel.TextColor = accent;
        foreach (var badge in new[] { TopColorBadge, BottomColorBadge })
            badge.Stroke = new SolidColorBrush(border);

        RightDock.BackgroundColor = panel;
        RightDock.Stroke = new SolidColorBrush(border);
        EngineCard.BackgroundColor = card;
        EngineCard.Stroke = new SolidColorBrush(border);
        EvalLabel.TextColor = accent;
        EngineLabel.TextColor = muted;
        AnalysisLabel.TextColor = text;
        GameLabel.TextColor = text;
        OpeningLabel.TextColor = accent;
        ReportLabel.TextColor = muted;
        NotationScroll.BackgroundColor = panel;

        foreach (var clockCard in new[] { TopClockCard, BottomClockCard })
            clockCard.BackgroundColor = card;

        foreach (var b in new[] { NewButton, AnalyzeButton, EngineMatchButton, TournamentButton, EnginesButton, FlipButton,
                     ConsoleButton, SoundButton, EngineMoveButton, MoveNowButton, WatchButton, LiveButton,
                     TakebackButton, ResignButton, OpenPgnButton, SavePgnButton, CopyFenButton, SetFenButton, SetupBoardButton })
        {
            b.BackgroundColor = card;
            b.TextColor = text;
        }
        NewButton.BackgroundColor = accent;
        NewButton.TextColor = accentText;
        AnalyzeButton.BackgroundColor = analysisOn ? accent : card;
        AnalyzeButton.TextColor = analysisOn ? accentText : text;
        EngineMatchButton.BackgroundColor = watchOn ? accent : card;
        EngineMatchButton.TextColor = watchOn ? accentText : text;
        WatchButton.BackgroundColor = (watchOn || watchPaused) ? accent : card;
        WatchButton.TextColor = (watchOn || watchPaused) ? accentText : text;

        foreach (var p in new[] { EnginePicker, OpponentPicker, MultiPvPicker, ThemePicker, TcPicker, PlayAsPicker })
        {
            p.BackgroundColor = card;
            p.TextColor = text;
        }
        foreach (var sw in new[] { AutoReplySwitch, PonderSwitch, ArrowsSwitch })
            sw.OnColor = accent;

        FenEntry.BackgroundColor = card;
        FenEntry.TextColor = text;
        CustomTcEntry.BackgroundColor = card;
        CustomTcEntry.TextColor = text;
        CustomTcEntry.PlaceholderColor = muted;
        PgnPickerCard.BackgroundColor = panel;
        PgnPickerCard.Stroke = new SolidColorBrush(border);
        PgnPickerTitle.TextColor = text;
        PgnCancelButton.BackgroundColor = card;
        PgnCancelButton.TextColor = text;
        if (PgnPickerOverlay.IsVisible)
            RefreshPgnPickerRows();
        ApplyBoardSetupTheme(t, panel, card, border, text, muted, accent, accentText);
        ApplyEvETheme(t, panel, card, border, text, muted, accent, accentText);
        StatusBar.BackgroundColor = panel;
        StatusBar.Stroke = new SolidColorBrush(border);
        FooterLabel.TextColor = muted;
        RightStatusLabel.TextColor = muted;
        ConsoleDock.BackgroundColor = panel;
        ConsoleDock.Stroke = new SolidColorBrush(border);
        ConsoleLabel.TextColor = text;
        MainBoardSplitter.ApplyTheme(t);
        ConsoleSplitter.ApplyTheme(t);

        RefreshHistory();
        UpdatePlayerBars();
        UpdateClocks();
        Board.Repaint();
        EvalBar.Repaint();
    }

    void SyncAllLabels()
    {
        EvalLabel.Text = vm.EvalText;
        EngineLabel.Text = vm.EngineText;
        AnalysisLabel.Text = vm.AnalysisText;
        AnalysisScroll.IsVisible = vm.AnalysisText.Length > 0;
        FooterLabel.Text = vm.StatusText;
        SyncOpeningAndReport();
    }

    void SyncOpeningAndReport()
    {
        var op = vm.Opening;
        var label = op?.Label ?? customBookOpeningLabel;
        OpeningLabel.Text = label ?? string.Empty;
        OpeningLabel.IsVisible = !string.IsNullOrWhiteSpace(label);
        var rep = vm.GameReport;
        ReportLabel.Text = rep.HasData ? rep.CompactText : string.Empty;
        ReportLabel.IsVisible = rep.HasData;
    }

    void SyncLabel(string? name)
    {
        switch (name)
        {
            case nameof(MainViewModel.EvalText):
                EvalLabel.Text = vm.EvalText;
                EvalBar.Repaint();
                break;
            case nameof(MainViewModel.EngineText): EngineLabel.Text = vm.EngineText; break;
            case nameof(MainViewModel.AnalysisText):
                AnalysisLabel.Text = vm.AnalysisText;
                AnalysisScroll.IsVisible = vm.AnalysisText.Length > 0;
                break;
            case nameof(MainViewModel.Opening):
            case nameof(MainViewModel.GameReport):
                SyncOpeningAndReport();
                break;
            case nameof(MainViewModel.WhiteTelemetry):
            case nameof(MainViewModel.BlackTelemetry):
                UpdatePlayerBars();
                break;
            case nameof(MainViewModel.StatusText): FooterLabel.Text = vm.StatusText; break;
            case nameof(MainViewModel.Selected):
            case nameof(MainViewModel.State):
                Board.Repaint();
                break;
        }
    }

    // --- player bars / notation ---------------------------------------------

    string EngineName() => EnginePicker.SelectedItem as string ?? "Engine";

    string WhiteName() => watchOn || watchShown
        ? (EnginePicker.SelectedItem as string ?? "Engine A")
        : importedWhiteName ?? (playerSide == Side.White ? "Human" : EngineName());

    string BlackName() => watchOn || watchShown
        ? (OpponentPicker.SelectedItem as string ?? "Engine B")
        : importedBlackName ?? (playerSide == Side.Black ? "Human" : EngineName());

    void UpdatePlayerBars()
    {
        var mat = MaterialTracker.Compute(vm.State);
        var topIsWhite = vm.Flipped; // default: Black top, White bottom (White top when flipped)

        var whiteStats = vm.WhiteTelemetry?.FormatBarText() ?? string.Empty;
        var blackStats = vm.BlackTelemetry?.FormatBarText() ?? string.Empty;
        if (topIsWhite)
        {
            TopNameLabel.Text = WhiteName();
            TopCapturedLabel.Text = MaterialTracker.CapturedGlyphs(mat.WhiteCaptured, false);
            TopStatsLabel.Text = whiteStats;
            TopAdvLabel.Text = mat.MaterialBalance > 0 ? $"+{mat.MaterialBalance}" : string.Empty;
            BottomNameLabel.Text = BlackName();
            BottomCapturedLabel.Text = MaterialTracker.CapturedGlyphs(mat.BlackCaptured, true);
            BottomStatsLabel.Text = blackStats;
            BottomAdvLabel.Text = mat.MaterialBalance < 0 ? $"+{-mat.MaterialBalance}" : string.Empty;
        }
        else
        {
            TopNameLabel.Text = BlackName();
            TopCapturedLabel.Text = MaterialTracker.CapturedGlyphs(mat.BlackCaptured, true);
            TopStatsLabel.Text = blackStats;
            TopAdvLabel.Text = mat.MaterialBalance < 0 ? $"+{-mat.MaterialBalance}" : string.Empty;
            BottomNameLabel.Text = WhiteName();
            BottomCapturedLabel.Text = MaterialTracker.CapturedGlyphs(mat.WhiteCaptured, false);
            BottomStatsLabel.Text = whiteStats;
            BottomAdvLabel.Text = mat.MaterialBalance > 0 ? $"+{mat.MaterialBalance}" : string.Empty;
        }

        var t = vm.Theme;
        var statsColor = Color.FromArgb(t.Text);
        TopStatsLabel.TextColor = statsColor;
        BottomStatsLabel.TextColor = statsColor;
        var topWhite = topIsWhite;
        TopColorLabel.Text = topWhite ? "♔" : "♚";
        BottomColorLabel.Text = topWhite ? "♚" : "♔";
        TopColorBadge.BackgroundColor = Color.FromArgb(topWhite ? t.EvalWhite : t.EvalBlack);
        TopColorLabel.TextColor = Color.FromArgb(topWhite ? t.EvalBlack : t.EvalWhite);
        BottomColorBadge.BackgroundColor = Color.FromArgb(topWhite ? t.EvalBlack : t.EvalWhite);
        BottomColorLabel.TextColor = Color.FromArgb(topWhite ? t.EvalWhite : t.EvalBlack);
    }

    void UpdateClocks()
    {
        var topIsWhite = vm.Flipped; // matches player bars: Black top by default
        if (tcSpec.IsClock)
        {
            TopClockLabel.Text = FormatClock(topIsWhite ? whiteMs : blackMs);
            BottomClockLabel.Text = FormatClock(topIsWhite ? blackMs : whiteMs);
        }
        else
        {
            TopClockLabel.Text = tcSpec.ClockLabel;
            BottomClockLabel.Text = tcSpec.ClockLabel;
        }
        var t = vm.Theme;
        var over = vm.GameOver || localGameOver;
        var topMs = topIsWhite ? whiteMs : blackMs;
        var bottomMs = topIsWhite ? blackMs : whiteMs;
        var topFlagged = tcSpec.IsClock && topMs <= 0;
        var bottomFlagged = tcSpec.IsClock && bottomMs <= 0;
        var topActive = !over && vm.State.SideToMove == (topIsWhite ? Side.White : Side.Black);
        var bottomActive = !over && !topActive;
        var border = new SolidColorBrush(Color.FromArgb(t.Border));
        var accent = new SolidColorBrush(Color.FromArgb(t.Accent));
        var flagColor = Color.FromArgb("#e05555");
        var flagBrush = new SolidColorBrush(flagColor);
        TopClockCard.Stroke = topFlagged ? flagBrush : topActive ? accent : border;
        BottomClockCard.Stroke = bottomFlagged ? flagBrush : bottomActive ? accent : border;
        TopClockCard.StrokeThickness = topFlagged || topActive ? 2.5 : 1;
        BottomClockCard.StrokeThickness = bottomFlagged || bottomActive ? 2.5 : 1;
        TopClockLabel.TextColor = topFlagged ? flagColor : Color.FromArgb(t.Text);
        BottomClockLabel.TextColor = bottomFlagged ? flagColor : Color.FromArgb(t.Text);
    }

    void RefreshHistory()
    {
        if (notationPool is null)
            return;
        var t = vm.Theme;
        var rows = MovePairRow.Build(vm.StartFen, vm.History);
        var activeCell = notationPool.Sync(rows, vm.ViewingPly, t, "No moves yet.");
        GameLabel.Text = vm.GameOver
            ? $"Game over: {vm.Result}"
            : localGameOver
                ? $"Game over: {localGameOverReason ?? "finished"}"
                : vm.IsViewingHistory
                    ? $"History {vm.ViewingPly}/{vm.History.Count}"
                    : "Game";
        var live = !vm.IsViewingHistory;
        LiveButton.BackgroundColor = Color.FromArgb(live ? t.Accent : t.Card);
        LiveButton.TextColor = Color.FromArgb(live ? t.AccentText : t.Text);
        if (live && rows.Count > 0)
            Dispatcher.Dispatch(async () =>
            {
                try { await NotationScroll.ScrollToAsync(0, NotationScroll.ContentSize.Height, false); } catch { }
            });
        else if (!live && activeCell is not null)
        {
            var target = activeCell;
            Dispatcher.Dispatch(async () =>
            {
                try { await NotationScroll.ScrollToAsync(target, ScrollToPosition.Center, false); } catch { }
            });
        }
    }

    void OnPlyCellClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: int ply })
            ScrubTo(ply);
    }

    // --- board interaction ---------------------------------------------------

    bool CanQueuePremove() =>
        sessionReady && session is not null && !vm.IsViewingHistory && !vm.GameOver &&
        !localGameOver && !watchOn && engineThinking;

    void SetQueuedPremove(string from, string to)
    {
        premoveSelectSquare = null;
        queuedPremove = (from, to);
        vm.SelectSquare(null);
        vm.SetPremove(from, to);
        vm.SetStatus($"Premove queued: {from}{to} (right-click or Esc to cancel).");
        Board.Repaint();
    }

    void CancelPremove()
    {
        if (queuedPremove is null && premoveSelectSquare is null)
            return;
        queuedPremove = null;
        premoveSelectSquare = null;
        vm.SetPremove(null, null);
        if (engineThinking)
        {
            vm.SelectSquare(null);
            vm.SetStatus("Premove cancelled.");
        }
        Board.Repaint();
    }

    void OnSquareTapped(string square)
    {
        if (CanQueuePremove())
        {
            var piece = vm.State[square];
            if (premoveSelectSquare is null)
            {
                if (piece is not null && piece.Side == playerSide)
                {
                    premoveSelectSquare = square;
                    vm.SelectSquare(square);
                }
                else if (queuedPremove is not null)
                {
                    CancelPremove();
                }
                Board.Repaint();
                return;
            }
            if (square == premoveSelectSquare)
            {
                premoveSelectSquare = null;
                vm.SelectSquare(null);
                Board.Repaint();
                return;
            }
            if (piece is not null && piece.Side == playerSide)
            {
                premoveSelectSquare = square;
                vm.SelectSquare(square);
                Board.Repaint();
                return;
            }
            SetQueuedPremove(premoveSelectSquare, square);
            return;
        }
        if (!CanPlay() || vm.Selected is null)
        {
            if (CanPlay() && vm.LegalMoves.Any(m => m.StartsWith(square, StringComparison.Ordinal)))
                vm.SelectSquare(square);
            Board.Repaint();
            return;
        }
        if (square == vm.Selected)
        {
            vm.SelectSquare(null);
            Board.Repaint();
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
        Board.Repaint();
    }

    void OnMoveDropped(string from, string to)
    {
        if (CanQueuePremove())
        {
            if (vm.State[from] is { } p && p.Side == playerSide && from != to)
                SetQueuedPremove(from, to);
            return;
        }
        _ = TryHumanMoveAsync(from, to);
    }

    bool CanPlay()
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return false; }
        if (vm.IsViewingHistory) { vm.SetStatus("Viewing history — press Live to move."); return false; }
        if (vm.GameOver) { vm.SetStatus($"Game over ({vm.Result}) — start a new game."); return false; }
        if (localGameOver) { vm.SetStatus($"Game over ({localGameOverReason ?? "finished"}) — start a new game."); return false; }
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

    async Task StopPonderAsync()
    {
        if (!enginePondering)
            return;
        enginePondering = false;
        activePonderMove = null;
        if (session is not null && sessionReady && playLoaded)
        {
            try { await session.EngineStopAsync("play"); } catch { }
        }
    }

    async Task StopActivePlayAndWatchAsync()
    {
        CancelPremove();
        if (session is null || !sessionReady)
        {
            engineThinking = false;
            enginePondering = false;
            activePonderMove = null;
            watchOn = false;
            watchPaused = false;
            watchThinking = false;
            return;
        }
        if (engineThinking || enginePondering)
        {
            engineThinking = false;
            enginePondering = false;
            activePonderMove = null;
            try { await session.EngineStopAsync("play"); } catch { }
        }
        if (watchOn || watchPaused || watchThinking)
        {
            watchOn = false;
            watchPaused = false;
            watchThinking = false;
            SyncWatchButtons();
            ApplyTheme();
            try { if (watchALoaded) await session.EngineStopAsync("engineA"); } catch { }
            try { if (watchBLoaded) await session.EngineStopAsync("engineB"); } catch { }
        }
    }

    async Task TryHumanMoveAsync(string from, string to, bool autoQueenPromotion = false)
    {
        if (!CanPlay()) { Board.Repaint(); return; }
        watchShown = false;
        var candidates = vm.LegalMoves.Where(m => m.StartsWith(from + to, StringComparison.Ordinal)).ToList();
        if (candidates.Count == 0)
        {
            vm.SelectSquare(null);
            vm.SetStatus($"Illegal move: {from}{to}");
            Board.Repaint();
            return;
        }
        var uci = from + to;
        if (candidates.Any(m => m.Length == 5))
        {
            if (autoQueenPromotion)
            {
                uci += "q";
            }
            else
            {
                var choice = await DisplayActionSheetAsync("Promote to", "Cancel", null, "Queen", "Rook", "Bishop", "Knight");
                if (string.IsNullOrEmpty(choice) || choice == "Cancel")
                {
                    vm.SelectSquare(null);
                    Board.Repaint();
                    return;
                }
                uci += choice switch { "Rook" => "r", "Bishop" => "b", "Knight" => "n", _ => "q" };
            }
        }
        vm.SelectSquare(null);
        try
        {
            var ponderHit = enginePondering && string.Equals(activePonderMove, uci, StringComparison.Ordinal);
            if (enginePondering && !ponderHit)
                await StopPonderAsync();

            var st = await session!.ApplyMoveAsync(uci);
            ApplyDaemonState(st, isMove: true);
            if (vm.History.Count > 0 && !st.GameOver)
                vm.SetStatus($"{vm.History[^1].San} played.");
            if (analysisOn) await RestartAnalysisAsync();
            if (autoReply && vm.State.SideToMove != playerSide && !vm.GameOver && !localGameOver)
            {
                if (ponderHit)
                {
                    enginePondering = false;
                    activePonderMove = null;
                    engineThinking = true;
                    UpdatePlayerBars();
                    try
                    {
                        await session.EnginePonderHitAsync("play");
                        vm.SetStatus("Ponder hit — engine thinking…");
                    }
                    catch
                    {
                        engineThinking = false;
                        await EngineMoveAsync();
                    }
                }
                else
                {
                    await EngineMoveAsync();
                }
            }
            else if (ponderHit)
            {
                await StopPonderAsync();
            }
        }
        catch (Exception ex)
        {
            vm.SetStatus(ex.Message);
            Board.Repaint();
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
            UpdatePlayerBars();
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
            Interlocked.Increment(ref analysisRestartGen);
            AnalyzeButton.Text = "Analyze";
            ApplyTheme();
            try { await session.EngineStopAsync("analysis"); } catch { }
            ResetAnalysisUi();
            Board.Repaint();
            vm.SetStatus("Analysis stopped.");
            return;
        }
        if (!await EnsureEngineLoadedAsync("analysis", analysis: true)) return;
        // Analyze the currently viewed ply non-destructively (never truncate game history!).
        var targetPly = vm.ViewingPly;
        if (targetPly == vm.History.Count && vm.GameOver)
        {
            vm.SetStatus($"Position is game over ({vm.Result}) — scrub back to analyze an earlier move.");
            return;
        }
        try
        {
            analysisOn = true;
            AnalyzeButton.Text = "Stop analysis";
            ApplyTheme();
            ResetAnalysisUi();
            await session.EngineGoAsync("analysis", infinite: true, multiPv: SelectedMultiPv(), ply: targetPly);
            vm.SetStatus(vm.IsViewingHistory
                ? $"Analyzing ply {targetPly}/{vm.History.Count} (MultiPV {SelectedMultiPv()}) — full game preserved."
                : $"Analyzing with MultiPV {SelectedMultiPv()}…");
        }
        catch (Exception ex)
        {
            analysisOn = false;
            AnalyzeButton.Text = "Analyze";
            ApplyTheme();
            vm.SetStatus(ex.Message);
        }
    }

    async Task RestartAnalysisAsync(bool newGame = false)
    {
        if (!analysisOn || session is null || !analysisLoaded) return;
        var gen = Interlocked.Increment(ref analysisRestartGen);
        await analysisGate.WaitAsync();
        try
        {
            if (!analysisOn || session is null || !analysisLoaded || gen != Volatile.Read(ref analysisRestartGen))
                return;
            var targetPly = vm.ViewingPly;
            await session.EngineStopAsync("analysis");
            if (!analysisOn || session is null || gen != Volatile.Read(ref analysisRestartGen))
                return;
            if (newGame)
                await session.EngineNewGameAsync("analysis");
            ResetAnalysisUi();
            if (targetPly == vm.History.Count && vm.GameOver)
            {
                analysisOn = false;
                AnalyzeButton.Text = "Analyze";
                ApplyTheme();
                return;
            }
            await session.EngineGoAsync("analysis", infinite: true, multiPv: SelectedMultiPv(), ply: targetPly);
            vm.SetStatus(vm.IsViewingHistory
                ? $"Analyzing ply {targetPly}/{vm.History.Count} (MultiPV {SelectedMultiPv()}) — full game preserved."
                : $"Analyzing with MultiPV {SelectedMultiPv()}…");
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Analysis error: {ex.Message}");
        }
        finally
        {
            analysisGate.Release();
        }
    }

    async Task SyncAnalysisForNewPositionAsync()
    {
        if (session is null || !sessionReady || !analysisLoaded) return;
        if (analysisOn)
            await RestartAnalysisAsync(newGame: true);
        else
            try { await session.EngineNewGameAsync("analysis"); } catch { }
    }

    async void OnMultiPvChanged(object? sender, EventArgs e)
    {
        if (analysisOn) await RestartAnalysisAsync();
    }

    async void OnEnginePicked(object? sender, EventArgs e)
    {
        if (refreshingEngines || !sessionReady || session is null) return;
        await StopActivePlayAndWatchAsync();
        if (analysisOn)
        {
            analysisOn = false;
            Interlocked.Increment(ref analysisRestartGen);
            AnalyzeButton.Text = "Analyze";
            try { await session.EngineStopAsync("analysis"); } catch { }
            ResetAnalysisUi();
            Board.Repaint();
        }
        try
        {
            if (analysisLoaded) { await session.EngineUnloadAsync("analysis"); analysisLoaded = false; }
            if (playLoaded) { await session.EngineUnloadAsync("play"); playLoaded = false; }
            if (watchALoaded) { await session.EngineUnloadAsync("engineA"); watchALoaded = false; watchLoadedWhiteName = null; }
        }
        catch { }
        ApplyTheme();
        UpdatePlayerBars();
        vm.SetStatus(EnginePicker.SelectedItem is string n ? $"Engine: {n}" : "No engine selected.");
    }

    async void OnOpponentPicked(object? sender, EventArgs e)
    {
        if (refreshingEngines || !sessionReady || session is null) return;
        if (watchOn || watchPaused)
            await StopWatchAsync("Opponent changed.");
        try
        {
            if (watchBLoaded) { await session.EngineUnloadAsync("engineB"); watchBLoaded = false; watchLoadedBlackName = null; }
        }
        catch { }
        UpdatePlayerBars();
        vm.SetStatus(OpponentPicker.SelectedItem is string n ? $"Opponent: {n}" : "No opponent selected.");
    }

    void OnAutoReplyToggled(object? sender, ToggledEventArgs e)
    {
        autoReply = e.Value;
        if (!autoReply) _ = StopPonderAsync();
        UpdatePlayerBars();
        vm.SetStatus(autoReply ? "Auto engine reply is on." : "Auto engine reply is off.");
        if (autoReply)
            _ = MaybeAutoEngineMoveAsync();
    }

    async void OnPonderToggled(object? sender, ToggledEventArgs e)
    {
        ponderOn = e.Value;
        if (!ponderOn)
            await StopPonderAsync();
        vm.SetStatus(ponderOn ? "Engine pondering is on." : "Engine pondering is off.");
    }

    void OnArrowsToggled(object? sender, ToggledEventArgs e)
    {
        vm.ShowPvArrows = e.Value;
        Board.Repaint();
        vm.SetStatus(e.Value ? "PV arrows on." : "PV arrows off.");
    }

    async void OnEngineMoveClicked(object? sender, EventArgs e) => await EngineMoveAsync();

    async Task EngineMoveAsync()
    {
        if (!CanPlay() || engineThinking || session is null) return;
        await StopPonderAsync();
        // Pause the clock while a cold engine (e.g. Lc0) initializes weights/backend
        // so startup latency never flags the engine on move 1.
        var wasClockRunning = clockRunning;
        clockRunning = false;
        if (!await EnsureEngineLoadedAsync("play", analysis: false))
        {
            clockRunning = wasClockRunning;
            if (clockRunning) lastClockTickTicks = Stopwatch.GetTimestamp();
            return;
        }
        engineThinking = true;
        UpdatePlayerBars();
        vm.SetStatus("Engine thinking…");
        try
        {
            if (tcSpec.IsClock) StartClock();
            await GoForEngineAsync("play");
        }
        catch (Exception ex)
        {
            engineThinking = false;
            vm.SetStatus($"Engine error: {ex.Message}");
        }
    }

    // Shared real-TC go for Human-vs-Engine play and Engine-vs-Engine watch:
    // clock TC passes wtime/btime/winc/binc, fixed TC passes nodes or movetime.
    async Task GoForEngineAsync(string engineId, int? multiPv = null, bool ponder = false, string? ponderMove = null)
    {
        if (session is null) return;
        if (tcSpec.IsClock)
            await session.EngineGoAsync(engineId, multiPv: multiPv, wtime: whiteMs, btime: blackMs,
                winc: tcSpec.IncrementMs, binc: tcSpec.IncrementMs, ponder: ponder, ponderMove: ponderMove);
        else if (tcSpec.Kind == TimeControlKind.Nodes)
            await session.EngineGoAsync(engineId, nodes: tcSpec.FixedLimit, multiPv: multiPv,
                ponder: ponder, ponderMove: ponderMove);
        else
            await session.EngineGoAsync(engineId, movetimeMs: tcSpec.FixedLimit, multiPv: multiPv,
                ponder: ponder, ponderMove: ponderMove);
    }

    async Task StartPonderAsync(string ponderMove)
    {
        if (!ponderOn || !autoReply || watchOn || engineThinking || enginePondering ||
            vm.GameOver || localGameOver || !playLoaded || session is null)
            return;
        if (!vm.LegalMoves.Contains(ponderMove))
            return;
        try
        {
            enginePondering = true;
            activePonderMove = ponderMove;
            await GoForEngineAsync("play", ponder: true, ponderMove: ponderMove);
        }
        catch
        {
            enginePondering = false;
            activePonderMove = null;
        }
    }

    async void OnMoveNowClicked(object? sender, EventArgs e)
    {
        if (session is null) return;
        if (watchOn && watchThinking)
        {
            var id = vm.State.SideToMove == Side.White ? "engineA" : "engineB";
            try { await session.EngineStopAsync(id); }
            catch (Exception ex) { vm.SetStatus(ex.Message); }
            return;
        }
        if (!engineThinking) { vm.SetStatus("Engine is not thinking."); return; }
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
                var st = await session.ApplyMoveAsync(bm.Move);
                ApplyDaemonState(st, isMove: true);
                if (watchOn && !vm.GameOver && !localGameOver)
                    await WatchNextAsync();
                else if (vm.GameOver)
                    await StopWatchAsync($"Watch finished: {vm.Result}.");
            }
            catch (Exception ex)
            {
                await StopWatchAsync($"Watch error: {ex.Message}");
            }
            return;
        }
        if (bm.Engine != "play")
            return;
        if (bm.WasPonder)
        {
            enginePondering = false;
            activePonderMove = null;
            return;
        }
        if (!engineThinking)
            return;
        engineThinking = false;
        UpdatePlayerBars();
        if (!bm.Ok || string.IsNullOrWhiteSpace(bm.Move) || session is null || localGameOver)
        {
            CancelPremove();
            return;
        }
        try
        {
            var st = await session.ApplyMoveAsync(bm.Move);
            ApplyDaemonState(st, isMove: true);
            if (!st.GameOver)
                vm.SetStatus($"Engine played {bm.Move}.");
            if (analysisOn) await RestartAnalysisAsync();

            // Execute any armed premove immediately if it is legal after the engine reply.
            if (queuedPremove is { } pm)
            {
                queuedPremove = null;
                premoveSelectSquare = null;
                vm.SetPremove(null, null);
                Board.Repaint();
                if (!st.GameOver && !localGameOver && vm.State.SideToMove == playerSide &&
                    vm.LegalMoves.Any(m => m.StartsWith(pm.From + pm.To, StringComparison.Ordinal)))
                {
                    await TryHumanMoveAsync(pm.From, pm.To, autoQueenPromotion: true);
                    return;
                }
            }

            // Start pondering on the engine's predicted human reply when enabled.
            if (ponderOn && autoReply && !st.GameOver && !localGameOver &&
                !string.IsNullOrEmpty(bm.Ponder) && vm.State.SideToMove == playerSide)
                await StartPonderAsync(bm.Ponder);
        }
        catch (Exception ex)
        {
            CancelPremove();
            vm.SetStatus($"Engine move rejected: {ex.Message}");
        }
    }

    // --- watch / engine vs engine mode ---------------------------------------

    void SyncWatchButtons()
    {
        EngineMatchButton.Text = watchOn ? "Stop Match" : "Engine Match";
        WatchButton.Text = watchOn ? "Pause" : watchPaused ? "Resume" : "Watch";
    }

    async Task<bool> EnsureWatchEngineAsync(string engineId, bool first)
    {
        if (session is null) return false;
        var picker = first ? EnginePicker : OpponentPicker;
        if (picker.SelectedItem is not string name || registry.Find(name) is not { } rec)
        {
            vm.SetStatus("Select both engines for the Engine vs Engine match.");
            return false;
        }
        var loaded = first ? watchALoaded : watchBLoaded;
        var loadedName = first ? watchLoadedWhiteName : watchLoadedBlackName;
        if (loaded && string.Equals(loadedName, rec.Name, StringComparison.Ordinal))
            return true;
        if (loaded)
        {
            try { await session.EngineUnloadAsync(engineId); } catch { }
            if (first) { watchALoaded = false; watchLoadedWhiteName = null; }
            else { watchBLoaded = false; watchLoadedBlackName = null; }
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
            if (first) { watchALoaded = true; watchLoadedWhiteName = rec.Name; }
            else { watchBLoaded = true; watchLoadedBlackName = rec.Name; }
            return true;
        }
        catch (Exception ex)
        {
            vm.SetStatus($"Engine load failed: {ex.Message}");
            return false;
        }
    }

    async void OnWatchClicked(object? sender, EventArgs e)
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return; }
        if (watchOn)
        {
            await PauseWatchAsync();
            return;
        }
        if (watchPaused)
        {
            await ResumeWatchAsync();
            return;
        }
        if (EnginePicker.SelectedItem is not string || OpponentPicker.SelectedItem is not string)
        {
            OpenEngineMatchDialog();
            return;
        }
        await StartEngineMatchAsync(useCurrentPosition: false, openingEntry: null);
    }

    async Task PauseWatchAsync()
    {
        if (!watchOn) return;
        watchOn = false;
        watchPaused = true;
        watchThinking = false;
        clockRunning = false;
        SyncWatchButtons();
        ApplyTheme();
        if (session is not null && sessionReady)
        {
            try { if (watchALoaded) await session.EngineStopAsync("engineA"); } catch { }
            try { if (watchBLoaded) await session.EngineStopAsync("engineB"); } catch { }
        }
        UpdatePlayerBars();
        UpdateClocks();
        vm.SetStatus("Engine match paused — scrub, analyze, or click Resume.");
    }

    async Task ResumeWatchAsync()
    {
        if (session is null || !sessionReady || vm.GameOver || localGameOver)
        {
            watchPaused = false;
            SyncWatchButtons();
            ApplyTheme();
            return;
        }
        if (analysisOn)
        {
            analysisOn = false;
            Interlocked.Increment(ref analysisRestartGen);
            AnalyzeButton.Text = "Analyze";
            try { await session.EngineStopAsync("analysis"); } catch { }
            ResetAnalysisUi();
        }
        if (!await EnsureWatchEngineAsync("engineA", first: true)) return;
        if (!await EnsureWatchEngineAsync("engineB", first: false)) return;
        if (vm.ViewingPly != vm.History.Count)
            ScrubTo(vm.History.Count);
        watchPaused = false;
        watchOn = true;
        watchShown = true;
        SyncWatchButtons();
        ApplyTheme();
        if (tcSpec.IsClock) StartClock();
        UpdatePlayerBars();
        UpdateClocks();
        vm.SetStatus($"Resumed {WhiteName()} (White) vs {BlackName()} (Black)…");
        await WatchNextAsync();
    }

    async Task StartEngineMatchAsync(bool useCurrentPosition, OpeningBookEntry? openingEntry)
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return; }
        if (EnginePicker.SelectedItem is not string white || OpponentPicker.SelectedItem is not string black)
        {
            vm.SetStatus("Select engines for both White and Black first.");
            return;
        }
        await StopActivePlayAndWatchAsync();
        if (analysisOn)
        {
            analysisOn = false;
            Interlocked.Increment(ref analysisRestartGen);
            AnalyzeButton.Text = "Analyze";
            try { await session.EngineStopAsync("analysis"); } catch { }
            ResetAnalysisUi();
        }
        if (!await EnsureWatchEngineAsync("engineA", first: true)) return;
        if (!await EnsureWatchEngineAsync("engineB", first: false)) return;
        try
        {
            await session.EngineNewGameAsync("engineA");
            await session.EngineNewGameAsync("engineB");

            ChessBoardState? st = null;
            if (openingEntry is not null)
            {
                st = await ApplyOpeningEntryToSessionAsync(openingEntry);
            }
            else if (!useCurrentPosition)
            {
                customBookOpeningLabel = null;
                st = await session.SetPositionAsync();
            }
            else if (vm.ViewingPly != vm.History.Count)
            {
                var moves = vm.History.Take(vm.ViewingPly).Select(h => h.Uci).ToList();
                var start = vm.StartFen == StartPos ? null : vm.StartFen;
                st = await session.SetPositionAsync(start, moves);
            }

            ClearLocalGameOver();
            vm.ClearTelemetry();
            Board.ClearAnnotations();
            ResetClocksForTc();
            importedWhiteName = importedBlackName = null;
            watchPaused = false;
            watchOn = true;
            watchShown = true;
            SyncWatchButtons();
            ApplyTheme();
            if (st is not null)
                ApplyDaemonState(st, isMove: false);
            else
            {
                UpdatePlayerBars();
                UpdateClocks();
                SyncAllLabels();
            }

            if (vm.GameOver)
            {
                await StopWatchAsync($"Position is already game over: {vm.Result}.");
                return;
            }
            if (tcSpec.IsClock) StartClock();
            var opNote = openingEntry is not null ? $" · {openingEntry.Label}" : useCurrentPosition ? " (from current position)" : string.Empty;
            vm.SetStatus($"Engine Match: {white} (White) vs {black} (Black) · {tcSpec.ClockLabel}{opNote}");
            await WatchNextAsync();
        }
        catch (Exception ex)
        {
            await StopWatchAsync($"Engine match failed: {ex.Message}");
        }
    }

    async Task<ChessBoardState> ApplyOpeningEntryToSessionAsync(OpeningBookEntry entry)
    {
        if (session is null)
            throw new InvalidOperationException("No fastchess session.");
        if (!string.IsNullOrWhiteSpace(entry.RawPgn))
        {
            customBookOpeningLabel = entry.Label;
            return await session.ImportPgnAsync(entry.RawPgn);
        }
        if (!string.IsNullOrWhiteSpace(entry.Fen))
        {
            customBookOpeningLabel = entry.Label;
            return await session.SetPositionAsync(entry.Fen);
        }
        customBookOpeningLabel = null;
        return await session.SetPositionAsync(null, entry.UciMoves);
    }

    async Task WatchNextAsync()
    {
        if (!watchOn || session is null || vm.GameOver || localGameOver || watchThinking)
            return;
        var engineId = vm.State.SideToMove == Side.White ? "engineA" : "engineB";
        watchThinking = true;
        try
        {
            await GoForEngineAsync(engineId);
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
        watchPaused = false;
        watchThinking = false;
        SyncWatchButtons();
        ApplyTheme();
        UpdatePlayerBars();
        if (session is not null && sessionReady)
        {
            try { if (watchALoaded) await session.EngineStopAsync("engineA"); } catch { }
            try { if (watchBLoaded) await session.EngineStopAsync("engineB"); } catch { }
        }
        vm.SetStatus(message);
        clockRunning = tcSpec.IsClock && sessionReady && !vm.GameOver && !localGameOver && !watchOn && vm.History.Count > 0;
        if (clockRunning) lastClockTickTicks = Stopwatch.GetTimestamp();
        UpdatePlayerBars();
        UpdateClocks();
    }

    // --- toolbar / history / files ------------------------------------------

    async void OnNewClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        try
        {
            await StopActivePlayAndWatchAsync();
            watchShown = false;
            customBookOpeningLabel = null;
            importedWhiteName = importedBlackName = null;
            var st = await session.SetPositionAsync();
            ClearLocalGameOver();
            if (playAsChoice == "Random")
                playerSide = ResolveHumanSide();
            ResetClocksForTc();
            ResetAnalysisUi();
            ApplyDaemonState(st, isMove: false);
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            vm.SetStatus(playAsChoice == "Random"
                ? $"New game — Play as Random → {(playerSide == Side.White ? "White" : "Black")}."
                : "New game.");
            if (autoReply && !watchOn && playerSide == Side.Black && EnginePicker.SelectedItem is not null && !localGameOver)
                await EngineMoveAsync();
        }
        catch (Exception ex) { vm.SetStatus(ex.Message); }
    }

    void FlipBoard()
    {
        vm.Flip();
        Board.Repaint();
        EvalBar.Repaint();
        UpdatePlayerBars();
        UpdateClocks();
    }

    void OnFlipClicked(object? sender, EventArgs e) => FlipBoard();

    async void OnEnginesClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//EnginesPage");

    async void OnTournamentClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//TournamentPage");

    void ScrubTo(int ply)
    {
        if (vm.BoardState is null) return;
        var prev = vm.ViewingPly;
        vm.ShowPly(ply);
        RefreshHistory();
        UpdatePlayerBars();
        Board.Repaint();
        if (analysisOn && vm.ViewingPly != prev)
            _ = RestartAnalysisAsync();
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
            watchShown = false;
            var start = vm.StartFen == StartPos ? null : vm.StartFen;
            var st = await session.SetPositionAsync(start, moves);
            ClearLocalGameOver();
            if (tcSpec.IsClock && (whiteMs <= 0 || blackMs <= 0))
                ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
            clockRunning = tcSpec.IsClock && !vm.GameOver && !watchOn && vm.History.Count > 0 && whiteMs > 0 && blackMs > 0;
            if (clockRunning) lastClockTickTicks = Stopwatch.GetTimestamp();
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            UpdateClocks();
            vm.SetStatus($"Took back {remove} plies.");
        }
        catch (Exception ex) { vm.SetStatus(ex.Message); }
    }

    async void OnResignClicked(object? sender, EventArgs e)
    {
        if (!sessionReady || vm.GameOver || localGameOver) return;
        await StopActivePlayAndWatchAsync();
        watchShown = false;
        localGameOver = true;
        localGameOverResult = playerSide == Side.White ? "0-1" : "1-0";
        localGameOverReason = $"{localGameOverResult} (resigned)";
        clockRunning = false;
        vm.SetStatus("You resigned.");
        RefreshHistory();
        UpdateClocks();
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
            var games = PgnSplitter.Split(pgn);
            if (games.Count > 1)
            {
                pendingPgnGames = games.ToList();
                PgnPickerTitle.Text = $"Open PGN: {result.FileName} — choose a game ({games.Count} found)";
                RefreshPgnPickerRows();
                PgnPickerOverlay.IsVisible = true;
                vm.SetStatus($"{games.Count} games in {result.FileName} — choose one to load.");
                return;
            }
            await ImportPgnTextAsync(pgn, result.FileName);
        }
        catch (Exception ex) { vm.SetStatus($"PGN import failed: {ex.Message}"); }
    }

    async Task ImportPgnTextAsync(string pgn, string label)
    {
        if (session is null || !sessionReady) return;
        try
        {
            await StopActivePlayAndWatchAsync();
            watchShown = false;
            customBookOpeningLabel = null;
            importedWhiteName = importedBlackName = null;
            var st = await session.ImportPgnAsync(pgn);
            ClearLocalGameOver();
            vm.ClearTelemetry();
            Board.ClearAnnotations();
            ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            vm.SetStatus($"Loaded PGN: {label}");
        }
        catch (Exception ex) { vm.SetStatus($"PGN import failed: {ex.Message}"); }
    }

    void RefreshPgnPickerRows()
    {
        var t = vm.Theme;
        var card = Color.FromArgb(t.Card);
        var text = Color.FromArgb(t.Text);
        UiHelpers.DisconnectAndClear(PgnGamesList);
        foreach (var g in pendingPgnGames)
        {
            var ev = string.IsNullOrWhiteSpace(g.Event) ? string.Empty : $"{g.Event} · ";
            var round = string.IsNullOrWhiteSpace(g.Round) ? string.Empty : $"Round {g.Round} · ";
            var button = new Button
            {
                Text = $"#{g.Index}  {ev}{round}{g.White} vs {g.Black} · {g.Result}",
                FontSize = 12,
                HeightRequest = 32,
                MinimumHeightRequest = 32,
                Padding = new Thickness(10, 0),
                CornerRadius = 6,
                HorizontalOptions = LayoutOptions.Fill,
                LineBreakMode = LineBreakMode.TailTruncation,
                BackgroundColor = card,
                TextColor = text,
                CommandParameter = g.Index,
            };
            button.Clicked += OnPgnGameClicked;
            PgnGamesList.Children.Add(button);
        }
    }

    async void OnPgnGameClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: int index })
            return;
        var game = pendingPgnGames.FirstOrDefault(g => g.Index == index);
        if (game is null)
            return;
        PgnPickerOverlay.IsVisible = false;
        await ImportPgnTextAsync(game.RawPgn, $"game #{game.Index} ({game.White} vs {game.Black})");
    }

    void OnPgnPickerCancel(object? sender, EventArgs e)
    {
        PgnPickerOverlay.IsVisible = false;
        vm.SetStatus("PGN selection cancelled.");
    }

    async void OnSavePgnClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        try
        {
            var white = WhiteName();
            var black = BlackName();
            var pgn = await session.ExportPgnAsync("FastChess GUI", white, black, localGameOverResult);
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

    static string NormalizeFenInput(string? raw)
    {
        var s = (raw ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\'')))
            s = s[1..^1].Trim();
        if (s.StartsWith("position fen ", StringComparison.OrdinalIgnoreCase))
            s = s["position fen ".Length..].Trim();
        else if (s.StartsWith("fen ", StringComparison.OrdinalIgnoreCase))
            s = s["fen ".Length..].Trim();
        return s;
    }

    async void OnSetFenClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        var fen = NormalizeFenInput(FenEntry.Text);
        if (string.IsNullOrEmpty(fen)) { vm.SetStatus("Paste a FEN first."); return; }
        try
        {
            await StopActivePlayAndWatchAsync();
            watchShown = false;
            customBookOpeningLabel = null;
            importedWhiteName = importedBlackName = null;
            var st = await session.SetPositionAsync(fen);
            ClearLocalGameOver();
            vm.ClearTelemetry();
            Board.ClearAnnotations();
            ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            vm.SetStatus(st.GameOver
                ? $"Game over: {st.Result} ({st.Termination})"
                : "Position set from FEN.");
        }
        catch (Exception ex) { vm.SetStatus($"FEN rejected: {ex.Message}"); }
    }

    void OnThemePicked(object? sender, EventArgs e)
    {
        if (ThemePicker.SelectedItem is string name)
            vm.Themes.Apply(name);
        ApplyTheme();
    }

    // --- time control / play as / clocks -------------------------------------

    async void OnTcPicked(object? sender, EventArgs e)
    {
        if (pickerInitializing)
            return;
        if (TcPicker.SelectedItem is not string choice)
            return;
        if (choice == "Custom…")
        {
            CustomTcEntry.IsVisible = true;
            CustomTcEntry.Text = tcSpec.Raw;
            return;
        }
        CustomTcEntry.IsVisible = false;
        if (TimeControlSpec.TryParse(choice, out var spec))
        {
            tcSpec = spec;
            ResetClocksForTc();
            UpdateClocks();
            UpdatePlayerBars();
            await MaybeAutoEngineMoveAsync();
            vm.SetStatus($"Time control: {spec.Raw}.");
        }
    }

    void OnCustomTcChanged(object? sender, TextChangedEventArgs e)
    {
        if (pickerInitializing)
            return;
        var text = e.NewTextValue?.Trim();
        if (string.IsNullOrEmpty(text))
            return;
        if (TimeControlSpec.TryParse(text, out var spec))
        {
            tcSpec = spec;
            ResetClocksForTc();
            UpdateClocks();
            vm.SetStatus($"Time control: {spec.Raw}.");
        }
        else
        {
            vm.SetStatus($"Invalid time control '{text}' (use 3+2, 0:30+1, movetime=1000, nodes=400).");
        }
    }

    void OnCustomTcCompleted(object? sender, EventArgs e)
    {
        if (TimeControlSpec.TryParse(CustomTcEntry.Text, out var spec))
        {
            tcSpec = spec;
            ResetClocksForTc();
            UpdateClocks();
            vm.SetStatus($"Time control: {spec.Raw}.");
        }
    }

    void OnPlayAsPicked(object? sender, EventArgs e)
    {
        if (pickerInitializing)
            return;
        playAsChoice = PlayAsPicker.SelectedItem as string ?? "White";
        playerSide = ResolveHumanSide();
        UpdatePlayerBars();
        vm.SetStatus(playAsChoice == "Random"
            ? $"Play as Random → {(playerSide == Side.White ? "White" : "Black")}."
            : $"Playing as {playAsChoice}.");
        if (playAsChoice != "Random")
            _ = MaybeAutoEngineMoveAsync();
    }

    Side ResolveHumanSide()
    {
        if (playAsChoice == "Black")
            return Side.Black;
        if (playAsChoice == "Random")
            return Random.Shared.Next(2) == 0 ? Side.White : Side.Black;
        return Side.White;
    }

    async Task MaybeAutoEngineMoveAsync()
    {
        if (!autoReply || watchOn || engineThinking || localGameOver || vm.GameOver ||
            !sessionReady || session is null)
            return;
        if (vm.State.SideToMove != playerSide)
            await EngineMoveAsync();
    }

    void ResetClocksForTc()
    {
        whiteMs = blackMs = tcSpec.IsClock ? tcSpec.InitialMs : 0;
        clockRunning = false;
        lastClockTickTicks = Stopwatch.GetTimestamp();
    }

    void StartClock()
    {
        if (!tcSpec.IsClock)
        {
            clockRunning = false;
            return;
        }
        lastClockTickTicks = Stopwatch.GetTimestamp();
        clockRunning = true;
    }

    void AddIncrement(Side mover)
    {
        if (!tcSpec.IsClock)
            return;
        if (mover == Side.White)
            whiteMs = (int)Math.Min(int.MaxValue, (long)whiteMs + tcSpec.IncrementMs);
        else
            blackMs = (int)Math.Min(int.MaxValue, (long)blackMs + tcSpec.IncrementMs);
    }

    async Task FlagAsync(Side loser)
    {
        if (localGameOver || vm.GameOver)
            return;
        localGameOver = true;
        localGameOverResult = loser == Side.White ? "0-1" : "1-0";
        localGameOverReason = $"{localGameOverResult} (time)";
        clockRunning = false;
        var msg = loser == Side.White ? "White lost on time." : "Black lost on time.";
        if (watchOn)
        {
            await StopActivePlayAndWatchAsync();
            vm.SetStatus(msg + " Watch stopped.");
        }
        else
        {
            if (engineThinking && session is not null)
            {
                engineThinking = false;
                try { await session.EngineStopAsync("play"); } catch { }
            }
            vm.SetStatus(msg);
        }
        RefreshHistory();
        UpdatePlayerBars();
        UpdateClocks();
    }

    // --- console / sound / clocks -------------------------------------------

    void OnConsoleClicked(object? sender, EventArgs e)
    {
        consoleVisible = !consoleVisible;
        ConsoleSplitter.IsVisible = consoleVisible;
        ConsoleDock.IsVisible = consoleVisible;
        if (consoleVisible)
            ApplyConsoleHeight();
        ConsoleButton.Text = consoleVisible ? "Hide console" : "Console";
        if (consoleVisible)
            FlushConsole();
    }

    void HookSplitters()
    {
        MainWorkspaceGrid.SizeChanged += (_, _) => ApplyMainLayout();
        Root.SizeChanged += (_, _) =>
        {
            if (consoleVisible) ApplyConsoleHeight();
        };

        MainBoardSplitter.DragStarted += () =>
            rightDockDragStart = RightDock.Width > 0 ? RightDock.Width : RightDock.WidthRequest;
        MainBoardSplitter.DragDelta += delta =>
        {
            var w = MainWorkspaceGrid.Width;
            if (w <= 0) return;
            var (size, ratio) = SplitLayout.ApplyDrag(
                w, rightDockDragStart, delta, invertDelta: true,
                minTarget: 260, minOther: 260, reserved: 60);
            AppState.Layout.MainRightDockRatio = ratio;
            RightDock.WidthRequest = size;
            Board.Repaint();
            EvalBar.Repaint();
            EvalGraph.Repaint();
        };
        MainBoardSplitter.DragCompleted += () => AppState.Layout.Save();
        MainBoardSplitter.ResetRequested += () =>
        {
            AppState.Layout.MainRightDockRatio = LayoutPreferences.DefaultMainRightDockRatio;
            ApplyMainLayout();
            AppState.Layout.Save();
        };

        ConsoleSplitter.DragStarted += () =>
            consoleDragStart = ConsoleDock.HeightRequest > 0 ? ConsoleDock.HeightRequest : LayoutPreferences.DefaultMainConsoleHeight;
        ConsoleSplitter.DragDelta += delta =>
        {
            var h = Root.Height;
            if (h <= 0) return;
            var clamped = SplitLayout.ClampFixed(consoleDragStart - delta, 80, 360, h, minOther: 320);
            AppState.Layout.MainConsoleHeight = clamped;
            ConsoleDock.HeightRequest = clamped;
            Board.Repaint();
            EvalBar.Repaint();
        };
        ConsoleSplitter.DragCompleted += () => AppState.Layout.Save();
        ConsoleSplitter.ResetRequested += () =>
        {
            AppState.Layout.MainConsoleHeight = LayoutPreferences.DefaultMainConsoleHeight;
            ApplyConsoleHeight();
            AppState.Layout.Save();
        };
    }

    void ApplyMainLayout()
    {
        var w = MainWorkspaceGrid.Width;
        if (w <= 0) return;
        var size = SplitLayout.ResolveSize(w, AppState.Layout.MainRightDockRatio, minTarget: 260, minOther: 260, reserved: 60);
        if (Math.Abs(RightDock.WidthRequest - size) > 0.5)
            RightDock.WidthRequest = size;
    }

    void ApplyConsoleHeight()
    {
        var h = Root.Height;
        var size = h > 0
            ? SplitLayout.ClampFixed(AppState.Layout.MainConsoleHeight, 80, 360, h, minOther: 320)
            : AppState.Layout.MainConsoleHeight;
        if (Math.Abs(ConsoleDock.HeightRequest - size) > 0.5)
            ConsoleDock.HeightRequest = size;
    }

    void OnSoundClicked(object? sender, EventArgs e)
    {
        sounds.Muted = !sounds.Muted;
        SoundButton.Text = sounds.Muted ? "Sound: Off" : "Sound: On";
        vm.SetStatus(sounds.Muted ? "Sounds muted." : "Sounds on.");
    }

    void QueueConsoleLine(string line)
    {
        pendingConsoleLines.Enqueue(line);
        while (pendingConsoleLines.Count > 500)
            pendingConsoleLines.TryDequeue(out _);
        if (consoleVisible && Interlocked.Exchange(ref consoleFlushScheduled, 1) == 0)
            MainThread.BeginInvokeOnMainThread(FlushConsole);
    }

    void FlushConsole()
    {
        try
        {
            var added = false;
            while (pendingConsoleLines.TryDequeue(out var line))
            {
                console.AppendLine(line);
                added = true;
            }
            if (console.Length > 24000)
                console.Remove(0, console.Length - 24000);
            if (consoleVisible && (added || string.IsNullOrEmpty(ConsoleLabel.Text)))
            {
                ConsoleLabel.Text = console.ToString();
                try { _ = ConsoleScroll.ScrollToAsync(0, ConsoleScroll.ContentSize.Height, false); } catch { }
            }
        }
        finally
        {
            Interlocked.Exchange(ref consoleFlushScheduled, 0);
            if (consoleVisible && !pendingConsoleLines.IsEmpty && Interlocked.Exchange(ref consoleFlushScheduled, 1) == 0)
                MainThread.BeginInvokeOnMainThread(FlushConsole);
        }
    }

    void ClearPendingAnalysisInfo()
    {
        foreach (var key in pendingEngineInfo.Keys)
            if (key.Engine == "analysis")
                pendingEngineInfo.TryRemove(key, out _);
    }

    void ResetAnalysisUi()
    {
        ClearPendingAnalysisInfo();
        vm.ResetAnalysis();
    }

    void QueueEngineInfo(EngineInfo info)
    {
        pendingEngineInfo[(info.Engine, info.MultiPv)] = info;
        ScheduleEngineInfoFlush();
    }

    // Coalesce high-rate UCI info into ~2 UI updates/sec: each update repaints
    // the board arrow/eval bar/graph surfaces, so unthrottled engine streams
    // churn large canvas buffers and inflate native memory during long analysis.
    void ScheduleEngineInfoFlush()
    {
        if (Interlocked.Exchange(ref infoFlushScheduled, 1) != 0)
            return;
        var last = Volatile.Read(ref lastInfoFlushTicks);
        var elapsedMs = last == 0 ? EngineInfoFlushMs
            : (Stopwatch.GetTimestamp() - last) * 1000.0 / Stopwatch.Frequency;
        var delayMs = (int)Math.Max(0, EngineInfoFlushMs - elapsedMs);
        if (delayMs <= 0)
        {
            MainThread.BeginInvokeOnMainThread(FlushEngineInfo);
            return;
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(delayMs).ConfigureAwait(false);
            MainThread.BeginInvokeOnMainThread(FlushEngineInfo);
        });
    }

    void FlushEngineInfo()
    {
        var analysisAllowed = analysisOn;
        try
        {
            var any = false;
            foreach (var key in pendingEngineInfo.Keys)
            {
                if (pendingEngineInfo.TryRemove(key, out var info))
                {
                    if (info.Engine == "analysis")
                    {
                        // Drop stale analysis info that raced with Stop analysis
                        // (otherwise an old throttle flush repopulates cleared UI).
                        if (!analysisAllowed) continue;
                        vm.UpdateAnalysis(info);
                    }
                    else
                    {
                        Side? side = info.Engine == "engineA" ? Side.White
                            : info.Engine == "engineB" ? Side.Black
                            : (playerSide == Side.White ? Side.Black : Side.White);
                        vm.ApplyPlayInfo(info, side);
                    }
                    any = true;
                }
            }
            Volatile.Write(ref lastInfoFlushTicks, Stopwatch.GetTimestamp());
            if (any)
                SyncAllLabels();
        }
        finally
        {
            Interlocked.Exchange(ref infoFlushScheduled, 0);
            if (!pendingEngineInfo.IsEmpty)
                ScheduleEngineInfoFlush();
        }
    }

    void TickClock()
    {
        if (!pageVisible)
        {
            lastClockTickTicks = Stopwatch.GetTimestamp();
            return;
        }
        // Infinite analysis is a side mode: pause the local game clock so a
        // 5-minute analysis session cannot flag the game on time. Resetting
        // lastClockTickTicks keeps the paused interval out of the next tick.
        if (analysisOn)
        {
            lastClockTickTicks = Stopwatch.GetTimestamp();
            return;
        }
        if (!tcSpec.IsClock || !clockRunning || !sessionReady || vm.GameOver || localGameOver || vm.BoardState is null)
            return;
        var now = Stopwatch.GetTimestamp();
        var elapsedMs = (now - lastClockTickTicks) * 1000.0 / Stopwatch.Frequency;
        lastClockTickTicks = now;
        if (elapsedMs < 1.0)
            return;
        if (elapsedMs > 500.0)
            elapsedMs = 500.0; // avoid a huge jump after a UI stall
        var delta = (int)Math.Round(elapsedMs);
        if (vm.State.SideToMove == Side.White)
            whiteMs = Math.Max(0, whiteMs - delta);
        else
            blackMs = Math.Max(0, blackMs - delta);
        UpdateClocks();
        if (whiteMs <= 0 || blackMs <= 0)
        {
            clockRunning = false;
            _ = FlagAsync(whiteMs <= 0 ? Side.White : Side.Black);
        }
    }

    // --- board setup / position editor ---------------------------------------

    void BuildSetupPalette()
    {
        var whites = new (Piece Piece, string Glyph)[]
        {
            (new(Side.White, PieceKind.King), "♔"),
            (new(Side.White, PieceKind.Queen), "♕"),
            (new(Side.White, PieceKind.Rook), "♖"),
            (new(Side.White, PieceKind.Bishop), "♗"),
            (new(Side.White, PieceKind.Knight), "♘"),
            (new(Side.White, PieceKind.Pawn), "♙"),
        };
        var blacks = new (Piece Piece, string Glyph)[]
        {
            (new(Side.Black, PieceKind.King), "♚\uFE0E"),
            (new(Side.Black, PieceKind.Queen), "♛\uFE0E"),
            (new(Side.Black, PieceKind.Rook), "♜\uFE0E"),
            (new(Side.Black, PieceKind.Bishop), "♝\uFE0E"),
            (new(Side.Black, PieceKind.Knight), "♞\uFE0E"),
            (new(Side.Black, PieceKind.Pawn), "♟\uFE0E"),
        };
        Button MakeBtn(Piece p, string glyph)
        {
            var btn = new Button
            {
                Text = glyph,
                FontFamily = "Segoe UI Symbol",
                FontSize = 18,
                WidthRequest = 42,
                HeightRequest = 38,
                MinimumWidthRequest = 42,
                MinimumHeightRequest = 38,
                Padding = new Thickness(0),
                CornerRadius = 6,
            };
            btn.Clicked += (_, _) => SelectSetupBrush(p);
            setupPaletteButtons.Add((btn, p));
            return btn;
        }
        foreach (var (p, g) in whites) SetupWhitePalette.Children.Add(MakeBtn(p, g));
        foreach (var (p, g) in blacks) SetupBlackPalette.Children.Add(MakeBtn(p, g));
        setupPaletteButtons.Add((SetupEraseButton, null));
    }

    void ApplyBoardSetupTheme(Theme t, Color panel, Color card, Color border, Color text, Color muted, Color accent, Color accentText)
    {
        BoardSetupCard.BackgroundColor = panel;
        BoardSetupCard.Stroke = new SolidColorBrush(border);
        BoardSetupTitle.TextColor = text;
        BoardSetupHint.TextColor = muted;
        SetupPaletteLabel.TextColor = text;
        SetupSideLabel.TextColor = muted;
        SetupCastleLabel.TextColor = muted;
        foreach (var lbl in new[] { SetupWKLbl, SetupWQLbl, SetupBKLbl, SetupBQLbl })
            lbl.TextColor = text;
        SetupSidePicker.BackgroundColor = card;
        SetupSidePicker.TextColor = text;
        SetupFenPreview.TextColor = muted;
        foreach (var b in new[] { SetupStartButton, SetupClearButton, SetupCancelButton })
        {
            b.BackgroundColor = card;
            b.TextColor = text;
        }
        SetupApplyButton.BackgroundColor = accent;
        SetupApplyButton.TextColor = accentText;
        SetupBoardCanvas.Theme = t;
        RefreshSetupPaletteTheme();
        SetupBoardCanvas.Repaint();
    }

    void RefreshSetupPaletteTheme()
    {
        var t = vm.Theme;
        var card = Color.FromArgb(t.Card);
        var text = Color.FromArgb(t.Text);
        var accent = Color.FromArgb(t.Accent);
        var accentText = Color.FromArgb(t.AccentText);
        foreach (var (btn, piece) in setupPaletteButtons)
        {
            var active = Equals(SetupBoardCanvas.ActiveBrush, piece);
            btn.BackgroundColor = active ? accent : card;
            btn.TextColor = active ? accentText : text;
        }
    }

    void SelectSetupBrush(Piece? piece)
    {
        SetupBoardCanvas.ActiveBrush = piece;
        RefreshSetupPaletteTheme();
    }

    void OnSetupBoardClicked(object? sender, EventArgs e)
    {
        if (!sessionReady || session is null) { vm.SetStatus("No fastchess session."); return; }
        var fen = string.IsNullOrWhiteSpace(vm.CurrentFen) ? BoardSetupModel.StartPositionFen : vm.CurrentFen;
        SetupBoardCanvas.Model.LoadFen(fen);
        SetupBoardCanvas.Flipped = vm.Flipped;
        SetupBoardCanvas.Theme = vm.Theme;
        SyncSetupControlsFromModel();
        SetupErrorLabel.IsVisible = false;
        BoardSetupOverlay.IsVisible = true;
        SetupBoardCanvas.Repaint();
    }

    void SyncSetupControlsFromModel()
    {
        setupSyncing = true;
        try
        {
            var m = SetupBoardCanvas.Model;
            SetupSidePicker.SelectedIndex = m.SideToMove == Side.Black ? 1 : 0;
            SetupWKCheck.IsChecked = m.WhiteCastleK;
            SetupWQCheck.IsChecked = m.WhiteCastleQ;
            SetupBKCheck.IsChecked = m.BlackCastleK;
            SetupBQCheck.IsChecked = m.BlackCastleQ;
            RefreshSetupPreview();
        }
        finally
        {
            setupSyncing = false;
        }
    }

    void RefreshSetupPreview()
    {
        var fen = SetupBoardCanvas.Model.ToFen();
        SetupFenPreview.Text = fen;
        var err = SetupBoardCanvas.Model.ValidateBasic();
        SetupErrorLabel.Text = err ?? string.Empty;
        SetupErrorLabel.IsVisible = err is not null;
    }

    void OnSetupEraseClicked(object? sender, EventArgs e) => SelectSetupBrush(null);

    void OnSetupStartClicked(object? sender, EventArgs e)
    {
        SetupBoardCanvas.Model.LoadStartPosition();
        SyncSetupControlsFromModel();
        SetupBoardCanvas.Repaint();
    }

    void OnSetupClearClicked(object? sender, EventArgs e)
    {
        SetupBoardCanvas.Model.Clear();
        SyncSetupControlsFromModel();
        SetupBoardCanvas.Repaint();
    }

    void OnSetupMetaChanged(object? sender, EventArgs e)
    {
        if (setupSyncing) return;
        SetupBoardCanvas.Model.SideToMove = SetupSidePicker.SelectedIndex == 1 ? Side.Black : Side.White;
        RefreshSetupPreview();
    }

    void OnSetupCastleChanged(object? sender, CheckedChangedEventArgs e)
    {
        if (setupSyncing) return;
        var m = SetupBoardCanvas.Model;
        m.WhiteCastleK = SetupWKCheck.IsChecked;
        m.WhiteCastleQ = SetupWQCheck.IsChecked;
        m.BlackCastleK = SetupBKCheck.IsChecked;
        m.BlackCastleQ = SetupBQCheck.IsChecked;
        RefreshSetupPreview();
    }

    void OnSetupCancelClicked(object? sender, EventArgs e)
    {
        BoardSetupOverlay.IsVisible = false;
    }

    async void OnSetupApplyClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        var err = SetupBoardCanvas.Model.ValidateBasic();
        if (err is not null)
        {
            SetupErrorLabel.Text = err;
            SetupErrorLabel.IsVisible = true;
            return;
        }
        var fen = SetupBoardCanvas.Model.ToFen();
        try
        {
            await StopActivePlayAndWatchAsync();
            watchShown = false;
            customBookOpeningLabel = null;
            importedWhiteName = importedBlackName = null;
            var st = await session.SetPositionAsync(fen);
            ClearLocalGameOver();
            vm.ClearTelemetry();
            Board.ClearAnnotations();
            ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            BoardSetupOverlay.IsVisible = false;
            vm.SetStatus(st.GameOver
                ? $"Game over: {st.Result} ({st.Termination})"
                : "Position applied from Board Setup.");
        }
        catch (Exception ex)
        {
            SetupErrorLabel.Text = $"Position rejected: {ex.Message}";
            SetupErrorLabel.IsVisible = true;
        }
    }

    // --- quick Engine vs Engine match + opening / book picker ----------------

    static readonly string[] EvELimitModes = { "TC", "Nodes", "Movetime (ms)" };
    static readonly string[] EvEOpeningModes =
    {
        "Start position",
        "Current board",
        "Named opening (ECO)",
        "Opening book (.epd / .pgn)",
    };

    void InitEvEControls()
    {
        eveSyncing = true;
        EvELimitModePicker.ItemsSource = EvELimitModes;
        EvELimitModePicker.SelectedIndex = 0;
        EvEOpeningModePicker.ItemsSource = EvEOpeningModes;
        EvEOpeningModePicker.SelectedIndex = 0;
        eveSyncing = false;
    }

    void ApplyEvETheme(Theme t, Color panel, Color card, Color border, Color text, Color muted, Color accent, Color accentText)
    {
        var borderBrush = new SolidColorBrush(border);
        EngineMatchCard.BackgroundColor = panel;
        EngineMatchCard.Stroke = borderBrush;
        EvEOpeningListCard.BackgroundColor = Color.FromArgb(t.Background);
        EvEOpeningListCard.Stroke = borderBrush;
        EvETitleLabel.TextColor = text;
        EvEHintLabel.TextColor = muted;
        EvEOpeningSelectedLabel.TextColor = muted;
        foreach (var cap in new[] { EvEWhiteCaption, EvEBlackCaption, EvELimitCaption, EvEOpeningCaption })
            cap.TextColor = muted;
        foreach (var p in new[] { EvEWhitePicker, EvEBlackPicker, EvELimitModePicker, EvEOpeningModePicker })
        {
            p.BackgroundColor = card;
            p.TextColor = text;
        }
        foreach (var e in new[] { EvELimitValueEntry, EvEBookPathEntry, EvEOpeningFilterEntry })
        {
            e.BackgroundColor = card;
            e.TextColor = text;
            e.PlaceholderColor = muted;
        }
        foreach (var b in new[] { EvESwapButton, EvEBookBrowseButton, EvERandomOpeningButton, EvELoadOpeningOnlyButton, EvECancelButton })
        {
            b.BackgroundColor = card;
            b.TextColor = text;
        }
        EvEStartButton.BackgroundColor = accent;
        EvEStartButton.TextColor = accentText;
        if (EngineMatchOverlay.IsVisible && EvEOpeningSection.IsVisible)
            RefreshEvEOpeningList();
    }

    async void OnEngineMatchClicked(object? sender, EventArgs e)
    {
        if (watchOn)
        {
            await StopWatchAsync("Engine match stopped.");
            return;
        }
        OpenEngineMatchDialog();
    }

    void OpenEngineMatchDialog()
    {
        var names = registry.Engines.Select(r => r.Name).ToList();
        eveSyncing = true;
        EvEWhitePicker.ItemsSource = names;
        EvEBlackPicker.ItemsSource = names;
        if (names.Count > 0)
        {
            var curW = EnginePicker.SelectedItem as string;
            var curB = OpponentPicker.SelectedItem as string;
            EvEWhitePicker.SelectedItem = curW is not null && names.Contains(curW) ? curW : names[0];
            if (curB is not null && names.Contains(curB))
                EvEBlackPicker.SelectedItem = curB;
            else
                EvEBlackPicker.SelectedItem = names.Count > 1 ? names[1] : names[0];
        }

        switch (tcSpec.Kind)
        {
            case TimeControlKind.Nodes:
                EvELimitModePicker.SelectedIndex = 1;
                EvELimitValueEntry.Text = tcSpec.FixedLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
                EvELimitValueEntry.Placeholder = "nodes/move (e.g. 1000, 10k)";
                break;
            case TimeControlKind.Movetime:
                EvELimitModePicker.SelectedIndex = 2;
                EvELimitValueEntry.Text = tcSpec.FixedLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
                EvELimitValueEntry.Placeholder = "ms/move (e.g. 500, 1000)";
                break;
            default:
                EvELimitModePicker.SelectedIndex = 0;
                EvELimitValueEntry.Text = tcSpec.Raw;
                EvELimitValueEntry.Placeholder = "e.g. 5:00+0, 3:00+2, 10+0.1";
                break;
        }

        if (loadedFileBook is not null)
            EvEBookPathEntry.Text = loadedFileBook.SourcePath ?? loadedFileBook.Name;
        EvEErrorLabel.IsVisible = false;
        eveSyncing = false;

        SyncEvEOpeningModeUi();
        EngineMatchOverlay.IsVisible = true;
        ApplyTheme();
    }

    void OnEvESwapClicked(object? sender, EventArgs e)
    {
        var w = EvEWhitePicker.SelectedItem;
        var b = EvEBlackPicker.SelectedItem;
        EvEWhitePicker.SelectedItem = b;
        EvEBlackPicker.SelectedItem = w;
    }

    void OnEvELimitModeChanged(object? sender, EventArgs e)
    {
        if (eveSyncing) return;
        switch (EvELimitModePicker.SelectedIndex)
        {
            case 1:
                EvELimitValueEntry.Placeholder = "nodes/move (e.g. 1000, 10k)";
                if (!FastChessGui.Tournaments.TournamentArgs.TryParseNodeCount(EvELimitValueEntry.Text, out _))
                    EvELimitValueEntry.Text = "1000";
                break;
            case 2:
                EvELimitValueEntry.Placeholder = "ms/move (e.g. 500, 1000)";
                if (!int.TryParse(EvELimitValueEntry.Text, out var ms) || ms <= 0)
                    EvELimitValueEntry.Text = "1000";
                break;
            default:
                EvELimitValueEntry.Placeholder = "e.g. 5:00+0, 3:00+2, 10+0.1";
                if (!TimeControlSpec.TryParse(EvELimitValueEntry.Text, out var sp) || !sp.IsClock)
                    EvELimitValueEntry.Text = "5:00+0";
                break;
        }
    }

    void OnEvEOpeningModeChanged(object? sender, EventArgs e)
    {
        if (eveSyncing) return;
        selectedEvEOpening = null;
        EvEOpeningFilterEntry.Text = string.Empty;
        SyncEvEOpeningModeUi();
    }

    OpeningBook? ActiveEvEBook() => EvEOpeningModePicker.SelectedIndex switch
    {
        2 => ecoOpeningBook,
        3 => loadedFileBook,
        _ => null,
    };

    void SyncEvEOpeningModeUi()
    {
        var idx = EvEOpeningModePicker.SelectedIndex;
        var showBrowser = idx is 2 or 3;
        EvEOpeningSection.IsVisible = showBrowser;
        EvEBookFileBar.IsVisible = idx == 3;
        EvELoadOpeningOnlyButton.IsVisible = showBrowser;
        if (showBrowser)
            RefreshEvEOpeningList();
    }

    async void OnEvEBrowseBookClicked(object? sender, EventArgs e)
    {
        try
        {
            var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select opening book (.epd or .pgn)" });
            if (r is null) return;
            var book = OpeningBook.LoadFile(r.FullPath);
            if (book.Entries.Count == 0)
            {
                EvEErrorLabel.Text = $"No valid openings found in '{r.FileName}'.";
                EvEErrorLabel.IsVisible = true;
                return;
            }
            loadedFileBook = book;
            selectedEvEOpening = book.Entries[0];
            EvEBookPathEntry.Text = r.FullPath;
            EvEErrorLabel.IsVisible = false;
            RefreshEvEOpeningList();
        }
        catch (Exception ex)
        {
            EvEErrorLabel.Text = $"Book load failed: {ex.Message}";
            EvEErrorLabel.IsVisible = true;
        }
    }

    void OnEvEOpeningFilterChanged(object? sender, TextChangedEventArgs e)
    {
        if (eveSyncing || !EvEOpeningSection.IsVisible) return;
        RefreshEvEOpeningList();
    }

    void OnEvERandomOpeningClicked(object? sender, EventArgs e)
    {
        var book = ActiveEvEBook();
        if (book is null || book.Entries.Count == 0)
        {
            EvEErrorLabel.Text = "Load an opening book file (.epd or .pgn) first.";
            EvEErrorLabel.IsVisible = true;
            return;
        }
        var pool = string.IsNullOrWhiteSpace(EvEOpeningFilterEntry.Text)
            ? book.Entries
            : book.Search(EvEOpeningFilterEntry.Text);
        if (pool.Count == 0) pool = book.Entries;
        selectedEvEOpening = pool[Random.Shared.Next(pool.Count)];
        EvEErrorLabel.IsVisible = false;
        RefreshEvEOpeningList();
    }

    void RefreshEvEOpeningList()
    {
        const int maxRendered = 60;
        UiHelpers.DisconnectAndClear(EvEOpeningList);
        var book = ActiveEvEBook();
        if (book is null)
        {
            EvEOpeningSelectedLabel.Text = "Browse to load an .epd or .pgn opening book.";
            return;
        }
        var matches = book.Search(EvEOpeningFilterEntry.Text, maxResults: maxRendered);
        if (selectedEvEOpening is null && matches.Count > 0)
            selectedEvEOpening = matches[0];

        var selectedText = selectedEvEOpening is not null
            ? $"Selected: {selectedEvEOpening.Label}"
            : "No opening selected";
        var countText = matches.Count >= maxRendered && book.Entries.Count > maxRendered
            ? $" (showing first {maxRendered} of {book.Entries.Count} — type to filter or click Random)"
            : $" ({matches.Count} of {book.Entries.Count})";
        EvEOpeningSelectedLabel.Text = selectedText + countText;

        var t = vm.Theme;
        var card = Color.FromArgb(t.Card);
        var text = Color.FromArgb(t.Text);
        var accent = Color.FromArgb(t.Accent);
        var accentText = Color.FromArgb(t.AccentText);

        foreach (var entry in matches)
        {
            var isSelected = selectedEvEOpening is not null && selectedEvEOpening.Index == entry.Index &&
                             selectedEvEOpening.Label == entry.Label;
            var btn = new Button
            {
                Text = entry.Label,
                FontSize = 11,
                HeightRequest = 28,
                MinimumHeightRequest = 28,
                Padding = new Thickness(8, 0),
                CornerRadius = 6,
                HorizontalOptions = LayoutOptions.Fill,
                LineBreakMode = LineBreakMode.TailTruncation,
                BackgroundColor = isSelected ? accent : card,
                TextColor = isSelected ? accentText : text,
                CommandParameter = entry,
            };
            btn.Clicked += OnEvEOpeningItemClicked;
            EvEOpeningList.Children.Add(btn);
        }
    }

    void OnEvEOpeningItemClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: OpeningBookEntry entry })
        {
            selectedEvEOpening = entry;
            EvEErrorLabel.IsVisible = false;
            RefreshEvEOpeningList();
        }
    }

    bool TryApplyEvELimit(out string? error)
    {
        error = null;
        var raw = (EvELimitValueEntry.Text ?? string.Empty).Trim();
        var specText = EvELimitModePicker.SelectedIndex switch
        {
            1 => raw.StartsWith("nodes=", StringComparison.OrdinalIgnoreCase) ? raw : $"nodes={raw}",
            2 => raw.StartsWith("movetime=", StringComparison.OrdinalIgnoreCase) ? raw : $"movetime={raw}",
            _ => raw,
        };
        if (!TimeControlSpec.TryParse(specText, out var parsed))
        {
            error = $"Invalid search limit '{raw}'.";
            return false;
        }
        tcSpec = parsed;
        pickerInitializing = true;
        if (TimeControlSpec.Presets.Contains(parsed.Raw))
        {
            TcPicker.SelectedItem = parsed.Raw;
            CustomTcEntry.IsVisible = false;
        }
        else
        {
            TcPicker.SelectedItem = "Custom…";
            CustomTcEntry.Text = parsed.Raw;
            CustomTcEntry.IsVisible = true;
        }
        pickerInitializing = false;
        return true;
    }

    async void OnEvELoadOpeningOnlyClicked(object? sender, EventArgs e)
    {
        if (session is null || !sessionReady) return;
        if (selectedEvEOpening is null)
        {
            EvEErrorLabel.Text = "Select or randomize an opening first.";
            EvEErrorLabel.IsVisible = true;
            return;
        }
        try
        {
            await StopActivePlayAndWatchAsync();
            watchShown = false;
            importedWhiteName = importedBlackName = null;
            var st = await ApplyOpeningEntryToSessionAsync(selectedEvEOpening);
            ClearLocalGameOver();
            vm.ClearTelemetry();
            Board.ClearAnnotations();
            ResetClocksForTc();
            ApplyDaemonState(st, isMove: false);
            if (playLoaded) await session.EngineNewGameAsync("play");
            await SyncAnalysisForNewPositionAsync();
            EngineMatchOverlay.IsVisible = false;
            vm.SetStatus($"Loaded opening: {selectedEvEOpening.Label}");
        }
        catch (Exception ex)
        {
            EvEErrorLabel.Text = $"Could not load opening: {ex.Message}";
            EvEErrorLabel.IsVisible = true;
        }
    }

    void OnEvECancelClicked(object? sender, EventArgs e)
    {
        EngineMatchOverlay.IsVisible = false;
    }

    async void OnEvEStartClicked(object? sender, EventArgs e)
    {
        if (EvEWhitePicker.SelectedItem is not string white || EvEBlackPicker.SelectedItem is not string black)
        {
            EvEErrorLabel.Text = "Add at least one engine in Engines… first, then choose White and Black.";
            EvEErrorLabel.IsVisible = true;
            return;
        }
        if (!TryApplyEvELimit(out var limitErr))
        {
            EvEErrorLabel.Text = limitErr;
            EvEErrorLabel.IsVisible = true;
            return;
        }

        var modeIdx = EvEOpeningModePicker.SelectedIndex;
        OpeningBookEntry? opening = null;
        if (modeIdx is 2 or 3)
        {
            if (selectedEvEOpening is null)
            {
                EvEErrorLabel.Text = modeIdx == 3
                    ? "Browse to load an .epd or .pgn opening book first."
                    : "Select a named opening from the list or click Random.";
                EvEErrorLabel.IsVisible = true;
                return;
            }
            opening = selectedEvEOpening;
        }

        refreshingEngines = true;
        EnginePicker.SelectedItem = white;
        OpponentPicker.SelectedItem = black;
        refreshingEngines = false;

        EngineMatchOverlay.IsVisible = false;
        await StartEngineMatchAsync(useCurrentPosition: modeIdx == 1, openingEntry: opening);
    }

    // m:ss above 20s, m:ss.t under 20s (e.g. 0:19.9).
    static string FormatClock(int ms)
    {
        var clamped = Math.Max(0, ms);
        if (clamped < 20_000)
            return $"{clamped / 60_000}:{(clamped % 60_000) / 1000:00}.{clamped % 1000 / 100}";
        var total = clamped / 1000;
        return $"{total / 60}:{total % 60:D2}";
    }
}
