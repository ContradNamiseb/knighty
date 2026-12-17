using FastChessGui.Models;
using FastChessGui.Session;
using FastChessGui.Themes;
using FastChessGui.Uci;

namespace FastChessGui;

// Handoff payload from TournamentPage ("Open in Analysis") to MainPage.
public sealed record PendingAnalysisGame(
    string StartFen,
    IReadOnlyList<string> Moves,
    IReadOnlyList<UciScore?> PlyEvals,
    string White,
    string Black,
    string Result);

// One shared ThemeManager + EngineRegistry for every page, so changes in
// EnginesPage (or a theme switch) are visible in MainPage without restart.
public static class AppState
{
    public static ThemeManager Themes { get; } =
        new(ThemeLoader.LoadEmbedded(), "Neon Lime");

    public static EngineRegistry Registry { get; } =
        new(EngineRegistry.DefaultPath);

    public static LayoutPreferences Layout { get; } =
        LayoutPreferences.Load();

    public static PendingAnalysisGame? PendingAnalysisGame { get; set; }

    public static int RegistryVersion { get; private set; }
    public static void NotifyRegistryChanged() => RegistryVersion++;
}
