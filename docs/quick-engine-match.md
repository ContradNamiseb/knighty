# Quick Engine vs Engine Match

A **Quick Engine Match** runs two engines against each other directly on the Main Board — no tournament, PGN output, or standings setup required. It is useful for a quick test of an engine, a new network/weights file, an opening idea, or a specific time control.

## Starting a match

On the Main Board toolbar, click **Engine Match**. This opens the **Engine vs Engine Match** dialog with the hint `Quick match on Main Board (no tournament needed)`.

![Engine vs Engine Match dialog with White, Black, Limit, and Opening controls](images/quick-engine-match.png)

*The quick match dialog. Example: White `Lc0-sycl-int8`, Black `Stockfish`, Limit mode `TC`, value `5:00+0`, Opening `Start position`.*

| Control | Purpose |
|---|---|
| **White** | Engine playing White (picked from your saved engines in **Engines…**). |
| **Black** | Engine playing Black. Defaults to the second saved engine when available. |
| **⇄** (swap button) | Exchanges the selected White and Black engines. |
| **Limit** | Search limit mode: **TC** (default), **Nodes**, or **Movetime (ms)**. |
| Limit value entry | Value for the selected mode. Default `5:00+0` in TC mode. |
| **Opening** | Starting position mode: **Start position** (default), **Current board**, **Named opening (ECO)**, or **Opening book (.epd / .pgn)**. |
| **Cancel** | Closes the dialog without starting. |
| **Start match** | Begins the match with the selected engines and settings. |
| **Load opening only** | Visible for ECO/book modes; loads the selected opening position on the Main Board without starting a match. |

If an engine picker has no selection (for example the saved engine list is empty), validation reports an error in the dialog (`Add at least one engine in Engines… first, then choose White and Black.`, or `Select engines for both White and Black first.` if the match cannot start); the same engine may be selected on both sides. The Main Board toolbar **Watch** button is a shortcut: with engines already chosen in the **Engine** and **Opponent** pickers it starts a match from the start position immediately; otherwise it opens the same dialog.

### Limit modes and values

- **TC** — real clock time control plus increment. Examples: `5:00+0` (5 minutes + 0 seconds), `3:00+2`, `10+0.1`, `0:30+1`, `5m+0`. Bare values are seconds (`3`), a trailing `m` means minutes (`5m`), a colon means minutes:seconds (`3:00`), and a trailing `s` is also accepted (`0.1s`); the increment follows `+`.
- **Nodes** — fixed node limit per move. Examples: `1000`, `10k`, `1m`, `10000`; commas and underscores are accepted (`10,000`). Switching to this mode replaces an empty or invalid value with `1000`.
- **Movetime (ms)** — fixed search time per move in milliseconds. Examples: `500`, `1000`; switching to this mode replaces an empty or invalid value with `1000`.

Invalid limit values are reported in the dialog (`Invalid search limit '<raw>'.`) and no match starts. In **TC** mode, clocks tick during the side to move's turn, increments are applied after moves, and reaching zero flags that side and stops the match (`White lost on time. Watch stopped.` or `Black lost on time. Watch stopped.`). Clocks display `m:ss`, switching to `m:ss.t` under 20 seconds.

### Opening modes

- **Start position** — standard initial chess position.
- **Current board** — uses the position currently on the Main Board (including the current history/position). Useful for testing an endgame, a middlegame position, or a position you just loaded with **Set FEN** / opening browsing.
- **Named opening (ECO)** — opens a searchable built-in ECO catalog. Use the filter entry (placeholder `Search opening by name or ECO (e.g. Sicilian, Ruy Lopez, London, B90)…`) to narrow the list. Matching entries are shown as buttons (up to the first 60 are rendered; refine the filter for more). Select one, or click **Random** to pick randomly from the current filtered set (if the filter matches no entries, **Random** falls back to the whole book). The label above the list shows `Selected: <entry label>` with a match count such as `(12 of 300)` (or `showing first 60 of <total> — type to filter or click Random`). Switching opening modes clears the filter and selection. **Load opening only** places the selected opening on the Main Board.
- **Opening book (.epd / .pgn)** — click **Browse book…** and choose an EPD or PGN file. EPD lines are loaded as positions; PGN games (or headerless opening lines) are split into individual entries and labeled by ECO/opening/variation or event/players. Filter, select, or randomize exactly as in ECO mode. The chosen path is shown in the book field. If the file has no usable entries, the dialog shows `No valid openings found in '<file>'.`

![Named opening (ECO) mode filtered to Sicilian openings](images/quick-engine-match-eco.png)

*Named opening (ECO) mode: type `Sicilian` in the filter, click **Random** or pick an entry from the list, then click **Load opening only** or **Start match**.*

The selected opening is applied when **Start match** is clicked (or immediately with **Load opening only**), the board is set to that position, clocks and annotations are reset, and White moves first (or the side to move of the loaded FEN).

## Playing and controlling the match

After starting, the two engines play automatically on the Main Board. The **White** and **Black** engine names appear in the player bars, with captured pieces/advantage and live clocks, and board inspection tools remain usable (notation, eval bar, eval graph, console, flip, and annotations).

| Control | Where | Effect |
|---|---|---|
| **Pause** | Main Board engine bar **Watch** button while match is running | Stops both engines and freezes the match clock; status reports `Engine match paused — scrub, analyze, or click Resume.` The button changes to **Resume**, and **Analyze** can be used while paused. |
| **Resume** | Same button while paused | Stops active analysis if needed, reloads engines if needed, returns to the latest live position, resumes the clock, and asks the side to move to search again. Reported as `Resumed <White> (White) vs <Black> (Black)…` |
| **Move now** | Engine bar (or top toolbar while running) | While an engine is thinking in a match/watch, asks that engine to stop searching and play its best move found so far; the game then continues with the other engine. When nothing is thinking it reports `Engine is not thinking.` |
| **Stop Match** | Top toolbar **Engine Match** button (changes from Engine Match while running) | Stops both engines and ends the match (`Engine match stopped.`). |
| **New Game** | Main Board | Ends the match/watch and resets to a new local game. |

While an engine match is running, human move input is blocked with `Engine watch is running — stop the watch to play.`. Use **Flip** to change board orientation, **Live** / scrub buttons, notation cells, and the eval graph to inspect the game history; while paused you can also analyze the current position. Resuming stops active analysis, returns to the live position, and continues play.

The match also ends naturally when the game ends on the board (checkmate, stalemate, or draw rules) or either clock reaches zero. In clock mode, the losing side is flagged and the status shows `White lost on time. Watch stopped.` or `Black lost on time. Watch stopped.`. When an engine's move ends the game, the status reports `Watch finished: <Result>.` The match status line appears in the footer; when a game finishes, the board and player bars retain the result and final evaluation, and you can inspect the notation, flip the board, save the PGN, or click **Engine Match** again to set up another match.

## Opening files and built-in catalog

- **ECO catalog:** comes bundled with the app (no file needed); choose **Named opening (ECO)** and filter by opening name or ECO code. Entries use UCI move lists and are applied through `fastchess --gui` without affecting a running tournament.
- **EPD book:** one position per line, at least four fields; the first field is the placement, the second is `w` or `b`, then castling and en-passant fields; optional halfmove/fullmove numbers are used if present. Lines beginning `#` or `;` and blank lines are ignored. Labels come from an `id "..."` or `c0 "..."` opcode when present.
- **PGN book:** a PGN file with one or more games; each game becomes an entry labeled from its headers (`ECO`/`Opening`/`Variation`, or `Event`, or `White vs Black`). A line-only PGN with no game headers is also accepted, one opening line per entry.
- Filtering is case-insensitive substring/all-terms matching against the entry label. **Random** respects the current filter; clear the filter to randomize across the entire book (if the filter matches nothing, **Random** picks from all entries).

## Example quick test

1. Add Lc0 and Stockfish in **Engines…** and run **Discover & Test** on each.
2. On the Main Board click **Engine Match**.
3. Set White to Lc0 and Black to Stockfish (or use **⇄**), keep **TC** and enter `10+0.1`.
4. Choose **Opening** → **Named opening (ECO)**, type `Sicilian` in the filter, select an entry, and click **Start match**.
5. Watch the live board. Use **Pause** to inspect a position/scrub history, **Resume** to continue, **Move now** to force an early move, or **Stop Match** to end the test.
6. Click **Save PGN** if you want to keep the game in your Documents folder.
