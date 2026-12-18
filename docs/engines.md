# Engines

The **Engines…** page is the Engine Manager. It keeps the list of UCI engines you have configured, discovers each engine's options through `fastchess --gui`, persists your edited options, and runs compliance checks.

All engine execution itself is done by `fastchess`; Knighty stores only the engine definitions and uses `fastchess --gui` requests (`engine_load`, `engine_newgame`, `engine_go`, `engine_stop`, etc.) to run engines.

## Opening the Engine Manager

From the Main Board toolbar, click **Engines…**. The page header reads **Engine Manager** and has a **← Back** button in the top-left to return to the Main Board.

The page has two areas:

- **Editor** (top, scrollable): the selected engine's name, executable, arguments, working directory, UCI option editor, and action buttons.
- **Saved engines** (bottom list): every engine stored in `engines.json`, with the engine name in bold and executable path underneath. Select an entry to load it into the editor. The list is reloaded when the page opens and its count appears in **Saved engines (N)**.

![Knighty Engine Manager with Stockfish selected and typed UCI options](images/engine-manager.png)

*The Engine Manager: select a saved engine in the bottom list, edit its fields and typed UCI options above, then save or test it. Example paths are shown.*

## Adding and saving an engine

Fill in the fields in the editor:

| Field | What to enter |
|---|---|
| **Name** | A display name, for example `Lc0` or `Stockfish`. Names are matched case-insensitively when saving an existing engine. |
| **Executable** | Full path to the engine executable, for example `<path-to-lc0>\lc0.exe` or `<path-to-stockfish>\stockfish.exe`. Use **Browse…** to pick a file. |
| **Arguments** | Optional command-line arguments passed to the engine, for example `--weights=<path-to-weights-file>` for Lc0. |
| **Work dir** | Optional working directory for the engine process. Use **Browse…** to pick any file in that directory; the directory path is filled in. |
| **Options** | Raw UCI options in `Name=Value; Name2=Value2` form, shown until a UCI option schema has been discovered. |

Click **Save engine**:

- **Name** and **Executable** are required. Missing fields show `Name and path are required.`
- Spin options are validated and clamped to their advertised `min..max` range before saving.
- Only options that differ from the engine's discovered defaults are stored for that engine (`N modified option(s)` in the confirmation).
- Saved engines are written immediately to `%APPDATA%\Knighty\engines.json`.

Selecting an engine and clicking **Delete selected** removes it from the saved list and deletes the entry from `engines.json`; the editor resets to a blank raw-options form and shows `Deleted '<name>'.`

## Discover & Test and the UCI option editor

Click **Discover & Test** (with **Executable** filled in) to start the engine through `fastchess --gui` and inspect what it actually supports. The page:

1. Loads the engine (using **Arguments** and **Work dir**) and asks `fastchess` for its UCI option schema.
2. Runs `fastchess`'s `engine_compliance` check on the loaded engine.
3. Saves the engine automatically when **Name** is filled in; if **Name** is empty the check still runs but the engine is not saved (`no name — not saved`).
4. Shows either the typed option editor or, if the engine exposes no schema, the raw **Options** entry.

The status line reports the discovered option count and compliance result, for example:

```text
OK: <engine name> · N options · compliance pass.
```

### Typed option editor

When a schema is available, the raw row is replaced by:

- **Options** with a filter entry: **Filter UCI options…** Filters the editor live by option name (case-insensitive substring match). When nothing matches it shows `No options match this filter.`
- **Reset defaults**: restores every editor control to the engine's advertised default value and shows `Options reset to engine defaults.` Click **Save engine** afterwards to persist the defaults.
- A scrollable list of option controls, generated from the engine's advertised option types:

| UCI option type | Editor control | Saved value |
|---|---|---|
| `check` | Switch | `true` / `false` |
| `spin` | Numeric entry, with a `min..max`, `min …`, or `max …` hint when advertised | Number text; clamped into range on save |
| `combo` | Picker with the advertised `vars` | Selected choice text |
| `string` (including path-like names) | Entry; if the option name contains `file`, `path`, `dir`, or `weights`, a **Browse…** button is added. Names containing `dir` (or `path` without `file`/`weights`) fill the selected file's directory; names containing `file` or `weights` fill the selected file path. | Entry text |

Pure engine button options are omitted from the editor. Non-numeric spin values stop a save and show `{option} must be a number` (plus the `between min and max` range when both are advertised); numeric out-of-range values are clamped into the advertised `min..max` range in the editor and on save. A discovered schema is stored with the engine so the typed editor is available next time the app starts. When a filter hides every option, the editor shows `No options match this filter.`; if the schema contains no configurable options it shows `This engine exposes no configurable options.`

### Raw options fallback

If an engine has not been tested yet, exposes no configurable options, or no schema was saved, use the **Options** entry with semicolon-separated pairs:

```text
Threads=4; Hash=512; MultiPV=2
```

Click **Save engine** to persist the raw values.

## Full compliance

**Full compliance** runs the standalone `fastchess` compliance suite:

```text
fastchess.exe --compliance <engine-executable> [engine arguments]
```

![Full compliance overlay showing passed compliance steps for Stockfish](images/full-compliance.png)

*The **Full compliance** overlay: each check step is listed with its result; scroll the output and click **Close** when finished.*

- Uses the **Executable** and **Arguments** currently in the editor; **Path** is required. **Work dir** is not passed to the compliance run.
- Has a 90-second timeout. On timeout the process tree is killed and the result is reported as timed out.
- Captures stdout/stderr asynchronously, strips ANSI colour codes, and combines them into the output view.
- Displays a modal compliance overlay titled **Full compliance — PASSED**, **Full compliance — FAILED**, or **Full compliance — TIMED OUT**, with the captured output (or `(no output)`) and a **Close** button.
- Updates the saved engine's **Compliant** flag when the engine is saved under a name that exists in the registry, and updates the status line (`Full compliance passed for '<name>'.`, `Full compliance failed (exit N).`, or `Full compliance timed out.`).

If the underlying file is missing or cannot be started, the error is reported in the status line (`Compliance FAILED: …`) or in the overlay output. If **Path** is empty, the status line shows `Path is required.`.

If `fastchess.exe` cannot be found, the status line shows `fastchess.exe not found (set FASTCHESS_PATH or build the fork).` See [Troubleshooting](troubleshooting.md).

## Automatic telemetry options

Player bars can show engine search telemetry when the engine advertises it. Knighty enables the standard UCI telemetry options automatically on engines that offer them:

- `UCI_ShowWDL` — win/draw/loss probabilities
- `UCI_ShowEPS` — evaluations per second
- `UCI_ShowMovesLeft` — estimated moves left in the game

How this is applied depends on the mode:

- **Interactive modes** (Main Board, Watch, Engine Match): `fastchess --gui` sends `setoption name UCI_ShowWDL value true` (and the same for `UCI_ShowEPS` and `UCI_ShowMovesLeft`) after loading an engine if that engine advertises the option and you have not explicitly configured it. No GUI checkbox is needed.
- **Tournaments**: the tournament command line adds `option.UCI_ShowWDL=true`, `option.UCI_ShowEPS=true`, and/or `option.UCI_ShowMovesLeft=true` for each selected engine whose discovered schema includes the option, unless your saved engine options already set that option explicitly.

Engines that do not advertise these options simply do not report those fields; the corresponding player-bar segments stay hidden. Discovered options and any explicitly saved values live in `engines.json`; if an engine reports WDL/EPS/MovesLeft only after the options are enabled, running **Discover & Test** once lets the tournament command line know they are available.

## Saved engine storage

Engine definitions are stored as a JSON array in:

```text
%APPDATA%\Knighty\engines.json
```

Each entry uses these fields:

| Field | Meaning |
|---|---|
| `Name` | Display/registry name (unique, case-insensitive) |
| `Path` | Engine executable path |
| `Args` | Optional argument string or `null` |
| `Dir` | Optional working directory or `null` |
| `Options` | Object of saved non-default option values (or `null`) |
| `Compliant` | Last compliance result: `true`, `false`, or `null` if not tested |
| `OptionSchema` | Saved discovered UCI option list (`Name`, `Type`, `Value`, `Min`, `Max`, `Vars`) or `null` |

The file is safe to back up, copy between machines (adjust local engine paths), or edit by hand. Entries with blank `Name` or `Path` are skipped when loading; a corrupt JSON file is treated as an empty list and the next save rewrites it. Deleting the file clears the saved engine list. The file is created automatically the first time an engine is saved.

After changing options or deleting an engine, return to the Main Board or open a new tournament/match to pick up the updated registry. If a plain `--gui` session cannot load an engine, check the executable path, arguments (for example `--weights=...`), and working directory first.
