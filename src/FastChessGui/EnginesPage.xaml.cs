using FastChessGui.Session;
using FastChessGui.Themes;

namespace FastChessGui;

public partial class EnginesPage : ContentPage
{
    readonly EngineRegistry registry = new(EngineRegistry.DefaultPath);
    EngineRecord? selected;

    public EnginesPage()
    {
        InitializeComponent();
        ApplyTheme();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Refresh();
    }

    void Refresh()
    {
        EngineList.ItemsSource = registry.Engines.ToList();
        StatusLabel.Text = registry.Engines.Count == 0
            ? "No engines yet. Add the path to lc0.exe or Stockfish."
            : $"{registry.Engines.Count} engine(s) saved.";
    }

    void ApplyTheme()
    {
        try
        {
            var theme = new ThemeManager(ThemeLoader.LoadEmbedded(), "Neon Lime").Current;
            BackgroundColor = Color.FromArgb(theme.Background);
            StatusLabel.TextColor = Color.FromArgb(theme.Muted);
        }
        catch { }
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
        NameEntry.Text = selected.Name;
        PathEntry.Text = selected.Path;
        ArgsEntry.Text = selected.Args ?? string.Empty;
        DirEntry.Text = selected.Dir ?? string.Empty;
        OptionsEntry.Text = selected.Options is null
            ? string.Empty
            : string.Join("; ", selected.Options.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    static Dictionary<string, string> ParseOptions(string? text)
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

    void OnSave(object? sender, EventArgs e)
    {
        var name = NameEntry.Text?.Trim() ?? string.Empty;
        var path = PathEntry.Text?.Trim() ?? string.Empty;
        if (name.Length == 0 || path.Length == 0)
        {
            StatusLabel.Text = "Name and path are required.";
            return;
        }
        registry.AddOrUpdate(new EngineRecord(name, path, NullIfBlank(ArgsEntry.Text), NullIfBlank(DirEntry.Text), ParseOptions(OptionsEntry.Text)));
        Refresh();
        StatusLabel.Text = $"Saved '{name}'.";
    }

    static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    void OnDelete(object? sender, EventArgs e)
    {
        var name = selected?.Name ?? NameEntry.Text?.Trim();
        if (string.IsNullOrEmpty(name) || !registry.Remove(name))
        {
            StatusLabel.Text = "Select an engine to delete.";
            return;
        }
        selected = null;
        Refresh();
        StatusLabel.Text = $"Deleted '{name}'.";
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
        var fastchess = FastChessLocator.Find();
        if (fastchess is null)
        {
            StatusLabel.Text = "fastchess.exe not found (set FASTCHESS_PATH or build the fork).";
            return;
        }
        StatusLabel.Text = "Testing engine…";
        await using var session = new FastChessSession();
        try
        {
            await session.StartAsync(fastchess);
            var load = await session.EngineLoadAsync("test", path, ArgsEntry.Text, name, DirEntry.Text, ParseOptions(OptionsEntry.Text));
            var compliant = await session.EngineComplianceAsync("test");
            await session.EngineUnloadAsync("test");
            StatusLabel.Text = $"OK: {load.Name} ({load.Options.Count} options) · compliance: {(compliant ? "pass" : "fail")}";
            if (!string.IsNullOrEmpty(name))
                registry.AddOrUpdate(new EngineRecord(name!, path!, NullIfBlank(ArgsEntry.Text), NullIfBlank(DirEntry.Text), ParseOptions(OptionsEntry.Text), compliant));
            Refresh();
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"FAILED: {ex.Message}";
        }
    }
}
