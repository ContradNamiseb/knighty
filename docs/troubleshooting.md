# Troubleshooting and Integration

Knighty is a desktop front end for `fastchess`: chess positions, move application and validation, SAN/PGN handling, UCI engine processes, and — for tournaments — clocks, adjudication, opening books, and scheduling all run inside `fastchess`. The desktop shell renders boards/docks and runs the local Main Board play clocks. This page explains how the pieces fit together and how to resolve the most common setup problems.

## How Knighty talks to fastchess

The app uses a single `fastchess.exe` binary (from the `feature/gui-integration` fork branch) in two modes:

1. **Interactive mode — `fastchess --gui`**
   - One long-lived `fastchess` process is started when the Main Board session opens.
   - It exchanges newline-delimited JSON over stdin/stdout: request/reply commands such as `set_position`, `apply_move`, `import_pgn`, `export_pgn`, `engine_load`, `engine_go`, `engine_stop`, `engine_unload`, and `engine_compliance`.
   - Engine search output arrives as `engine_info` / `bestmove` events, and the same NDJSON traffic is visible in the **Console** dock (request lines prefixed `>>`, response lines prefixed `<<`, engine stderr prefixed `[stderr]`).
   - Stderr is drained separately so a full stderr pipe cannot stall the engine. Closing the window disposes the session and exits `fastchess` cleanly; the session has a startup timeout of 10 seconds waiting for the `hello` event.
2. **Tournament mode — `fastchess -events ...`**
   - Each tournament starts one `fastchess` process with `-events file=- info=true multipv=true interval=200 control=true`, which streams schema-1 NDJSON events (`tournament_started`, `game_started`, `move`, `thinking`, `game_finished`, `game_aborted`, `standings`, `tournament_finished`) while running the whole tournament natively.
   - `control=true` enables the stdin control channel used by **Stop / Abort**: the app sends `stop` and waits up to 4 seconds for a graceful exit (saving `ConfigOut` and PGN output and stopping engine children), then kills the process tree as a last resort.

![Knighty Console dock showing raw fastchess --gui NDJSON traffic](images/console-dock.png)

*Open **Console** from the Main Board toolbar to inspect raw `>>` requests, `<<` replies/events, and `[stderr]` lines while diagnosing connection or engine failures.*

## Where `fastchess.exe` is looked up

`FastChessLocator` tests candidates in this order and uses the first existing file:

1. `FASTCHESS_PATH` environment variable (if set; surrounding quotes are ignored).
2. `fastchess.exe` next to `Knighty.exe` (the app folder — this is how the portable ZIP works).
3. `fastchess\fastchess.exe` inside the app folder.
4. `fastchess.exe` in the current working directory.
5. Walking up from the app folder (up to 8 parent levels): `<dir>\fastchess\build-win\fastchess.exe`, then `<dir>\fastchess\fastchess.exe` — useful when running from a source checkout beside the `fastchess` repo.
6. `fastchess.exe` in each directory listed on `PATH`.

If no candidate exists:

- Main Board status bar: `fastchess.exe not found — set FASTCHESS_PATH or build the fork (--gui).`
- Engine Manager / Tournament Manager: `fastchess.exe not found (set FASTCHESS_PATH or build the fork).`

Fixes:

- Use the portable ZIP, or copy `fastchess.exe` beside `Knighty.exe`.
- Or set the environment variable for the session before launching:

```powershell
$env:FASTCHESS_PATH = "<path-to-fastchess>\build-win\fastchess.exe"
.\Knighty.exe
```

- Restart the app after changing `FASTCHESS_PATH`; it is read when the interactive session starts.

If `fastchess.exe` is found but the interactive session fails, the status bar shows `fastchess --gui failed: <reason>` (for example `fastchess --gui did not send hello in time.`). Run `fastchess.exe --version` from a terminal and confirm you built the `feature/gui-integration` fork, not plain upstream `fastchess`.

## Adding an engine that will not start

Start with the **Engines…** page:

1. **Executable**: full path to the engine binary (`<path-to-lc0>\lc0.exe`, `<path-to-stockfish>\stockfish.exe`). **Save engine** does not verify the file exists; load-time failures report `Engine executable not found: <path>` on the Main Board.
2. **Arguments**: engine-specific startup arguments. For Lc0, the weights argument is normally required, for example `--weights=<path-to-weights-file>`, optionally with backend/thread arguments such as `--backend=... --threads=...`.
3. **Work dir**: optional; use it when the engine expects relative paths (such as weights or configuration files) to resolve from a specific directory.
4. Use **Discover & Test** with **Name** and **Executable** filled in. This loads the engine through `fastchess --gui`, runs the GUI compliance check, and shows the discovered options. If the engine fails, the status line shows `FAILED: <reason>`.
5. Use **Full compliance** for the standalone `fastchess --compliance <engine>` suite; its captured output is shown in a modal overlay (`Full compliance - PASSED / FAILED / TIMED OUT`). A 90-second timeout kills the process tree and reports a timeout.

![Full compliance overlay showing passed compliance steps for Stockfish](images/full-compliance.png)

*The **Full compliance** overlay (cropped): scroll through the step-by-step output; click **Close** to return to the Engine Manager.*

Common causes and messages:

| Symptom | Likely cause / fix |
|---|---|
| `Name and path are required.` | Fill both **Name** and **Executable** before **Save engine**. |
| `Engine executable not found: <path>` | Saved path is wrong or the file was moved; select the engine and correct **Executable**, then save. |
| `Engine load failed: <reason>` | Bad executable, missing weights/arguments, bad working directory, or engine crashed during UCI initialization. Check the **Console** dock and try **Discover & Test**. |
| `Engine error: <reason>` / `Engine move rejected: <reason>` | Engine rejected a position/move or stopped unexpectedly during play or analysis. Start a **New Game** or verify the engine passes **Discover & Test**. |
| `No engine selected — add one in Engines.` | Pick an engine on the Main Board; if the picker is empty, add one in **Engines…** first. |
| `Select both engines for the Engine vs Engine match.` | Choose both a **White** and **Black** engine in the Engine Match dialog (add engines in **Engines…** if the pickers have fewer than two names). |
| `FAILED: <reason>` / `Compliance FAILED: <reason>` | **Discover & Test** or **Full compliance** failed; read the message, verify the path/arguments, and check engines.json. |
| Non-numeric spin error during save | A numeric (`spin`) UCI option contains non-numeric text; enter a number inside the displayed `min..max` range. Out-of-range numbers are clamped automatically. |

Lc0 tips: if you see missing backend or weights errors, confirm the weights file exists and the `--weights=` argument uses the exact path; on machines with multiple backends, use the backend flag supported by your Lc0 build. If an engine works when launched from a terminal but not here, copy the same working directory and argument string into **Arguments** / **Work dir**.

## Telemetry fields (WDL / EPS / MovesLeft) do not appear

The player bars show whatever search telemetry the engine actually reports:

```text
+0.42 · depth 14/28 · WDL 542/410/48 · 14.2k nps · 9.8k eps · M 38
```

- **Eval** is always derived from the engine score (`+0.42`, `-0.17`, `#M3`, etc.).
- **depth** / `depth N/S` appears when the engine reports depth (and optionally selective depth).
- **WDL w/d/l**, **eps**, and **M MovesLeft** appear only when the engine emits those UCI info fields.
- **nps** appears when reported; if a bar has only nodes information and no other segments, it shows `N nodes`.

Knighty enables the standard telemetry options automatically on engines that advertise them:

- `UCI_ShowWDL`
- `UCI_ShowEPS`
- `UCI_ShowMovesLeft`

For tournaments this is done in the generated command line (`option.UCI_ShowWDL=true`, etc.) using the engine's saved option schema, unless you already saved an explicit value for that option. For interactive `--gui` sessions, the `fastchess` backend enables these options after load when the engine advertises them and no explicit option was configured.

If fields are still missing:

1. Run **Discover & Test** on the engine so its UCI option schema is discovered and saved. Fresh un-tested engines have no saved schema, so tournament auto-enabling cannot know whether options exist.
2. If an engine advertises a telemetry option but you want it disabled, save an explicit option value for it (for example `UCI_ShowWDL=false`).
3. If the engine does not advertise the option, those segments cannot be shown. WDL specifically requires all three values (`wdl` win/draw/loss) from the engine.
4. Engines report these fields only while searching; idle or stopped positions have no live telemetry.

## Reset layout, themes, and window state

- **Splitter handles:** drag any visible splitter line to resize panes. **Double-click** a splitter handle to reset that splitter to its default size (on non-Windows builds, double-tap). There is no single global "reset all layout" button.
- **Persistent layout:** sizes are saved to `%APPDATA%\Knighty\layout.json` and restored on launch. The file stores ratios/heights for the Main Board right dock and console, and the Tournament Manager panes/graph plus Engine Manager splitter. Defaults include right dock ratio `0.30`, console height `150`, tournament control ratio `0.34`, watch notation ratio `0.26`, watch eval graph height `68`, and engines form ratio `0.62`.
- **Hard reset:** close the app, delete (or rename) `%APPDATA%\Knighty\layout.json`, and restart. Missing or corrupt layout files fall back to defaults automatically. Values in the file are clamped to safe minimums/maximums on load; out-of-range values are corrected.
- **Themes:** choose one of the bundled themes from the **Theme** picker on the Main Board; the selection applies across Main Board, Tournament Manager, Engine Manager, dialogs, overlays, and the title bar. Theme choice is not stored in `layout.json`; see [Interface and Shortcuts](interface-and-shortcuts.md) for theme names and appearance details.
- **Sound:** **Sound: On / Sound: Off** toggles generated move/capture/check/game-end tones. Muted skips playback; the generated WAVs live in the app data `sounds` folder.

## Missing config or PGN output after stopping

- To save a resumable tournament snapshot, fill **Save config** (`ConfigOutEntry`) before starting. On exit or **Stop / Abort**, the app asks `fastchess` to stop gracefully (`-events control=true`), so `fastchess` can write the config and PGN. If the child ignores the stop request for more than about 4 seconds, the app kills the process tree as a fallback; in that case output may be incomplete.
- **PGN output** works the same way: set **PGN output** before starting. **Save PGN** on the Main Board writes the local game immediately to a dated `knighty-*.pgn` under your Documents folder.
- To resume, enter or browse to the saved JSON in **Resume config** and click **Start tournament**. Resume relies on the config containing engines, TC, and rounds; engine selection in the list is not required when resuming. A missing or unreadable resume config produces a start failure in the Tournament Manager status line.

## Common message reference

| Where | Message | Meaning / action |
|---|---|---|
| Status bar | `Connected to fastchess --gui.` | Interactive session is ready. |
| Status bar | `fastchess --gui failed: ...` | Start failed; check `fastchess.exe` and its `--gui` fork support. |
| Status bar | `Engine thinking…` / `Engine is not thinking.` | Engine move/search state. Use **Move now** to request the best move so far while searching. |
| Status bar | `Analysis stopped.` | Stop analysis completed; the multi-PV analysis lines and PV arrows are cleared. |
| Engine Match dialog | `No valid openings found in '<file>'.` / `Load an opening book file (.epd or .pgn) first.` | The chosen book had no valid entries, or no book is loaded yet. Check the file format/path or load an `.epd`/`.pgn` book. |
| Board Setup overlay | `Position rejected: <reason>` | `fastchess --gui` rejected the generated FEN; check the piece placement and side to move. |
| Status bar | `FEN rejected: ...` | `fastchess --gui` rejected the FEN; enter a valid placement and side-to-move (with castling/en-passant if needed). The GUI strips newlines, surrounding quotes, and a `position fen ` / `fen ` prefix, and the backend canonicalizes extra whitespace and trailing EPD opcodes. |
| Status bar | `PGN import failed: ...` | File picker/read/import failed; verify the PGN or choose another game in the picker. |
| Tournament Manager | `Select at least two engines (or enter a config file to resume).` | Select two or more saved engines in the tournament list, or provide a resume config file. |
| Tournament Manager | `fastchess exited before finishing (check engine/book/TC paths).` | The tournament process quit before a `tournament_finished` event. Check engine paths, opening book, and limit syntax. |
| Tournament Manager | `Failed to start: ...` | Process launch or argument validation failed; fix the reported field. |
| Engines | `No engines yet. Add lc0.exe or Stockfish, then Discover & Test.` | The registry is empty; add an engine. |
| Engines | `Full compliance timed out.` (overlay output also notes `Compliance check timed out after 90s.`) | **Full compliance** exceeded 90 seconds and the process tree was killed. Check engine responsiveness or arguments. |
| Console dock | `>> {...}` / `<< {...}` | Raw NDJSON sent to/received from `fastchess --gui`; useful for diagnosing protocol or engine errors. |

## If the app or an engine seems stuck

1. Open the **Console** dock (**Console** button) to view the raw `fastchess --gui` exchange and stderr lines.
2. Close any modal overlay with its **Cancel**/**Close** button; `Esc` closes the Engine Match, Board Setup, or PGN picker overlays on the Main Board (when no guarded text box/picker has focus) but does not close the compliance overlay.
3. Stop an active tournament with **Stop / Abort** (waits up to ~4 seconds before forced cleanup). To stop an Engine Match/Watch, click **Stop Match** while it is running; if it is paused, click **Resume** first, then **Stop Match**.
4. Use **Stop analysis** to end analysis; loading a new position or starting a match stops or resets analysis as needed.
5. Close the window normally (`WM_CLOSE`) so sessions and engine processes are disposed and child processes are torn down.

## Files and folders reference

| Path | Contents |
|---|---|
| `%APPDATA%\Knighty\engines.json` | Saved engines, modified options, compliance result, and discovered option schemas. |
| `%APPDATA%\Knighty\layout.json` | Splitter ratios, console height, and graph height. |
| `<Documents>\knighty-YYYYMMDD-HHMMSS.pgn` | Default target for **Save PGN** on the Main Board. |
| Your configured paths | Tournament **PGN output**, **Save config**, **Resume config**, opening book (`.epd` / `.pgn`), and per-engine weights/files. |
| App data `sounds\*.wav` | Generated UI tones (`move`, `capture`, `check`, `end`). |

Backing up `engines.json` is recommended before bulk engine edits. If you copy it to another machine, update every `Path`, `Args` weights path, and `Dir` to that machine's locations. Existing configs from earlier `%APPDATA%\FastChessGui\` builds are migrated automatically to `%APPDATA%\Knighty\` on first launch.
