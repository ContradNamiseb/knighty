using Knighty.Models;
using Knighty.Session;

namespace Knighty.Tests;

public class LayoutSizingTests
{
    [Fact]
    public void ResolveSize_ScalesProportionallyAndClampsToMinAndOtherMin()
    {
        // Normal desktop width: 1200 - 10 reserved = 1190; 0.34 * 1190 = 404.6
        var normal = SplitLayout.ResolveSize(1200, 0.34, minTarget: 268, minOther: 380, reserved: 10);
        Assert.InRange(normal, 404.0, 405.0);

        // Very small ratio clamps up to minTarget
        var minClamped = SplitLayout.ResolveSize(1200, 0.05, minTarget: 268, minOther: 380, reserved: 10);
        Assert.Equal(268, minClamped);

        // Huge ratio leaves at least minOther for the board
        var maxClamped = SplitLayout.ResolveSize(1200, 0.90, minTarget: 268, minOther: 380, reserved: 10);
        Assert.Equal(1190 - 380, maxClamped);
    }

    [Fact]
    public void ResolveSize_NarrowWindowNeverOverflowsContainer()
    {
        // Container narrower than minTarget + minOther (500 < 268 + 380)
        var size = SplitLayout.ResolveSize(500, 0.40, minTarget: 268, minOther: 380, reserved: 10);
        Assert.True(size > 0 && size < 490);
        Assert.InRange(size, 490 * 0.2, 490 * 0.8);
    }

    [Fact]
    public void ApplyDrag_InvertedRightPaneGrowsBoardWhenDraggedRight()
    {
        // Dragging splitter right (+120px) shrinks right dock from 400 -> 280 so board grows
        var (size, ratio) = SplitLayout.ApplyDrag(
            containerSize: 1210, dragStartSize: 400, totalDelta: +120,
            invertDelta: true, minTarget: 268, minOther: 380, reserved: 10);
        Assert.Equal(280, size);
        Assert.InRange(ratio, 280.0 / 1200.0 - 1e-6, 280.0 / 1200.0 + 1e-6);

        // Dragging further right clamps at minTarget=268
        var (clamped, _) = SplitLayout.ApplyDrag(
            containerSize: 1210, dragStartSize: 400, totalDelta: +500,
            invertDelta: true, minTarget: 268, minOther: 380, reserved: 10);
        Assert.Equal(268, clamped);
    }

    [Fact]
    public void ApplyDrag_NonInvertedTopPaneGrowsWhenDraggedDown()
    {
        var (size, ratio) = SplitLayout.ApplyDrag(
            containerSize: 610, dragStartSize: 300, totalDelta: +80,
            invertDelta: false, minTarget: 160, minOther: 110, reserved: 10);
        Assert.Equal(380, size);
        Assert.InRange(ratio, 380.0 / 600.0 - 1e-6, 380.0 / 600.0 + 1e-6);
    }

    [Fact]
    public void ClampFixed_RespectsBoundsAndOtherMinimum()
    {
        Assert.Equal(68, SplitLayout.ClampFixed(68, 44, 220, containerSize: 600, minOther: 240));
        Assert.Equal(44, SplitLayout.ClampFixed(10, 44, 220, containerSize: 600, minOther: 240));
        Assert.Equal(220, SplitLayout.ClampFixed(400, 44, 220, containerSize: 600, minOther: 240));
        // Short container caps effective max to containerSize - minOther = 100
        Assert.Equal(100, SplitLayout.ClampFixed(200, 44, 220, containerSize: 340, minOther: 240));
    }

    [Fact]
    public void LayoutPreferences_RoundTripsAndSanitizesOutOfRangeValues()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"knighty-layout-test-{Guid.NewGuid():N}.json");
        try
        {
            var prefs = new LayoutPreferences
            {
                MainRightDockRatio = 0.24,
                MainConsoleHeight = 210,
                TournamentControlRatio = 0.42,
                TournamentWatchNotationRatio = 0.22,
                TournamentEvalGraphHeight = 96,
                EnginesFormRatio = 0.55,
            };
            prefs.Save(tmp);

            var loaded = LayoutPreferences.Load(tmp);
            Assert.Equal(0.24, loaded.MainRightDockRatio, 3);
            Assert.Equal(210, loaded.MainConsoleHeight, 1);
            Assert.Equal(0.42, loaded.TournamentControlRatio, 3);
            Assert.Equal(0.22, loaded.TournamentWatchNotationRatio, 3);
            Assert.Equal(96, loaded.TournamentEvalGraphHeight, 1);
            Assert.Equal(0.55, loaded.EnginesFormRatio, 3);

            // Corrupt/out-of-range values clamp safely
            loaded.MainRightDockRatio = 9.9;
            loaded.TournamentEvalGraphHeight = -50;
            loaded.ClampAll();
            Assert.InRange(loaded.MainRightDockRatio, 0.12, 0.78);
            Assert.Equal(44, loaded.TournamentEvalGraphHeight);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    [Fact]
    public void LegacyConfigMigration_CopiesOnceAndNeverOverwritesExisting()
    {
        Assert.EndsWith(Path.Combine("Knighty", "engines.json"), EngineRegistry.DefaultPath);
        Assert.EndsWith(Path.Combine("Knighty", "layout.json"), LayoutPreferences.DefaultPath);

        var root = Path.Combine(Path.GetTempPath(), $"knighty-mig-{Guid.NewGuid():N}");
        var legacy = Path.Combine(root, "FastChessGui", "engines.json");
        var target = Path.Combine(root, "Knighty", "engines.json");
        try
        {
            // Neither exists -> no-op
            Assert.False(EngineRegistry.TryMigrateLegacyFile(target, legacy));

            // Legacy exists, target missing -> copies once
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllText(legacy, "[{\"Name\":\"Stockfish\",\"Path\":\"sf.exe\"}]");
            Assert.True(EngineRegistry.TryMigrateLegacyFile(target, legacy));
            Assert.True(File.Exists(target));
            Assert.Contains("Stockfish", File.ReadAllText(target));

            // Target exists -> never overwrites
            File.WriteAllText(target, "[{\"Name\":\"Lc0\",\"Path\":\"lc0.exe\"}]");
            Assert.False(EngineRegistry.TryMigrateLegacyFile(target, legacy));
            Assert.Contains("Lc0", File.ReadAllText(target));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
