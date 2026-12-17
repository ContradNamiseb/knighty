using System.Globalization;
using FastChessGui.Models;
using FastChessGui.Session;

namespace FastChessGui;

public partial class EnginesPage : ContentPage
{
    sealed class OptionRow
    {
        public required EngineOptionInfo Schema;
        public required View Control;
    }

    readonly EngineRegistry registry = AppState.Registry;
    readonly List<OptionRow> optionRows = new();
    readonly Dictionary<string, string> workingValues = new();
    List<EngineOptionInfo>? allSchema;
    EngineRecord? selected;
    bool? compliant;
    double formDragStart;

    public EnginesPage()
    {
        InitializeComponent();
        StatusLabel.Text = "Select an engine or add a new one, then Discover & Test.";
        HookSplitters();
        ApplyTheme();
    }

    void HookSplitters()
    {
        EnginesSplitGrid.SizeChanged += (_, _) => ApplyEnginesLayout();
        EnginesSplitter.DragStarted += () =>
            formDragStart = EnginesFormScroll.Height > 0 ? EnginesFormScroll.Height : EnginesFormScroll.HeightRequest;
        EnginesSplitter.DragDelta += delta =>
        {
            var h = EnginesSplitGrid.Height;
            if (h <= 0) return;
            var (size, ratio) = SplitLayout.ApplyDrag(
                h, formDragStart, delta, invertDelta: false,
                minTarget: 160, minOther: 110, reserved: 10);
            AppState.Layout.EnginesFormRatio = ratio;
            EnginesFormScroll.HeightRequest = size;
        };
        EnginesSplitter.DragCompleted += () => AppState.Layout.Save();
        EnginesSplitter.ResetRequested += () =>
        {
            AppState.Layout.EnginesFormRatio = LayoutPreferences.DefaultEnginesFormRatio;
            ApplyEnginesLayout();
            AppState.Layout.Save();
        };
    }

    void ApplyEnginesLayout()
    {
        var h = EnginesSplitGrid.Height;
        if (h <= 0) return;
        var size = SplitLayout.ResolveSize(h, AppState.Layout.EnginesFormRatio, minTarget: 160, minOther: 110, reserved: 10);
        if (Math.Abs(EnginesFormScroll.HeightRequest - size) > 0.5)
            EnginesFormScroll.HeightRequest = size;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Shell keeps this page alive for reuse; start each visit from a clean
        // form just like a freshly pushed page.
        ResetForEntry();
        registry.Reload();
        RefreshList();
        if (registry.Engines.Count == 0)
            StatusLabel.Text = "No engines yet. Add lc0.exe or Stockfish, then Discover & Test.";
        ApplyEnginesLayout();
        ApplyTheme();
    }

    void ResetForEntry()
    {
        selected = null;
        compliant = null;
        allSchema = null;
        workingValues.Clear();
        optionRows.Clear();
        NameEntry.Text = PathEntry.Text = ArgsEntry.Text = DirEntry.Text = string.Empty;
        ComplianceOverlay.IsVisible = false;
        EngineList.SelectedItem = null;
        ShowRaw(null);
        StatusLabel.Text = "Select an engine or add a new one, then Discover & Test.";
    }

    async void OnBackClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//MainPage");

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

            BackgroundColor = bg;
            HeaderLabel.TextColor = text;
            SavedLabel.TextColor = text;
            StatusLabel.TextColor = muted;
            FormCard.BackgroundColor = panel;
            FormCard.Stroke = border;
            ListCard.BackgroundColor = panel;
            ListCard.Stroke = border;
            SchemaBorder.BackgroundColor = card;
            SchemaBorder.Stroke = border;
            foreach (var e in new[] { NameEntry, PathEntry, ArgsEntry, DirEntry, OptionsEntry, OptionFilterEntry })
            {
                e.BackgroundColor = card;
                e.TextColor = text;
                e.PlaceholderColor = muted;
            }
            foreach (var b in new[] { BackButton, BrowsePathButton, BrowseDirButton, ResetOptionsButton, DeleteButton, TestButton, ComplianceButton, ComplianceCloseButton })
            {
                b.BackgroundColor = card;
                b.TextColor = text;
            }
            SaveButton.BackgroundColor = Color.FromArgb(t.Accent);
            SaveButton.TextColor = Color.FromArgb(t.AccentText);
            ComplianceCard.BackgroundColor = panel;
            ComplianceCard.Stroke = border;
            ComplianceTitle.TextColor = text;
            ComplianceOutputLabel.TextColor = text;
            EnginesSplitter.ApplyTheme(t);
            RebuildOptionRows();
        }
        catch { }
    }

    void RefreshList()
    {
        EngineList.ItemsSource = registry.Engines.ToList();
        SavedLabel.Text = $"Saved engines ({registry.Engines.Count})";
    }

    async void OnBrowsePath(object? sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select engine executable" });
            if (result is not null)
                PathEntry.Text = result.FullPath;
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    async void OnBrowseDir(object? sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select any file in the working directory" });
            if (result is not null)
                DirEntry.Text = Path.GetDirectoryName(result.FullPath);
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    void OnEngineSelected(object? sender, SelectionChangedEventArgs e)
    {
        selected = e.CurrentSelection.FirstOrDefault() as EngineRecord;
        if (selected is null)
            return;
        compliant = selected.Compliant;
        NameEntry.Text = selected.Name;
        PathEntry.Text = selected.Path;
        ArgsEntry.Text = selected.Args ?? string.Empty;
        DirEntry.Text = selected.Dir ?? string.Empty;
        if (selected.OptionSchema is { Count: > 0 } schema)
            ShowSchema(schema, selected.Options);
        else
            ShowRaw(selected.Options);
    }

    void ShowRaw(IReadOnlyDictionary<string, string>? options)
    {
        allSchema = null;
        workingValues.Clear();
        optionRows.Clear();
        UiHelpers.DisconnectAndClear(OptionsPanel);
        RawOptionsRow.IsVisible = true;
        OptionsEntry.Text = options is null ? string.Empty : string.Join("; ", options.Select(kv => $"{kv.Key}={kv.Value}"));
        SchemaTools.IsVisible = false;
        SchemaBorder.IsVisible = false;
        if (OptionFilterEntry.Text is { Length: > 0 })
            OptionFilterEntry.Text = string.Empty;
    }

    void ShowSchema(List<EngineOptionInfo> schema, IReadOnlyDictionary<string, string>? saved, Dictionary<string, string>? working = null)
    {
        allSchema = schema;
        workingValues.Clear();
        foreach (var opt in schema)
        {
            if (opt.Type == "button") continue;
            workingValues[opt.Name] = opt.Value;
        }
        if (saved is not null)
            foreach (var kv in saved)
                if (workingValues.ContainsKey(kv.Key))
                    workingValues[kv.Key] = kv.Value;
        if (working is not null)
            foreach (var kv in working)
                if (workingValues.ContainsKey(kv.Key))
                    workingValues[kv.Key] = kv.Value;
        RawOptionsRow.IsVisible = false;
        SchemaTools.IsVisible = true;
        SchemaBorder.IsVisible = true;
        if (OptionFilterEntry.Text is { Length: > 0 })
            OptionFilterEntry.Text = string.Empty; // triggers rebuild
        else
            RebuildOptionRows();
    }

    void OnOptionFilterChanged(object? sender, TextChangedEventArgs e) => RebuildOptionRows();

    void OnResetOptions(object? sender, EventArgs e)
    {
        if (allSchema is null) return;
        workingValues.Clear();
        foreach (var opt in allSchema)
            if (opt.Type != "button") workingValues[opt.Name] = opt.Value;
        RebuildOptionRows();
        StatusLabel.Text = "Options reset to engine defaults.";
    }

    void RebuildOptionRows()
    {
        if (allSchema is null)
            return;
        var t = AppState.Themes.Current;
        var text = Color.FromArgb(t.Text);
        var muted = Color.FromArgb(t.Muted);
        var card = Color.FromArgb(t.Card);
        var panel = Color.FromArgb(t.Panel);
        var border = Color.FromArgb(t.Border);
        var accent = Color.FromArgb(t.Accent);
        var filter = OptionFilterEntry.Text?.Trim() ?? string.Empty;

        UiHelpers.DisconnectAndClear(OptionsPanel);
        optionRows.Clear();
        foreach (var opt in allSchema)
        {
            if (opt.Type == "button") continue;
            if (filter.Length > 0 && !opt.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            var value = workingValues.TryGetValue(opt.Name, out var v) ? v : opt.Value;

            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(170)),
                    new ColumnDefinition(GridLength.Star),
                },
                ColumnSpacing = 6,
            };
            grid.Add(new Label
            {
                Text = opt.Name,
                FontSize = 12,
                TextColor = text,
                VerticalOptions = LayoutOptions.Center,
                LineBreakMode = LineBreakMode.TailTruncation,
            }, 0);

            View control = opt.Type switch
            {
                "check" => BuildCheck(opt, value, accent),
                "spin" => BuildSpin(opt, value, card, text, muted),
                "combo" => BuildCombo(opt, value, card, text),
                _ => BuildString(opt, value, card, panel, border, text, muted),
            };
            grid.Add(control, 1);
            OptionsPanel.Children.Add(grid);
            optionRows.Add(new OptionRow { Schema = opt, Control = control });
        }
        if (OptionsPanel.Children.Count == 0)
        {
            OptionsPanel.Children.Add(new Label
            {
                Text = filter.Length > 0 ? "No options match this filter." : "This engine exposes no configurable options.",
                FontSize = 11,
                TextColor = muted,
                Padding = new Thickness(2, 4),
            });
        }
    }

    View BuildCheck(EngineOptionInfo opt, string value, Color accent)
    {
        var sw = new Switch { IsToggled = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase), OnColor = accent };
        sw.Toggled += (_, e) => workingValues[opt.Name] = e.Value ? "true" : "false";
        return sw;
    }

    View BuildSpin(EngineOptionInfo opt, string value, Color card, Color text, Color muted)
    {
        var entry = new Entry
        {
            Text = value,
            Keyboard = Keyboard.Numeric,
            FontSize = 12,
            BackgroundColor = card,
            TextColor = text,
            PlaceholderColor = muted,
        };
        entry.TextChanged += (_, e) => workingValues[opt.Name] = e.NewTextValue ?? string.Empty;
        if (opt.Min is null && opt.Max is null)
            return entry;

        var hint = opt.Min is not null && opt.Max is not null ? $"{opt.Min}..{opt.Max}"
            : opt.Min is not null ? $"min {opt.Min}" : $"max {opt.Max}";
        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 6,
        };
        row.Add(entry, 0);
        row.Add(new Label
        {
            Text = hint,
            FontSize = 10,
            TextColor = muted,
            VerticalOptions = LayoutOptions.Center,
        }, 1);
        return row;
    }

    View BuildCombo(EngineOptionInfo opt, string value, Color card, Color text)
    {
        var choices = opt.Vars.Count > 0 ? opt.Vars.ToList() : new List<string> { value };
        if (!choices.Contains(value))
            choices.Add(value);
        var picker = new Picker
        {
            ItemsSource = choices,
            SelectedItem = choices.Contains(value) ? value : choices[0],
            FontSize = 12,
            BackgroundColor = card,
            TextColor = text,
        };
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (picker.SelectedItem is string s) workingValues[opt.Name] = s;
        };
        return picker;
    }

    View BuildString(EngineOptionInfo opt, string value, Color card, Color panel, Color border, Color text, Color muted)
    {
        var entry = new Entry
        {
            Text = value,
            FontSize = 12,
            BackgroundColor = card,
            TextColor = text,
            PlaceholderColor = muted,
        };
        entry.TextChanged += (_, e) => workingValues[opt.Name] = e.NewTextValue ?? string.Empty;
        var lower = opt.Name.ToLowerInvariant();
        var pathLike = lower.Contains("file") || lower.Contains("path") || lower.Contains("dir") || lower.Contains("weights");
        if (!pathLike)
            return entry;

        var browse = new Button
        {
            Text = "Browse…",
            FontSize = 11,
            HeightRequest = 30,
            MinimumHeightRequest = 30,
            Padding = new Thickness(8, 0),
            CornerRadius = 6,
            BackgroundColor = panel,
            BorderColor = border,
            BorderWidth = 1,
            TextColor = text,
        };
        var dirLike = lower.Contains("dir") || (lower.Contains("path") && !lower.Contains("file") && !lower.Contains("weights"));
        browse.Clicked += async (_, _) =>
        {
            try
            {
                var pick = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = $"Select {opt.Name}" });
                if (pick is null) return;
                entry.Text = dirLike ? Path.GetDirectoryName(pick.FullPath) ?? pick.FullPath : pick.FullPath;
            }
            catch (Exception ex) { StatusLabel.Text = ex.Message; }
        };
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 4,
        };
        row.Add(entry, 0);
        row.Add(browse, 1);
        return row;
    }

    // Validates every spin value against min/max: non-numeric values abort,
    // out-of-range values are clamped back into the editor.
    bool NormalizeSpins(out string? error)
    {
        error = null;
        if (allSchema is null) return true;
        var changed = false;
        foreach (var opt in allSchema)
        {
            if (opt.Type != "spin") continue;
            var raw = workingValues.TryGetValue(opt.Name, out var v) ? v : opt.Value;
            if (!TryClampSpin(opt, raw, out var norm))
            {
                var range = opt.Min is not null && opt.Max is not null ? $" between {opt.Min} and {opt.Max}" : string.Empty;
                error = $"{opt.Name} must be a number{range}.";
                return false;
            }
            if (!string.Equals(norm, raw, StringComparison.Ordinal))
            {
                workingValues[opt.Name] = norm;
                changed = true;
            }
        }
        if (changed) RebuildOptionRows();
        return true;
    }

    Dictionary<string, string> CollectOptions()
    {
        if (allSchema is null)
            return ParseRawOptions(OptionsEntry.Text);
        var result = new Dictionary<string, string>();
        foreach (var opt in allSchema)
        {
            if (opt.Type == "button") continue;
            var val = workingValues.TryGetValue(opt.Name, out var v) ? v : opt.Value;
            if (opt.Type == "spin" && TryClampSpin(opt, val, out var clamped))
                val = clamped;
            var isDefault = opt.Type == "check"
                ? string.Equals(val, opt.Value, StringComparison.OrdinalIgnoreCase)
                : string.Equals(val, opt.Value, StringComparison.Ordinal);
            if (!isDefault)
                result[opt.Name] = val;
        }
        return result;
    }

    static bool TryClampSpin(EngineOptionInfo opt, string value, out string result)
    {
        result = opt.Value;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            return false;
        if (double.TryParse(opt.Min, NumberStyles.Float, CultureInfo.InvariantCulture, out var mn) && v < mn) v = mn;
        if (double.TryParse(opt.Max, NumberStyles.Float, CultureInfo.InvariantCulture, out var mx) && v > mx) v = mx;
        result = Math.Abs(v - Math.Round(v)) < 1e-9
            ? ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture)
            : v.ToString("0.####", CultureInfo.InvariantCulture);
        return true;
    }

    static Dictionary<string, string> ParseRawOptions(string? text)
    {
        var result = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(text))
            return result;
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0)
                result[part[..eq].Trim()] = part[(eq + 1)..].Trim();
        }
        return result;
    }

    static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    void OnSave(object? sender, EventArgs e)
    {
        var name = NameEntry.Text?.Trim() ?? string.Empty;
        var path = PathEntry.Text?.Trim() ?? string.Empty;
        if (name.Length == 0 || path.Length == 0)
        {
            StatusLabel.Text = "Name and path are required.";
            return;
        }
        if (!NormalizeSpins(out var error))
        {
            StatusLabel.Text = error;
            return;
        }
        var options = CollectOptions();
        var record = new EngineRecord(name, path, NullIfBlank(ArgsEntry.Text), NullIfBlank(DirEntry.Text),
            options, compliant, allSchema?.ToList());
        registry.AddOrUpdate(record);
        AppState.NotifyRegistryChanged();
        selected = record;
        RefreshList();
        EngineList.SelectedItem = record;
        StatusLabel.Text = $"Saved '{name}' ({options.Count} modified option(s)).";
    }

    void OnDelete(object? sender, EventArgs e)
    {
        var name = selected?.Name ?? NameEntry.Text?.Trim();
        if (string.IsNullOrEmpty(name) || !registry.Remove(name))
        {
            StatusLabel.Text = "Select an engine to delete.";
            return;
        }
        AppState.NotifyRegistryChanged();
        selected = null;
        compliant = null;
        NameEntry.Text = PathEntry.Text = ArgsEntry.Text = DirEntry.Text = string.Empty;
        ShowRaw(null);
        RefreshList();
        StatusLabel.Text = $"Deleted '{name}'.";
    }

    void OnCloseCompliance(object? sender, EventArgs e)
    {
        ComplianceOverlay.IsVisible = false;
    }

    async void OnRunCompliance(object? sender, EventArgs e)
    {
        var name = NameEntry.Text?.Trim();
        var path = PathEntry.Text?.Trim();
        if (string.IsNullOrEmpty(path))
        {
            StatusLabel.Text = "Path is required.";
            return;
        }
        var fastchess = FastChessLocator.Find();
        if (fastchess is null)
        {
            StatusLabel.Text = "fastchess.exe not found (set FASTCHESS_PATH or build the fork).";
            return;
        }
        ComplianceButton.IsEnabled = false;
        StatusLabel.Text = "Running fastchess --compliance…";
        try
        {
            var result = await ComplianceRunner.RunAsync(fastchess, path, ArgsEntry.Text, timeoutMs: 90_000);
            compliant = result.Passed;
            var key = !string.IsNullOrEmpty(name) ? name : selected?.Name;
            if (!string.IsNullOrEmpty(key) && registry.Find(key) is { } existing)
            {
                registry.AddOrUpdate(existing with { Compliant = result.Passed });
                selected = registry.Find(key);
                RefreshList();
            }
            StatusLabel.Text = result.Passed
                ? $"Full compliance passed for '{key ?? Path.GetFileName(path)}'."
                : result.TimedOut
                    ? "Full compliance timed out."
                    : $"Full compliance failed (exit {result.ExitCode}).";
            ComplianceTitle.Text = result.Passed
                ? "Full compliance — PASSED"
                : result.TimedOut ? "Full compliance — TIMED OUT" : "Full compliance — FAILED";
            ComplianceOutputLabel.Text = string.IsNullOrWhiteSpace(result.Output) ? "(no output)" : result.Output;
            ComplianceOverlay.IsVisible = true;
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Compliance FAILED: {ex.Message}";
        }
        finally
        {
            ComplianceButton.IsEnabled = true;
        }
    }

    async void OnTest(object? sender, EventArgs e)
    {
        var name = NameEntry.Text?.Trim();
        var path = PathEntry.Text?.Trim();
        if (string.IsNullOrEmpty(path))
        {
            StatusLabel.Text = "Path is required.";
            return;
        }
        if (!NormalizeSpins(out var spinError))
        {
            StatusLabel.Text = spinError;
            return;
        }
        var fastchess = FastChessLocator.Find();
        if (fastchess is null)
        {
            StatusLabel.Text = "fastchess.exe not found (set FASTCHESS_PATH or build the fork).";
            return;
        }
        StatusLabel.Text = "Discovering engine options…";
        TestButton.IsEnabled = false;
        try
        {
            await using var session = new FastChessSession();
            await session.StartAsync(fastchess);
            var current = CollectOptions();
            var args = NullIfBlank(ArgsEntry.Text);
            var dir = NullIfBlank(DirEntry.Text);
            var load = await session.EngineLoadAsync("test", path, args, name, dir, current);
            var passed = await session.EngineComplianceAsync("test");
            await session.EngineUnloadAsync("test");
            var schema = load.Options.ToList();
            var hasSchema = schema.Count > 0;
            if (hasSchema)
                ShowSchema(schema, current);
            else
                ShowRaw(current);
            compliant = passed;
            if (!string.IsNullOrEmpty(name))
            {
                var record = new EngineRecord(name, path, args, dir, CollectOptions(), passed,
                    hasSchema ? schema : null);
                registry.AddOrUpdate(record);
                AppState.NotifyRegistryChanged();
                selected = record;
                RefreshList();
                EngineList.SelectedItem = record;
            }
            StatusLabel.Text = $"OK: {load.Name} · {schema.Count} options · compliance {(passed ? "pass" : "fail")}" +
                (string.IsNullOrEmpty(name) ? " (no name — not saved)." : ".");
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"FAILED: {ex.Message}";
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }
}
