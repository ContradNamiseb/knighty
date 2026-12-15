using FastChessGui.Session;
using FastChessGui.Themes;

namespace FastChessGui;

// One shared ThemeManager + EngineRegistry for every page, so changes in
// EnginesPage (or a theme switch) are visible in MainPage without restart.
public static class AppState
{
    public static ThemeManager Themes { get; } =
        new(ThemeLoader.LoadEmbedded(), "Neon Lime");

    public static EngineRegistry Registry { get; } =
        new(EngineRegistry.DefaultPath);
}
