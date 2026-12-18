# Knighty Documentation

Knighty is a Windows desktop front end for [fastchess](https://github.com/Disservin/fastchess) with an Arena-style board, engine manager, live tournament viewer, quick Engine vs Engine matches, and analysis tools for studying games move by move.

> **How it works:** Knighty is the user interface, not a chess engine or a rewrite of `fastchess`. Chess positions, move application and validation, SAN/PGN handling, UCI engine processes, and - for tournaments - clocks, adjudication, opening books, and tournament scheduling are handled by `fastchess` underneath; the GUI also runs the local Main Board play clocks. The GUI talks to `fastchess` over its `--gui` NDJSON interface and its `-events` tournament feed.

![Knighty Main Board with live MultiPV analysis](images/main-board-analysis.png)

*The Main Board during live MultiPV analysis. Each guide below includes screenshots of the relevant screens, dialogs, and workflows.*

## Quick start

1. Get a `fastchess.exe` build from the `feature/gui-integration` fork branch (or use the bundled copy in the portable release ZIP).
2. Start `Knighty.exe`.
   - **Portable ZIP:** extract the ZIP and run `Knighty.exe`; the bundled `fastchess.exe` beside it is found automatically with no environment variables.
   - **Development build:** either place `fastchess.exe` beside `Knighty.exe`, set `FASTCHESS_PATH`, or keep the sibling `fastchess/build-win/fastchess.exe` checkout nearby.
3. Add at least one UCI engine in **Engines…** (for example Stockfish, or Lc0 with its weights argument) and run **Discover & Test**.
4. Choose where to start:
   - **Play or study on the Main Board:** play a human-vs-engine game, analyze with MultiPV, annotate the board, or load a PGN.
   - **Engine Match:** start a quick engine-vs-engine match without creating a tournament.
   - **Tournament:** select two or more engines and run a Round-Robin, Gauntlet, or SPRT match with live boards, standings, and PGN/config output.

The portable Release ZIP is built with `scripts/package-win.ps1`; see the project [README](../README.md) for build prerequisites and developer commands.

## Documentation index

| Guide | What it covers |
|---|---|
| [Engines](engines.md) | Adding and testing engines, UCI option editor, full compliance, telemetry options, and `engines.json`. |
| [Tournaments](tournaments.md) | Tournament Manager, all limit modes, opening books, PGN/config output, stop/resume, adjudication/SPRT, live watch view, standings/crosstable, and Open in Analysis. |
| [Quick Engine Match](quick-engine-match.md) | Setting up an Engine vs Engine match on the Main Board with TC/nodes/movetime limits, named ECO openings, or EPD/PGN books. |
| [Playing and Analysis](playing-and-analysis.md) | Human vs Engine play, premoves, ponder, Infinite MultiPV analysis, history scrubbing, move-quality markers, player telemetry, board annotations, board setup, FEN/PGN tools, and Console. |
| [Interface and Shortcuts](interface-and-shortcuts.md) | Resizable splitters and reset, proportional window layout, themes, sound, and the full keyboard/mouse shortcut reference. |
| [Troubleshooting](troubleshooting.md) | fastchess integration, `fastchess.exe` lookup, engine/weights startup issues, telemetry options, layout reset, and common questions. |

## Conventions used in this documentation

- UI labels are written as they appear in the app, for example **New Game**, **Discover & Test**, or **Stop / Abort**.
- Replace paths such as `<path-to-lc0>` and `<path-to-weights-file>` with your own local paths. The app never requires a fixed install location.
- User configuration is stored under `%APPDATA%\Knighty\` (`engines.json` for saved engines and `layout.json` for pane/splitter sizes).
- Keyboard shortcuts are shown with Windows key names, for example `Ctrl`, `Shift`, `Alt`, `Esc`, `Enter`, and arrow keys. Shortcuts that would interfere with typing are ignored while a text box or picker has focus.

## First useful checks

- If **Engines…** says no engine is configured, add one and run **Discover & Test**; a compliant engine can then be selected on the Main Board and in tournaments.
- If `fastchess.exe` is not found, check the lookup order in [Troubleshooting](troubleshooting.md) or set `FASTCHESS_PATH`.
- If the window or splitter arrangement becomes awkward, see [Layout storage and reset](interface-and-shortcuts.md#layout-storage-and-reset) or delete `%APPDATA%\Knighty\layout.json`.
