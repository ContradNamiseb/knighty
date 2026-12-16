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
    readonly MainViewModel watchVm = new(AppState.Themes);
    FastChessRunner? runner;
    bool running;
    int gamesPlayed;
    int totalGames;
    int? watchedGameId;
    bool autoFollow = true;

    public TournamentPage()
    {
        InitializeComponent();
        TypePicker.ItemsSource = new[] { "roundrobin", "gauntlet" };
        TypePicker.SelectedIndex = 0;
        BookFormatPicker.ItemsSource = new[] { "epd", "pgn" };
        BookFormatPicker.SelectedIndex = 0;
        StandingsList.ItemsSource = standings;
        WatchBoard.ViewModel = watchVm;
        WatchEvalBar.ViewModel = watchVm;
        watchVm.PropertyChanged += (_, e) => SyncWatchLabel(e.PropertyName);
        AppState.Themes.Changed += (_, _) => ApplyTheme();
        ResetWatchView();
        ApplyTheme();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        registry.Reload();
        EngineList.ItemsSource = registry.Engines.ToList();
        ApplyTheme();
        WatchBoard.InvalidateSurface();
        WatchEvalBar.InvalidateSurface();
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
            foreach (var b in new[] { BackButton, FlipWatchButton, BookButton, PgnButton, ConfigOutButton, ConfigInButton })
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
            foreach (var p in new[] { TypePicker, BookFormatPicker })
            {
                p.BackgroundColor = card;
                p.TextColor = text;
            }
            foreach (var cardBorder in new[] { WatchCard, ControlCard, WatchNotationCard })
            {
                cardBorder.BackgroundColor = panel;
                cardBorder.Stroke = border;
            }
            StartButton.BackgroundColor = accent;
            StartButton.TextColor = accentText;
            StopButton.BackgroundColor = card;
            StopButton.TextColor = text;
            WatchTitleLabel.TextColor = text;
            WatchEvalLabel.TextColor = accent;
            WatchEngineLabel.TextColor = muted;
            WatchFooterLabel.TextColor = muted;
            WatchNotationScroll.BackgroundColor = panel;
            StandingsList.BackgroundColor = panel;
            SyncWatchTheme();
            WatchBoard.InvalidateSurface();
            WatchEvalBar.InvalidateSurface();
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
    }

    void SyncWatchLabel(string? name)
    {
        switch (name)
        {
            case nameof(MainViewModel.EvalText):
                WatchEvalLabel.Text = watchVm.EvalText;
                WatchEvalBar.InvalidateSurface();
                break;
            case nameof(MainViewModel.EngineText):
                WatchEngineLabel.Text = watchVm.EngineText;
                break;
            case nameof(MainViewModel.Selected):
            case nameof(MainViewModel.State):
            case nameof(MainViewModel.Arrows):
            case nameof(MainViewModel.Theme):
                WatchBoard.InvalidateSurface();
                break;
        }
    }

    async void OnBackClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("..");

    void OnFlipWatchClicked(object? sender, EventArgs e)
    {
        watchVm.Flip();
        if (watchedGameId is int id && games.TryGetValue(id, out var g))
            UpdateWatchBars(g);
        else
            ResetWatchBars();
        WatchBoard.InvalidateSurface();
        WatchEvalBar.InvalidateSurface();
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
            ConfigFile: resumeConfig,
            ConfigOut: string.IsNullOrWhiteSpace(ConfigOutEntry.Text) ? null : ConfigOutEntry.Text.Trim());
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
                games[g.Game] = new TournamentGameState(g);
                var follow = autoFollow && (watchedGameId is not int w ||
                    !games.TryGetValue(w, out var current) || current.Finished);
                if (follow)
                {
                    watchedGameId = g.Game;
                    SyncWatchBoard();
                }
                RefreshGamesList();
                break;
            case MoveMade m:
                if (games.TryGetValue(m.Game, out var moved))
                {
                    moved.ApplyMove(m);
                    if (watchedGameId == m.Game)
                        SyncWatchBoard();
                    RefreshGamesList();
                }
                break;
            case ThinkingUpdate t:
                if (games.TryGetValue(t.Game, out var thinking))
                {
                    thinking.ApplyThinking(t);
                    if (watchedGameId == t.Game)
                        SyncWatchInfo(thinking);
                }
                break;
            case GameFinished f:
                if (games.TryGetValue(f.Game, out var finished))
                    finished.Finish(f);
                if (watchedGameId == f.Game)
                    SyncWatchBoard();
                RefreshGamesList();
                break;
            case GameAborted a:
                if (games.TryGetValue(a.Game, out var aborted))
                    aborted.Abort(a);
                if (watchedGameId == a.Game)
                    SyncWatchBoard();
                RefreshGamesList();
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

    // --- live watch board ----------------------------------------------------

    void ResetWatchView()
    {
        games.Clear();
        watchedGameId = null;
        autoFollow = true;
        watchVm.ResetAnalysis();
        watchVm.ApplyBoardState(ChessBoardState.Empty);
        watchVm.ApplyWatchInfo(null, null, 0, null, Array.Empty<string>());
        WatchTitleLabel.Text = "Live Watch";
        WatchEvalLabel.Text = watchVm.EvalText;
        WatchEngineLabel.Text = "Start a tournament to watch live games.";
        ResetWatchBars();
        RefreshWatchNotation(null);
        RefreshGamesList();
        WatchBoard.InvalidateSurface();
        WatchEvalBar.InvalidateSurface();
    }

    void OnGameRowClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: int id } && games.ContainsKey(id))
        {
            watchedGameId = id;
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
        watchVm.ApplyBoardState(g.ToBoardState());
        watchVm.ApplyWatchInfo(g.LastEngine, g.LastScore, g.Depth, g.Nodes, g.LastPv);
        WatchTitleLabel.Text = g.Finished
            ? $"Game {g.GameId} · {g.White} vs {g.Black} · {g.Result}"
            : $"Live · Game {g.GameId} · {g.White} vs {g.Black}";
        UpdateWatchBars(g);
        RefreshWatchNotation(g);
        WatchBoard.InvalidateSurface();
        WatchEvalBar.InvalidateSurface();
    }

    // Thinking updates arrive every ~200ms: only refresh eval/arrow labels and
    // canvas surfaces, never rebuild the board state or notation rows.
    void SyncWatchInfo(TournamentGameState g)
    {
        if (watchedGameId != g.GameId)
            return;
        watchVm.ApplyWatchInfo(g.LastEngine, g.LastScore, g.Depth, g.Nodes, g.LastPv);
        WatchBoard.InvalidateSurface();
        WatchEvalBar.InvalidateSurface();
    }

    void UpdateWatchBars(TournamentGameState? g)
    {
        if (g is null)
        {
            ResetWatchBars();
            return;
        }
        var mat = MaterialTracker.Compute(g.Board);
        var topIsWhite = watchVm.Flipped;
        if (topIsWhite)
        {
            TopWatchNameLabel.Text = g.White;
            TopWatchCapturedLabel.Text = CapturedGlyphs(mat.WhiteCaptured, false);
            TopWatchAdvLabel.Text = mat.MaterialBalance > 0 ? $"+{mat.MaterialBalance}" : string.Empty;
            BottomWatchNameLabel.Text = g.Black;
            BottomWatchCapturedLabel.Text = CapturedGlyphs(mat.BlackCaptured, true);
            BottomWatchAdvLabel.Text = mat.MaterialBalance < 0 ? $"+{-mat.MaterialBalance}" : string.Empty;
        }
        else
        {
            TopWatchNameLabel.Text = g.Black;
            TopWatchCapturedLabel.Text = CapturedGlyphs(mat.BlackCaptured, true);
            TopWatchAdvLabel.Text = mat.MaterialBalance < 0 ? $"+{-mat.MaterialBalance}" : string.Empty;
            BottomWatchNameLabel.Text = g.White;
            BottomWatchCapturedLabel.Text = CapturedGlyphs(mat.WhiteCaptured, false);
            BottomWatchAdvLabel.Text = mat.MaterialBalance > 0 ? $"+{mat.MaterialBalance}" : string.Empty;
        }
        TopWatchClockLabel.Text = ClockText(topIsWhite ? g.Wtime : g.Btime);
        BottomWatchClockLabel.Text = ClockText(topIsWhite ? g.Btime : g.Wtime);
        ApplyWatchBarColors(g, topIsWhite);
    }

    void ResetWatchBars()
    {
        TopWatchNameLabel.Text = "Black";
        BottomWatchNameLabel.Text = "White";
        TopWatchCapturedLabel.Text = string.Empty;
        BottomWatchCapturedLabel.Text = string.Empty;
        TopWatchAdvLabel.Text = string.Empty;
        BottomWatchAdvLabel.Text = string.Empty;
        TopWatchClockLabel.Text = "--:--";
        BottomWatchClockLabel.Text = "--:--";
        ApplyWatchBarColors(null, false);
    }

    void ApplyWatchBarColors(TournamentGameState? g, bool topIsWhite)
    {
        var t = AppState.Themes.Current;
        var panel = Color.FromArgb(t.Panel);
        var card = Color.FromArgb(t.Card);
        var border = new SolidColorBrush(Color.FromArgb(t.Border));
        var accent = new SolidColorBrush(Color.FromArgb(t.Accent));
        var text = Color.FromArgb(t.Text);
        var muted = Color.FromArgb(t.Muted);
        foreach (var bar in new[] { TopWatchBar, BottomWatchBar })
        {
            bar.BackgroundColor = panel;
            bar.Stroke = border;
        }
        TopWatchNameLabel.TextColor = text;
        BottomWatchNameLabel.TextColor = text;
        TopWatchCapturedLabel.TextColor = muted;
        BottomWatchCapturedLabel.TextColor = muted;
        TopWatchAdvLabel.TextColor = Color.FromArgb(t.Accent);
        BottomWatchAdvLabel.TextColor = Color.FromArgb(t.Accent);
        foreach (var badge in new[] { TopWatchColorBadge, BottomWatchColorBadge })
            badge.Stroke = border;
        TopWatchColorLabel.Text = topIsWhite ? "♔" : "♚";
        BottomWatchColorLabel.Text = topIsWhite ? "♚" : "♔";
        TopWatchColorBadge.BackgroundColor = Color.FromArgb(topIsWhite ? t.EvalWhite : t.EvalBlack);
        TopWatchColorLabel.TextColor = Color.FromArgb(topIsWhite ? t.EvalBlack : t.EvalWhite);
        BottomWatchColorBadge.BackgroundColor = Color.FromArgb(topIsWhite ? t.EvalBlack : t.EvalWhite);
        BottomWatchColorLabel.TextColor = Color.FromArgb(topIsWhite ? t.EvalWhite : t.EvalBlack);
        foreach (var clock in new[] { TopWatchClockCard, BottomWatchClockCard })
            clock.BackgroundColor = card;
        TopWatchClockLabel.TextColor = text;
        BottomWatchClockLabel.TextColor = text;
        var topActive = g is { Finished: false } && g.Board.SideToMove == (topIsWhite ? Side.White : Side.Black);
        var bottomActive = g is { Finished: false } && !topActive;
        TopWatchClockCard.Stroke = topActive ? accent : border;
        BottomWatchClockCard.Stroke = bottomActive ? accent : border;
        TopWatchClockCard.StrokeThickness = topActive ? 2.5 : 1;
        BottomWatchClockCard.StrokeThickness = bottomActive ? 2.5 : 1;
    }

    void RefreshWatchNotation(TournamentGameState? g)
    {
        var t = AppState.Themes.Current;
        WatchNotationRows.Children.Clear();
        if (g is null || g.Moves.Count == 0)
        {
            WatchNotationRows.Children.Add(new Label
            {
                Text = g is null ? "No game selected yet." : "No moves yet.",
                FontSize = 11,
                TextColor = Color.FromArgb(t.Muted),
                Padding = new Thickness(2, 4),
            });
            return;
        }
        var rows = MovePairRow.Build(g.StartFen, g.ToBoardState().History);
        var lastPly = g.Moves.Count;
        foreach (var row in rows)
        {
            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(28)),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star),
                },
                ColumnSpacing = 2,
            };
            grid.Add(new Label
            {
                Text = $"{row.MoveNumber}.",
                FontSize = 11,
                TextColor = Color.FromArgb(t.Muted),
                VerticalOptions = LayoutOptions.Center,
                HorizontalTextAlignment = TextAlignment.End,
                Padding = new Thickness(0, 0, 2, 0),
            }, 0);
            grid.Add(NotationCell(row.WhiteSan, row.WhitePly, lastPly, t), 1);
            grid.Add(NotationCell(row.BlackSan, row.BlackPly, lastPly, t), 2);
            WatchNotationRows.Children.Add(grid);
        }
        Dispatcher.Dispatch(async () =>
        {
            try { await WatchNotationScroll.ScrollToAsync(0, WatchNotationScroll.ContentSize.Height, false); } catch { }
        });
    }

    static View NotationCell(string? san, int? ply, int lastPly, Theme t)
    {
        if (san is null || ply is null)
            return new BoxView { Color = Colors.Transparent, HeightRequest = 22 };
        var active = ply.Value == lastPly;
        return new Border
        {
            StrokeThickness = 0,
            BackgroundColor = Color.FromArgb(active ? t.Accent : t.Card),
            StrokeShape = new RoundRectangle { CornerRadius = 4 },
            HeightRequest = 22,
            Content = new Label
            {
                Text = san,
                FontSize = 11,
                TextColor = Color.FromArgb(active ? t.AccentText : t.Text),
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
            },
        };
    }

    void RefreshGamesList()
    {
        var t = AppState.Themes.Current;
        GamesList.Children.Clear();
        if (games.Count == 0)
        {
            GamesList.Children.Add(new Label
            {
                Text = "No games yet.",
                FontSize = 11,
                TextColor = Color.FromArgb(t.Muted),
                Padding = new Thickness(2, 3),
            });
            return;
        }
        foreach (var g in games.Values.OrderBy(g => g.GameId))
        {
            var selected = watchedGameId == g.GameId;
            var text = g.Finished
                ? $"#{g.GameId} {g.White} vs {g.Black} · {g.Moves.Count} plies · {g.Result}"
                : $"● #{g.GameId} {g.White} vs {g.Black} · live ply {g.Moves.Count}";
            var btn = new Button
            {
                Text = text,
                FontSize = 11,
                HeightRequest = 28,
                MinimumHeightRequest = 28,
                Padding = new Thickness(8, 0),
                CornerRadius = 6,
                HorizontalOptions = LayoutOptions.Fill,
                LineBreakMode = LineBreakMode.TailTruncation,
                CommandParameter = g.GameId,
                BackgroundColor = selected ? Color.FromArgb(t.Accent) : Color.FromArgb(t.Card),
                TextColor = selected ? Color.FromArgb(t.AccentText) : g.Finished ? Color.FromArgb(t.Muted) : Color.FromArgb(t.Text),
            };
            btn.Clicked += OnGameRowClicked;
            GamesList.Children.Add(btn);
        }
    }

    static string CapturedGlyphs(IReadOnlyList<PieceKind> list, bool capturedWhitePieces)
    {
        if (list.Count == 0) return string.Empty;
        var map = capturedWhitePieces
            ? new[] { "♕", "♖", "♗", "♘", "♙" }
            : new[] { "♛", "♜", "♝", "♞", "♟" };
        return string.Concat(list.Select(k => map[(int)k]));
    }

    static string ClockText(long? ms)
    {
        if (ms is null) return "--:--";
        var s = Math.Max(0, ms.Value) / 1000;
        return $"{s / 60}:{s % 60:D2}";
    }
}
