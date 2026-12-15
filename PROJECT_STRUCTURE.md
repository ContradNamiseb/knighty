# FastChess GUI — project structure

MAUI solution. Windows first, Android later. Plain C# MVVM, no framework magic.

```text
fastchess-gui/
├── images/gui-arena-mockup.svg      # Arena-layout design mockup (approved)
├── pieces/Chess_*45.svg             # Cburnett piece art (see pieces/CREDITS.md)
├── Themes/                          # theme PHOTOS from the user (source material)
├── THEMES.md                        # selected theme tokens + runner-up palettes
├── src/
│   ├── FastChessGui.sln               # Core + Tests (MAUI app joins in iteration 2)
│   ├── FastChessGui.Core/
│   │   ├── Uci/UciEngine.cs           # ITERATION 1 ✓ process owner, handshake, position, go/stop
│   │   ├── Uci/UciParser.cs           # ITERATION 1 ✓ static info/option/bestmove parsing (tested)
│   │   ├── Uci/UciInfo.cs + UciOption.cs  # ITERATION 1 ✓ records
│   │   └── Themes/                    # ITERATION 1 ✓ Theme/Loader/Manager + 6 JSON (tested)
│   └── FastChessGui/ (iteration 2)    # MAUI app: MauiProgram, Models, Services, Controls, Views
└── tests/
    └── FastChessGui.Tests/          # ITERATION 1 ✓ 12/12 green (fake python engine + bundled themes)
```

## Build order (vertical slices)

1. `UciEngine` + tests against a real engine (Stockfish): `uci`, `position`, `go`, parse `info`/`bestmove`.
2. `BoardView` rendering the mockup position from a FEN string; click-to-move.
3. Eval/PV panel bound to `EngineInfo`; clocks in `GameState`.
4. `FastChessRunner`: tournament config → process → `-events` → live board + score.
5. Settings (engines, theme picker), PGN save, polish.

## Rules

- GUI owns game state; engines are stateless (UCI philosophy, chessprogramming.org/UCI).
- Board orientation NEVER auto-flips on move. `SideToMove` alternates every
  move (game turn) and drives only the turn indicator/clocks. Orientation
  changes solely via the Flip board button or a new-game setting.
- One `fastchess.exe` process per tournament; never one process per move.
- Themes are data (JSON), never code — adding a theme means adding a file.
- `Theme.cs`/`ThemeLoader` stay MAUI-free so tests run on plain .NET.
