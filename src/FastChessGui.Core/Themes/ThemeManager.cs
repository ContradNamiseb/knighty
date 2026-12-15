namespace FastChessGui.Themes;

// Holds the active theme and notifies the UI. The MAUI layer subscribes to
// Changed and repaints (BoardView) / re-applies resources (XAML) from Current.
public sealed class ThemeManager
{
    readonly List<Theme> themes;
    int index;

    public ThemeManager(IEnumerable<Theme> themes, string? defaultName = null)
    {
        this.themes = themes.ToList();
        if (this.themes.Count == 0)
            throw new ArgumentException("At least one theme is required.", nameof(themes));
        index = Math.Max(0, this.themes.FindIndex(t =>
            t.Name.Equals(defaultName ?? "Neon Lime", StringComparison.OrdinalIgnoreCase)));
    }

    public IReadOnlyList<Theme> Available => themes;
    public Theme Current => themes[index];

    public event EventHandler<Theme>? Changed;

    // Returns false when the name is unknown; Current is unchanged.
    public bool Apply(string name)
    {
        var i = themes.FindIndex(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i == index)
            return false;
        index = i;
        Changed?.Invoke(this, Current);
        return true;
    }

    public bool Next()
    {
        index = (index + 1) % themes.Count;
        Changed?.Invoke(this, Current);
        return true;
    }
}
