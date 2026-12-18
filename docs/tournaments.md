# Tournaments

The **Tournament Manager** page configures and runs a complete `fastchess` tournament: Round-Robin or Gauntlet, any number of engines, limit modes, opening books, PGN and resumable config output, draw/resign adjudication, SPRT, a live watch board, and standings/crosstable views.

Open it with **Tournament** on the Main Board toolbar. **← Back** returns to the Main Board. Tournament Manager resets its transient form/tournament state on entry, so each visit starts with a clean configuration form; to continue a previous run, enter or browse to its saved JSON in **Resume config**.

On narrow windows the right control panel is scrollable; drag the splitters to give more room to the watch board or settings (see [Interface and Shortcuts](interface-and-shortcuts.md#resizable-splitters-and-layout-persistence)).

## Selecting engines

At the top of the right panel, **Engines (select 2 or more)** lists your saved engines. Click entries to add/remove them from the multi-selection. The selected engines are passed to `fastchess` in selection order as `-engine cmd=<Path> name=<Name> ...`.

![Tournament Manager setup with both saved engines selected](images/tournament-setup.png)

*Tournament Manager before starting: tick two or more engines at top right, then set Type, Rounds, Games, Limit, opening book/output, adjudication, and SPRT.*

- A new tournament requires at least two selected engines; otherwise the status shows `Select at least two engines (or enter a config file to resume).`
- If you enter **Resume config**, engine selection is not required — the saved config already contains the engines.
- Each engine's saved **Arguments**, **Work dir**, and non-default **Options** from [Engines](engines.md) are included automatically in the fastchess command line.

## Tournament format and size

| Field | Values / default | Meaning |
|---|---|---|
| **Type** | `roundrobin` (default), `gauntlet` | Tournament pairing format passed as `-tournament`. Round-Robin pairs every selected engine against every other selected engine; Gauntlet uses fastchess's default `gauntlet_seeds=1` (the GUI sends no extra gauntlet-seed flags), so the first engine in the generated `-engine` list is the seed and plays the remaining engines as opponents. |
| **Rounds** | Numeric entry, default `1` (minimum 1) | Number of rounds; passed as `-rounds N`. |
| **Games** | Numeric entry, default `2` (minimum 1) | Games per pairing per round; passed as `-games N`. For two engines, `Rounds=1, Games=2` produces a two-game match with one game per colour. |
| **Conc.** | Numeric entry, default `1` (minimum 1) | Concurrent games; passed as `-concurrency N`. With concurrency 2 or more, multiple games are live at once and can be watched/switched individually. |

## Limit modes (time / nodes / movetime / depth)

Next to **Limit**, choose a mode from the picker and type a value into the adjacent entry. Changing the mode updates the placeholder and replaces the value with that mode's default when the current value is blank or one of the standard defaults (`10+0.1`, `1000`, `1`, or `10`); custom text is left as typed. The GUI builds the corresponding `-each` argument for fastchess:

| Limit mode | Default / placeholder | Accepted values | fastchess argument |
|---|---|---|---|
| **TC** | `10+0.1`; placeholder `e.g. 10+0.1, 60+0.6` | Clock time control (seconds base + increment in fastchess syntax), e.g. `10+0.1`, `60+0.6`, `2+0.05`, `3+0.05`, `5:00+0` | `-each tc=<value>` |
| **Nodes** | `1000`; placeholder `nodes/move (e.g. 1000, 10k)` | Positive node count per move. Commas and underscores are ignored; suffix `k` = ×1,000, `m` = ×1,000,000. Examples: `1000`, `10000`, `10k`, `1m`, `10,000`. | `-each nodes=<count>` |
| **Movetime** | `1`; placeholder `sec/move (e.g. 0.5, 1)` | Positive seconds per move, e.g. `0.5`, `1`, `1.5`; a trailing `s` is accepted. | `-each st=<seconds>` |
| **Depth** | `10`; placeholder `plies (e.g. 8, 12)` | Positive fixed search depth in plies, e.g. `8`, `12`. | `-each depth=<plies>` |

- A blank TC entry falls back to `10+0.1`; blank/other modes fall back to their default.
- You can type an explicit `fastchess` prefix directly in the value even when the picker is left on **TC**:
  - `nodes=1000` or `nodes=10k` → Nodes mode
  - `st=1` (seconds) → Movetime
  - `movetime=500` (milliseconds; converted to `0.5` seconds) → Movetime
  - `depth=10` or `plies=10` → Depth
  - `tc=10+0.1` → TC
- Invalid values stop the start with a status message, for example `Invalid node limit '<raw>' (use e.g. 1000, 10000, 10k).`, `Invalid movetime '<raw>' (seconds per move, e.g. 0.5 or 1).`, `Invalid depth '<raw>' (positive ply count, e.g. 8 or 12).`, or `Time control cannot be empty (e.g. 10+0.1).`

## Opening book, PGN output, and configuration files

### Opening book

- **Opening book** entry: path to an EPD or PGN file (placeholder `EPD/PGN path (optional)`).
- **Browse…** opens the `Opening book (EPD/PGN)` file picker and sets the format picker to `pgn` when the filename ends in `.pgn`, otherwise `epd`.
- The adjacent format picker contains `epd` and `pgn`.
- When a book path is filled in, the command line includes `-openings file=<path> format=epd|pgn` (the whole `file=...` token is quoted if the path contains spaces or quotes). Leave it blank for no opening book.

### PGN output

- **PGN output** entry: destination PGN path (placeholder `PGN output path (optional)`).
- **Browse…** picks any file to choose a folder and fills in `<folder>\knighty-<yyyyMMdd-HHmmss>.pgn`.
- When filled in, `-pgnout file=<path>` is passed (whole token quoted if needed). `fastchess` writes the tournament PGN progressively and completes it on graceful finish/stop.

### Save config and Resume config

- **Save config** (`ConfigOutEntry`, placeholder `Config output path (optional)`): **Browse…** chooses a folder and fills in `<folder>\knighty-config-<yyyyMMdd-HHmmss>.json`. When set, `-config outname=<path>` (whole token quoted if needed) tells `fastchess` to save a complete resumable config snapshot (engines, TC, rounds, etc.) on exit — including a graceful **Stop / Abort**.
- **Resume config** (`ConfigEntry`, placeholder `Saved config file path (optional)`): **Browse…** selects an existing saved JSON config. When set, the generated command line is only:

```text
-config file=<saved-config.json> -events file=- info=true multipv=true interval=200 control=true
```

  (each `file=...` token is quoted if the path contains spaces or quotes). `fastchess` resumes from the config (engines, TC, and rounds come from the file; the Engines list and Rounds/Games/Limit fields are not used for this run). If both **Resume config** and **Save config** are filled, resume takes precedence and nothing else (including `outname`) is passed; leave **Resume config** blank when starting a new run with **Save config**.

### Graceful Stop / Abort

The runner starts every tournament with `-events file=- info=true multipv=true interval=200 control=true`. This includes the stdin control channel. Clicking **Stop / Abort** (or leaving the page while running) sends `stop` to the `fastchess` process and waits up to about 4 seconds for a graceful exit; `fastchess` can then finish writing `ConfigOut` and PGN output and stop engine children. If it has not exited after that wait, the process tree is killed as a fallback.

## Adjudication and SPRT

### Draw adjudication

Enable the **Draw** checkbox and fill its fields:

| Field | Default | Meaning |
|---|---|---|
| Move number entry | `40` | Move number from which draw adjudication applies (`movenumber=`) |
| `cnt` entry | `8` | Consecutive moves required (`movecount=`) |
| `cp` entry | `10` | Score threshold in centipawns (`score=`) |

When enabled, the command line adds `-draw movenumber=40 movecount=8 score=10` (using your values).

### Resign adjudication

Enable the **Resign** checkbox and fill its fields:

| Field | Default | Meaning |
|---|---|---|
| `Resign cnt` entry | `3` | Consecutive moves at/below the threshold (`movecount=`) |
| `cp` entry | `600` | Centipawn score threshold (`score=`) |

When enabled, adds `-resign movecount=3 score=600` (using your values).

### SPRT

Enable the **SPRT** checkbox and set:

| Field | Default |
|---|---|
| **SPRT elo0** | `0` |
| **elo1** | `5` |
| **alpha** | `0.05` |
| **beta** | `0.05` |

When enabled, adds `-sprt elo0=0 elo1=5 alpha=0.05 beta=0.05` (numeric values are formatted without trailing zeros where applicable). The live SPRT LLR bar appears in the control panel when the backend reports SPRT status; it is hidden when SPRT is not active.

## Starting, monitoring, and stopping

Click **Start tournament**. The button becomes disabled and **Stop / Abort** becomes enabled while the process runs. Status messages include:

- `Tournament starting…` while `fastchess` starts.
- `Tournament started: <N> games, concurrency <C>.` when the `tournament_started` event arrives.
- `Games <played>/<total>` (plus ` · SPRT LLR <value>` when SPRT is active) on each `standings` update.
- `Tournament finished: <reason> (resumable: True|False)` when the `tournament_finished` event arrives.
- `Stopped.` after **Stop / Abort** completes.
- `Failed to start: <reason>` for startup/argument errors.
- `fastchess exited before finishing (check engine/book/TC paths).` if the process exits early without a finish event; **Start tournament** is re-enabled.
- Lines from `fastchess` stderr containing `error` (case-insensitive) are shown in the status line while the run belongs to the current tournament.
- `Select at least two engines (or enter a config file to resume).` if you start without enough engines and no resume config.
- `fastchess.exe not found (set FASTCHESS_PATH or build the fork).` if the backend cannot be located (see [Troubleshooting](troubleshooting.md)).

### Generated tournament command line

For a fresh tournament, `TournamentArgs.Build` produces arguments in this shape (a whole `key=value` token containing a space or `"` is wrapped in double quotes, with internal quotes backslash-escaped):

```text
-engine cmd=<path> name=<Name> [args=<args>] [dir=<dir>] [option.<Name>=<Value> ...] ...
-each <limitArg>
-tournament <roundrobin|gauntlet>
-rounds <R> -games <G> -concurrency <C>
[-openings file=<book> format=<epd|pgn>]
[-draw movenumber=<n> movecount=<n> score=<n>]
[-resign movecount=<n> score=<n>]
[-sprt elo0=<v> elo1=<v> alpha=<v> beta=<v>]
[-pgnout file=<pgn>]
[-config outname=<config>]
-events file=- info=true multipv=true interval=200 control=true
```

Telemetry auto-enabling: for each selected engine whose saved `OptionSchema` contains `UCI_ShowWDL`, `UCI_ShowEPS`, or `UCI_ShowMovesLeft` and where you have not saved an explicit value for that option, the builder appends `option.UCI_ShowWDL=true` / `option.UCI_ShowEPS=true` / `option.UCI_ShowMovesLeft=true` inside that engine's `-engine` arguments. See [Engines](engines.md#automatic-telemetry-options).

The `-events ... control=true` feed is always emitted at the end, including when resuming from config.

## Live Watch view

The left side of Tournament Manager is a live spectator board fed by `fastchess`'s `-events` stream. It shows:

- **Watch title** (`WatchTitleLabel`): `Live · Game <id> · <White> vs <Black>` while following a running game; `Game <id> · <White> vs <Black> · <Result>` when the watched game is finished; or `Review · Game <id> · <White> vs <Black> · ply <P>/<N>` while inspecting an earlier ply.
- **Flip** button in the watch card header flips the watch board, eval bar, player bars, and clocks.
- **Open in Analysis** button in the header (disabled until a game is selected) hands the watched game to the Main Board: if a tournament is still running a confirmation dialog appears (`Open in Analysis`: `Stop tournament and open this game on Main Board?`, `Yes` / `Cancel`); `Yes` stops the tournament and opens the game on the Main Board. If the tournament is finished, the handoff happens immediately.
- Embedded **EvalBarView** and **BoardView**: the board replays the watched game's SAN/UCI moves with live position; player bars show White/Black engine names, captured piece glyphs, material advantage (`+N`), live clocks (`m:ss` from `wtime`/`btime`), and the side-to-move accent border on the active clock card. Finished games hide the active accent.
- **Live player telemetry** on both player bars, using the same compact format as the Main Board: `Eval · depth/depthSel · WDL w/d/l · nps · eps · M MovesLeft` (WDL figures are permille values reported by the engine, e.g. `542/410/48`; only fields reported by the engine are shown; see [Engines](engines.md#automatic-telemetry-options)). Watch bar telemetry refreshes at a throttled rate (~1 Hz) so long tournaments stay responsive and memory-flat.
- **Watch eval panel** (`WatchEvalLabel` shows White-POV eval text such as `+0.42`/`#M3`; the engine line shows engine name, depth/nodes/PV summary; initial text is `+0.00` / `Start a tournament to watch live games.`).
- **Opening label** (`WatchOpeningLabel`) appears when the watched moves from the standard start position match a known ECO opening name from the built-in ECO catalog.
- **SAN notation** (`WatchNotationRows`): two-column move number + White/Black SAN buttons built from the watched game's history. Clicking a notation cell scrubs the watch board to that ply. Notation is windowed to 64 move-pair rows around the active/review ply for bounded native memory; automatic live tail scrolling is throttled.
- **Watch eval graph**: an eval-over-plies graph built from the per-ply White-POV eval series (`PlyEvals`). Click the graph to scrub to the nearest ply; clicking the right edge/last ply returns to live. With no eval data it draws `No eval data yet`.
- **Watch footer** (`SAN from fastchess -events · PV arrow live`) is static helper text.

![Tournament Manager live watch with player clocks, notation, SPRT LLR bar, Standings, and Games list](images/tournament-watch-standings.png)

*Live SPRT run: click a game in the **Games (click to watch live)** list to switch boards; use **Standings** / **Crosstable** to switch the results view below the SPRT bar.*

### Auto-follow, review, and game switching

- On **Start tournament**, the first game that starts is followed automatically. When the watched game finishes or a new game becomes active, the view auto-follows the next active game unless you have pinned a different game by clicking in the **Games** list.
- **Games (click to watch live)** lists every game seen by the event feed:
  - live game button: `● #<id> <White> vs <Black> · live ply <N>`
  - finished game button: `#<id> <White> vs <Black> · <plies> plies · <Result>`
  - selected/watch game is highlighted with the theme accent; finished games use muted text unless selected.
- Clicking a game button switches the watch board to that game immediately and disables auto-follow for the rest of the current run (select another game from the list at any time).
- Clicking any watch notation cell or the watch eval graph sets a **review ply**. While reviewing, a `Review · Game <id> · <White> vs <Black> · ply <P>/<N>` title appears; the review stays put even as new moves arrive. Return to live by clicking the right edge/last point of the graph (or selecting the live game again). If you choose another game from the Games list, review clears and the selected game shows live/final.
- If a live watch has multiple concurrent games (`Conc.` > 1), every game is tracked independently in the Games list and you can switch between their boards and histories at will.
- When no game is selected, the board is cleared and the notation shows `No game selected yet.` (the Games list shows `No games yet.` when empty); status messages from the runner are shown in **StatusLabel**.

### Standings and Crosstable

Below the start/stop controls, **Standings** and **Crosstable** toggle between two views (the header label changes to match the active view):

- **Standings** (default): a ranked list built from each `standings` event, sorted by score descending, then Elo descending; one line per engine:

```text
1. <Name>   <games>g  <wins>-<draws>-<losses>  <score>%  Elo <+elo> ± <elo_error>
```

  The toggle row updates `StandingsHeaderLabel` between `Standings` and `Crosstable`. Both views show `No standings yet.` before any standings arrive, and `No engines in standings.` when the standings list is empty.
- **Crosstable**: an N×N head-to-head grid built from the `standings` event's `h2h` pairs. The top-left column header is `Engine`, followed by engine names; row headers show `<Rank>. <Engine>`; diagonal cells show `—`; unplayed pairings show `·`; played cells show `+W -L =D` on the first line and the row engine's points (`W + 0.5×D`, formatted to at most two decimals) on the second line. Reverse pairings swap wins/losses from the row engine's perspective. Cells with more than 0.5 points use the accent color; diagonal and unplayed cells use muted text.

![Tournament Manager Crosstable view with live SPRT LLR bar and Games list](images/tournament-watch-crosstable.png)

*Crosstable view during a live run: played cells list `+W -L =D` and points; the active game stays highlighted in the **Games** list.*

### SPRT bar

When the backend reports SPRT status, **SprtBarView** renders a compact LLR bar above the standings area:

```text
SPRT LLR +1.42 [-2.94, +2.94] · continue
```

- The label prints `SPRT LLR` with a signed LLR and signed lower/upper bounds, followed by the result string (`continue`, `h0`, or `h1`).
- The horizontal track spans `[lower_bound, upper_bound]` with a zero tick and bound ticks; fill runs from zero toward the current LLR; positive progress is accent/green (success on H1), negative is warning color. When the bounds span is zero it falls back to a symmetric range. When SPRT is disabled or status is unavailable the bar is hidden.

### Open in Analysis handoff

Clicking **Open in Analysis** captures the currently watched game's `StartFen`, moves (`Uci`), per-ply eval series (`PlyEvals`), White/Black names, and result into the app handoff state, then navigates to the Main Board. On the Main Board:

- the position and full move sequence are loaded through `fastchess --gui`;
- the per-ply eval series is attached to the Main Board graph so it renders immediately;
- the footer reports `<White> vs <Black> (<Result>) — ready on Main Board.` and the player bars use the tournament player names;
- you can scrub the graph/notation/toolbar or click **Analyze** to analyze any viewed ply without truncating history. (If the handoff is a finished terminal position, scrub back to an earlier ply before **Analyze**; the app tells you the position is game over.)

If the tournament is still running when you click **Open in Analysis**, confirm the stop dialog first. Stopping uses the same graceful stop path as **Stop / Abort**.

### Watching game events

The stream handler understands these schema-1 events: `tournament_started` (total games, concurrency), `game_started` (game id, round, players, start FEN, opening list, initial clocks), `move` (UCI, SAN, FEN, clocks, score/depth/PV), `thinking` (live score, depth, nodes, nps, eps, wdl, movesleft, hashfull, tbhits, multipv, PV), `game_finished` (result, termination, reason, plies), `game_aborted` (result `*`, termination `interrupted`), `standings` (ranked engines, scores, Elo, error, SPRT status/LLR, h2h), and `tournament_finished` (reason, resumable). Live engine updates are coalesced/throttled for UI smoothness; thinking updates update the live bars/engine/eval without rebuilding the board or notation on every engine tick.

## Practical tournament recipes

- **Quick 2-game reliability check, no opening book:** select two engines, Type `roundrobin`, Rounds `1`, Games `2`, Limit `TC` `3+0.05`, Conc. `1`, click **Start tournament**, watch the live board and final standings.
- **SPRT test with resumable output:** select engines, set Rounds/Games, choose **Save config** path, **PGN output** path, enable **SPRT** with your `elo0/elo1/alpha/beta`, start; when finished or stopped, use **Resume config** with the saved JSON to continue.
- **Opening-book test:** fill **Opening book** with an `.epd` or `.pgn` file (or Browse), leave Type/Rounds/Games, start and watch each game replay the book opening.
- **Gauntlet with concurrency:** select the engines in the desired `-engine` order (the first is the seed with fastchess's default `gauntlet_seeds=1`), choose `gauntlet`, set `Conc.` > 1, start; switch between live games in the Games list and inspect final standings/crosstable.
- **Analyze a finished tournament game on the full board:** click the game in **Games**, then **Open in Analysis**, and use Main Board scrubbing + `Analyze` (and the eval graph) to study it.
