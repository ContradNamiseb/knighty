<p align="center">
  <img src="images/app-icon.png" alt="Knighty Icon" width="112" />
</p>

<h1 align="center">Knighty</h1>

<p align="center">
  <strong>An independent, Arena-style desktop chess GUI powered by <a href="https://github.com/Disservin/fastchess">fastchess</a>.</strong>
</p>

> **Note:** Knighty is an independent desktop user interface — not an official `fastchess` project or a rewrite of `fastchess`. All chess rules, legal move validation, SAN/PGN handling, UCI engine process management, clocks, adjudication, and tournament scheduling are executed by `fastchess` underneath.

## Screenshots

| Main Board — Neon Lime | Main Board — Light Cream |
|:---:|:---:|
| [![Knighty Main Board — live MultiPV analysis in the Neon Lime theme](images/main-board-neon-lime.png)](images/main-board-neon-lime.png) | [![Knighty Main Board — live MultiPV analysis in the Light Cream theme](images/main-board-light-cream.png)](images/main-board-light-cream.png) |
| Live MultiPV analysis, PV arrows, eval bar, eval graph, ECO opening badge, clocks, and player telemetry. | The same analysis workflow in the Light Cream theme. |

| Tournament Manager — Neon Lime | Tournament Manager — Light Cream |
|:---:|:---:|
| [![Knighty Tournament Manager — live watch, SPRT LLR bar, crosstable, and game list in the Neon Lime theme](images/tournament-manager-neon-lime.png)](images/tournament-manager-neon-lime.png) | [![Knighty Tournament Manager — live watch, SPRT LLR bar, standings, and game list in the Light Cream theme](images/tournament-manager-light-cream.png)](images/tournament-manager-light-cream.png) |
| Live watch board with SAN replay and telemetry, SPRT LLR bar, crosstable, and clickable games. | Live watch board, SPRT LLR bar, live standings, and active-game switcher. |

---

## Features

- **Board & Analysis:** SkiaSharp board with Cburnett pieces, drag-and-drop & click-to-move, legal-move dots/capture rings, MultiPV analysis lines in SAN, primary/secondary PV arrows, White-POV eval bar, interactive click-to-scrub eval-over-plies graph, player bars with captured pieces/material advantage, and clickable 2-column SAN notation with ply scrubbing (`F` flip, `←`/`→`/`Home`/`End` scrub).
- **Play & Watch:** Human vs. Engine (Play as White, Black, or Random) and Engine vs. Engine watch with real UCI time controls (`wtime`/`btime`/`winc`/`binc`, `movetime`, `nodes`), increment, and flagging.
- **Engine Manager:** Persistent engine registry with `fastchess --gui` option discovery, searchable typed UCI option controls (`check`, `spin`, `combo`, `string`), and full `fastchess --compliance` testing.
- **Live Tournament Manager:** Configure Round-Robin or Gauntlet matches, opening books (EPD/PGN), draw/resign adjudication, SPRT, PGN output, and config save/resume — with an embedded live board, player clocks, SAN moves, active-game switcher, live eval graph, visual SPRT LLR bar, Standings/Crosstable toggle, and **Open in Analysis** handoff to the main board.
- **Multi-Game PGN & Themes:** Open multi-game tournament PGNs via the built-in game picker, inspect raw NDJSON traffic in the toggleable Console dock, and switch between 6 JSON themes (Neon Lime, Light Cream, Ultraviolet, Copper Steel, Gold Charcoal, Green Gold).

---

## How It Works with `fastchess`

Knighty uses a single `fastchess.exe` binary from the [`feature/gui-integration`](https://github.com/ContradNamiseb/fastchess/tree/feature/gui-integration) fork branch in two modes:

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

### 2. Build & run Knighty
```powershell
git clone https://github.com/ContradNamiseb/knighty.git
cd knighty

# Run unit tests
dotnet test tests/Knighty.Tests/Knighty.Tests.csproj

# Build Windows app
dotnet build src/Knighty/Knighty.csproj -f net10.0-windows10.0.19041.0
```

Place `fastchess.exe` next to `Knighty.exe` or set `FASTCHESS_PATH`:
```powershell
$env:FASTCHESS_PATH = "C:\path\to\fastchess\build-win\fastchess.exe"
.\src\Knighty\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Knighty.exe
```

### 3. Build a standalone portable ZIP
Bundles a self-contained Windows Release `Knighty.exe` with `fastchess.exe` right beside it (zero setup or `FASTCHESS_PATH` required):
```powershell
.\scripts\package-win.ps1 -Version 0.1.0
```
Output: `dist/Knighty-win-x64-v0.1.0.zip` + `dist/SHA256SUMS.txt`.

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
