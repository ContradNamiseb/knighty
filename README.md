<p align="center">
  <img src="images/app-icon.png" alt="FastChess GUI Icon" width="112" />
</p>

<h1 align="center">FastChess GUI</h1>

<p align="center">
  <strong>A modern Arena-style desktop user interface built on top of <a href="https://github.com/Disservin/fastchess">fastchess</a>.</strong>
</p>

> **Note:** This project is **only the user interface**, not a rewrite of `fastchess`. All chess rules, legal move validation, SAN/PGN handling, UCI engine process management, clocks, adjudication, and tournament scheduling are executed by `fastchess` underneath.

![FastChess GUI — Neon Lime Theme](images/ui-screenshot.png)

---

## Features

- **Board & Analysis:** SkiaSharp board with Cburnett pieces, drag-and-drop & click-to-move, legal-move dots/capture rings, MultiPV analysis lines in SAN, primary/secondary PV arrows, White-POV eval bar, interactive click-to-scrub eval-over-plies graph, player bars with captured pieces/material advantage, and clickable 2-column SAN notation with ply scrubbing (`F` flip, `←`/`→`/`Home`/`End` scrub).
- **Play & Watch:** Human vs. Engine (Play as White, Black, or Random) and Engine vs. Engine watch with real UCI time controls (`wtime`/`btime`/`winc`/`binc`, `movetime`, `nodes`), increment, and flagging.
- **Engine Manager:** Persistent engine registry with `fastchess --gui` option discovery, searchable typed UCI option controls (`check`, `spin`, `combo`, `string`), and full `fastchess --compliance` testing.
- **Live Tournament Manager:** Configure Round-Robin or Gauntlet matches, opening books (EPD/PGN), draw/resign adjudication, SPRT, PGN output, and config save/resume — with an embedded live board, player clocks, SAN moves, active-game switcher, live eval graph, visual SPRT LLR bar, Standings/Crosstable toggle, and **Open in Analysis** handoff to the main board.
- **Multi-Game PGN & Themes:** Open multi-game tournament PGNs via the built-in game picker, inspect raw NDJSON traffic in the toggleable Console dock, and switch between 6 JSON themes (Neon Lime, Light Cream, Ultraviolet, Copper Steel, Gold Charcoal, Green Gold).

---

## How It Works with `fastchess`

FastChess GUI uses a single `fastchess.exe` binary from the [`feature/gui-integration`](https://github.com/ContradNamiseb/fastchess/tree/feature/gui-integration) fork branch in two modes:

1. **Interactive mode (`fastchess --gui`):** One long-lived NDJSON stdin/stdout daemon handles board state (`chess::Board`), PGN import/export, and interactive UCI engines (`engine::UciEngine`) for play, analysis, and option discovery.
2. **Tournament mode (`fastchess -events file=- info=true multipv=true`):** One `fastchess` process runs the entire tournament natively and streams `SCHEMA = 1` NDJSON events (`game_started`, `move`, `thinking`, `standings`, `game_finished`) to update the live board and standings.

---

## Quick Start (Windows)

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/) with the MAUI Windows workload
- [`fastchess`](https://github.com/ContradNamiseb/fastchess/tree/feature/gui-integration) built from the `feature/gui-integration` branch (`fastchess.exe`)

### 1. Build the `fastchess` backend
```powershell
git clone -b feature/gui-integration https://github.com/ContradNamiseb/fastchess.git
cd fastchess
cmake -B build-win -G Ninja
cmake --build build-win --target fastchess
```

### 2. Build & run FastChess GUI
```powershell
git clone https://github.com/ContradNamiseb/fastchess-gui.git
cd fastchess-gui

# Run unit tests
dotnet test tests/FastChessGui.Tests/FastChessGui.Tests.csproj

# Build Windows app
dotnet build src/FastChessGui/FastChessGui.csproj -f net10.0-windows10.0.19041.0
```

Place `fastchess.exe` next to `FastChessGui.exe` or set `FASTCHESS_PATH`:
```powershell
$env:FASTCHESS_PATH = "C:\path\to\fastchess\build-win\fastchess.exe"
.\src\FastChessGui\bin\Debug\net10.0-windows10.0.19041.0\win-x64\FastChessGui.exe
```

### 3. Build a standalone portable ZIP
Bundles a self-contained Windows Release `FastChessGui.exe` with `fastchess.exe` right beside it (zero setup or `FASTCHESS_PATH` required):
```powershell
.\scripts\package-win.ps1 -Version 0.1.0
```
Output: `dist/FastChessGui-win-x64-v0.1.0.zip` + `dist/SHA256SUMS.txt`.

---

## Documentation

User guides are in [docs/README.md](docs/README.md):

- [Engines](docs/engines.md) — engine setup, UCI option editor, compliance, and telemetry
- [Tournaments](docs/tournaments.md) — tournament limits, books, PGN/config, adjudication, SPRT, and live watch
- [Quick Engine Match](docs/quick-engine-match.md) — Engine vs Engine matches with openings and books
- [Playing and Analysis](docs/playing-and-analysis.md) — play controls, analysis, annotations, board setup, and PGN/FEN tools
- [Interface and Shortcuts](docs/interface-and-shortcuts.md) — splitters, themes, sound, and shortcut reference
- [Troubleshooting](docs/troubleshooting.md) — fastchess lookup and common fixes

---

## Credits

- Tournament & CLI backend: [Disservin/fastchess](https://github.com/Disservin/fastchess) ([`feature/gui-integration`](https://github.com/ContradNamiseb/fastchess/tree/feature/gui-integration) fork)
- Chess piece art: Colin M.L. Burnett (Cburnett) — see [pieces/CREDITS.md](pieces/CREDITS.md)
