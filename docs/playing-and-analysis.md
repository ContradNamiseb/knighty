# Playing and Analysis on the Main Board

The Main Board is where you play human-vs-engine games, run Engine vs Engine matches/watch, analyze with MultiPV, inspect games move by move, and annotate the board. Everything is rendered around the shared `fastchess --gui` session; see [Troubleshooting](troubleshooting.md) for the integration details.

## Board layout at a glance

- **Top primary bar:** `New Game`, `Analyze` / `Stop analysis`, `Engine Match` / `Stop Match`, `Tournament`, `Engines…`, `Flip`, `Console` / `Hide console`, `Sound: On` / `Sound: Off`, **Theme** picker; right side has **TC** picker with optional custom entry and **Play as** picker.
- **Engine bar:** **Engine** picker, **MultiPV** picker (`1`–`4`), **Auto reply** switch, **Ponder** switch, `Engine move`, `Move now`, **Opponent** picker, `Watch` / `Pause` / `Resume`, **Arrows** switch (on by default).
- **Workspace:** vertical eval bar (`EvalBarView`), board with top/bottom player bars (Black top, White bottom by default; flipped swaps them), and the right dock.
- **Right dock:** eval card (large eval number, engine info line, scrollable analysis lines when present), `Game` / `History` header with `Live` and scrub buttons, opening badge, game report line, interactive eval graph, 2-column SAN notation, action buttons (`Takeback`, `Resign`, `Open PGN`, `Save PGN`, `Copy FEN`, `Set FEN`, `Board setup`), and the FEN entry.
- **Bottom bar:** left footer status text and right `fastchess --gui` label. The **Console** dock can be toggled above the footer.

Player names default to `Human` for your side and the selected engine name for the opponent; during watch/Engine Match, the selected **Engine** and **Opponent** names are shown for White and Black. Board orientation never changes automatically on a move - only via **Flip** or the `F` key.

![Knighty Main Board with live MultiPV analysis, PV arrows, ECO badge, eval graph, and notation](images/main-board-analysis.png)

*The Main Board during live MultiPV analysis: primary toolbar and engine bar at the top, eval bar and player bars around the board, and the right dock with evaluation lines, ECO badge, eval graph, notation, and action buttons.*

## Starting and playing a game

### New Game, Play as, and TC

- **New Game** immediately resets to the standard start position (no confirmation), stops active play/watch, clears the multi-PV analysis UI, resets clocks, clears any local game-over, and sends a new game to a loaded play engine; existing board annotations are not cleared. If analysis was active it is resynced for the new position. If **Play as** is `Random`, the human side is rolled again and the status reports it (e.g. `New game — Play as Random → White.`). With **Auto reply** on and the human playing Black, New Game also asks the engine to play White's first move.
- **Play as** (`White` default, `Black`, `Random`) sets which side you control. When you choose `Random`, the side is rolled immediately; selecting non-Random immediately triggers an engine move if it is now the engine's turn and Auto reply is on. Choosing a TC preset (or toggling Auto reply on) similarly triggers an engine move when it is the engine's turn and Auto reply is on.
- **TC** presets: `5:00+0` (default; 5 minutes, no increment), `3:00+2`, `1:00+0`, `10:00+0`, `0:30+1`, `10+0.1`, `movetime=1000` (1000 ms per move), `nodes=400`, `nodes=1000`, `nodes=10000`, plus **Custom…**. Choosing **Custom…** shows a text entry (placeholder `3+2`).
- Custom TC syntax:
  - `movetime=<positive integer milliseconds>` — fixed time per move in milliseconds.
  - `nodes=<positive node count>` — fixed nodes per move; `k`/`m` shorthand and commas are accepted via the same node parser as tournaments.
  - Clock TC: `base+increment` (at most one `+`; base > 0, increment ≥ 0). Each part can be seconds (`3`, `0.1`, `3s`), minutes (`5m`), or `m:ss` (`5:00`, `0:30`, `1:30.5`, seconds < 60). Bare numbers are seconds, so `3+2` is 3 s + 2 s, while `5:00+0` is 5 minutes.
  - Invalid custom entries show `Invalid time control '<text>' (use 3+2, 0:30+1, movetime=1000, nodes=400).` and keep the previous valid setting.
- Clock TC displays countdown clocks for both sides: `m:ss`, switching to `m:ss.t` under 20 seconds. An active clock has an accent-colored border; the flagged clock turns red. A side reaching 0 ms loses on time (`White lost on time.` / `Black lost on time.`), the engine search is stopped, and the board locks for the rest of that game. When TC is a fixed `movetime` or `nodes` limit, both clock cards show that limit label instead of a countdown. Clocks start after the first move and pause while the Main Board is hidden or while infinite analysis is active.
- **Takeback** removes two plies (or one if there is only one move), or reports `Nothing to take back.` It stops active play/watch, restores the remaining position through `fastchess --gui`, clears a local game-over, resets clocks for the TC if either clock was at/below zero, and updates status `Took back N plies.` It applies immediately without a confirmation dialog and does not clear board annotations.
- **Resign** immediately records a local resignation for your side without a confirmation dialog (`You resigned.`), stops clocks/engine search/watch, and shows `Game over: 1-0 (resigned)` or `Game over: 0-1 (resigned)` in the Game header.
- **Engine move** asks the selected engine to play for the side to move (works regardless of Play as). If the engine is not loaded yet it loads it first while pausing the clock so cold-engine startup latency cannot flag the engine. While searching, status is `Engine thinking…`; when it returns, the move is applied and status shows `Engine played <uci>.` (or game-over status). **Move now** asks a thinking engine to stop searching and play its best move so far; if no engine is thinking, status reports `Engine is not thinking.`
- **Auto reply** (switch, default off): when on, the engine automatically moves after your move whenever it is the engine's side to move. Toggling it shows `Auto engine reply is on.` / `Auto engine reply is off.`. With Auto reply off, use **Engine move** (or **Move now** while it is thinking) to make the engine move.
- **Ponder** (switch, default off): when both **Ponder** and **Auto reply** are on, after the engine moves it may start pondering the predicted human reply (`bestmove` ponder move) in the background. If you play the predicted move, the GUI sends `ponderhit` and the engine keeps thinking (`Ponder hit — engine thinking…`); if you play something else, pondering stops before your move is applied. Turning Auto reply or Ponder off stops any ponder search. **Move now** only affects a normal thinking search, not a ponder search.

### Human moves and legality

- Click a piece to select it (legal-move dots/capture rings appear), then click the destination; click the same piece again to deselect; clicking another legal source reselects it. You can also drag a piece: after moving more than 6 px the piece lifts with a shadow, the hovered legal target is highlighted, and releasing over a legal square plays it.
- If a move is illegal, dropping a dragged piece on that destination shows status `Illegal move: <from><to>` and clears selection; clicking a non-legal square with a piece selected simply deselects it.
- Pawn promotion opens an action sheet titled **Promote to** with **Queen**, **Rook**, **Bishop**, **Knight**, and **Cancel**. Canceling returns the piece without moving.
- Input is blocked when you are viewing history (`Viewing history — press Live to move.`), when the game is over (`Game over (...) — start a new game.`), or while an Engine Match/Watch is running (`Engine watch is running — stop the watch to play.`). Attempting to move while the engine is thinking also reports `Engine is thinking…`.
- **Flip** (or `F`) flips the board, eval bar, player bars, and clocks together.

### Premoves

- Premoves are available while the engine is thinking (your opponent's turn) and you are not viewing history, not in a finished game, and not watching an engine match.
- Click your piece and destination, or drag your piece to a destination while the engine thinks, to queue a premove. The origin and target are highlighted blue, and status shows `Premove queued: <from><to> (right-click or Esc to cancel).`
- If the engine's reply makes the premove illegal, the queued move is discarded.
- If the premove is legal after the engine's move, it is played automatically when the engine finishes; promotions are automatically queued as queen.
- Cancel a queued premove with a right-click on the board or with `Esc` (when no overlay is open and focus is not inside a text box/picker). Right-clicking also does not toggle a square highlight when used to cancel.
- Clicking another of your pieces while arming a premove updates the source; clicking the same square clears the armed selection.

## Infinite MultiPV analysis

- Click **Analyze** to turn analysis on. The button changes to **Stop analysis** and highlights with the accent color. Click it again to stop; status shows `Analysis stopped.` and the multi-PV analysis lines and PV arrows are cleared (late engine info from the stopped search is ignored).
- The selected engine (from the **Engine** picker) is loaded under the `analysis` engine id if needed, and searches the **currently viewed ply** with `go infinite` and MultiPV set by the **MultiPV** picker (`1`, `2`, `3`, or `4`, default `1`).
- **Non-destructive history analysis:** you can scrub to an earlier move and click **Analyze**. The engine receives the position at that ply (`ply=<viewed ply>`), not a truncated game, so the full game history stays available; the status shows `Analyzing ply <ply>/<total> (MultiPV <n>) — full game preserved.` (or `Analyzing with MultiPV <n>…` at the live position). Scrubbing while analysis is active automatically stops and restarts analysis at the newly viewed ply. Changing **MultiPV** while analyzing restarts with the new value.
- If the viewed position is a finished game-over position at the live end, analysis refuses with `Position is game over (<result>) — scrub back to analyze an earlier move.`; scrub to an earlier ply first.
- While analysis is active the local game clock pauses, so a long analysis session cannot flag your game on time.
- Analysis output (resizable card via the horizontal splitter right below it; height saved across sessions):
  - In **Analyze** mode, `AnalysisLabel` (scrollable, bold Consolas 13) shows one line per MultiPV index in the form `1. +0.42  e4 e5 Nf3 ...` (score + evaluated moves in SAN when available, ordered by MultiPV index, with depth/WDL/NPS/EPS/moves-left kept on the player bars).
  - In **Engine Match / Play** mode, the large `EvalLabel` shows the latest evaluation (`+0.42`, `-0.35`, `#3`, `#-2`) and the scrollable card below it shows only the evaluated PV moves in bold text (while depth, WDL, NPS, EPS, and moves-left stay on the player bars).
  - `EvalBarView` fills vertically for the White-POV evaluation (mate ±1, cp mapped through a logistic curve); the white share grows from the bottom by default and inverts when the board is flipped. Numeric readouts on the bar show each side's perspective.
  - Primary and secondary PV arrows are drawn on the board when **Arrows** is on. Arrows belong to the ply whose analysis produced them; after you scrub to another ply they clear until the restarted analysis reports for that ply. Use the **Arrows** switch to show/hide PV arrows (status `PV arrows on.` / `PV arrows off.`).
- Updates from the engine are coalesced to roughly a couple of UI refreshes per second for memory/responsiveness reasons; the latest info per `(engine, MultiPV)` is shown.
- Starting an Engine Match, changing engines, or loading a new position stops/restarts analysis as appropriate; if analysis is on when you load a new position/PGN/FEN, the analysis engine is reset for the new position.

## History scrubbing

- Use the header buttons **Live**, **|◀** (first), **◀** (previous), **▶** (next), **▶|** (last/live), the keyboard `Home`/`End`/`Left`/`Right` (Windows), click any SAN move cell in the notation, or click anywhere along the eval-over-plies graph to scrub.
- While scrubbed, the Game header shows `History <ply>/<total>`; status shows `Viewing ply <ply> of <total> — return to live to move.` The board, captured pieces/material bars, eval bar, opening badge, eval graph marker, and notation highlight update to that ply. Human move input is disabled until you return to **Live**.
- The notation pane renders at most 64 move-pair rows in a window around the active/review ply (the tail when live). Older moves remain reachable through the eval graph, keyboard, and scrub buttons. In the live position it auto-scrolls to the latest move; when scrubbing it scrolls the active cell into view.
- The eval graph plots White-POV evaluations per ply. Normalized values clamp to `[-1, +1]` (600 cp = 1.0; mates pin to ±1; missing evals carry the previous value). Move-quality markers appear as colored dots on the curve; clicking the graph picks the nearest ply. With too little eval data it shows `No eval data yet`.

## Move-quality markers and game report

Move quality is computed from the per-ply White-POV evaluation series using the standard logistic win-probability model and the mover's win-probability loss:

| Classification | Win-probability loss | Glyph | Graph dot color |
|---|---|---|---|
| **Blunder** | ≥ 20 percentage points | `??` | Red `#ef4444` |
| **Mistake** | ≥ 10 percentage points | `?` | Orange `#f97316` |
| **Inaccuracy** | ≥ 5 percentage points | `?!` | Yellow `#eab308` |
| Normal | < 5 | (none) | Accent curve |

- A missing evaluation breaks the comparison: that ply is Normal and the next evaluated ply has no prior value to compare against, so classification resumes on the following evaluated ply.
- The right dock's report line appears once at least one ply has an evaluation:

```text
W: 0?? 1? 2?!  ·  B: 1?? 0? 1?!
```

  showing White and Black blunder/mistake/inaccuracy counts.
- Move-quality glyphs are shown beside the eval graph's current marker tooltip; they are not appended to SAN notation cells.

## Player-bar live telemetry

Both player bars include a compact telemetry string for the engine/player on that bar, for example:

```text
+0.42 · depth 14/28 · WDL 542/410/48 · 14.2k nps · 9.8k eps · M 38
```

The parts appear in this order and only when available:

1. **Eval** (White POV; `+0.42`, `-0.05`, `#M3`, `-M2`).
2. **Depth** (`depth 14` or `depth 14/28` with selective depth).
3. **WDL** (`WDL win/draw/loss`, only when all three are reported; UCI engines report these as permille integers, e.g. `542/410/48`).
4. **NPS** (`nps`, formatted as plain, `0.0k`, `0.00M`, or `0.00G`).
5. **EPS** (`eps`, same formatting).
6. **MovesLeft** (`M 38`, when `movesleft >= 0`).

If none of those parts exist but nodes are reported, the bar falls back to `N nodes`. Engine scores and WDL values arrive in White POV; the bars show each side's engine telemetry, while the eval bar/graph remain White POV. Some engines do not report all fields (or need `UCI_ShowWDL` / `UCI_ShowEPS` / `UCI_ShowMovesLeft`, which FastChess enables automatically when advertised — see [Engines](engines.md#automatic-telemetry-options)).

## Board annotations

You can draw arrows and highlight squares directly on the board. Annotations are a session-only drawing layer (they are not saved to disk) and stay visible across history scrubbing and analysis.

| Gesture / modifier | Arrow (right-drag) | Square highlight (right-click) |
|---|---|---|
| No modifier | Orange | Red |
| `Ctrl` | Red | Orange |
| `Shift` | Green | Green |
| `Alt` | Blue | Blue |

- Right-drag from one square to another to add an arrow; a live preview follows the pointer while dragging. Knight moves are automatically drawn as L-shaped arrows.
- Right-click a square to toggle a translucent square highlight. (On Windows, hold the modifier while clicking/dragging; modifier colors are Windows-only, other platforms use default Orange arrows / Red highlights.)
- Clicking an existing arrow or square again toggles it off; using a different color on the same arrow/square recolors it.
- **Left-click anywhere on the board clears all annotations** before selecting/moving. Annotations are also cleared when replacing the position (Open PGN, Set FEN, Board setup Apply, loading an opening, starting an Engine Match) and do not survive restarting the app. They are not cleared by **New Game** or **Takeback**.
- Right-click on the board during engine thinking also cancels a queued premove (when one is queued); that press does not highlight the square.

![Knighty board with colored user arrows and square highlights](images/board-annotations.png)

*Board annotations: orange (default) arrow `d4`→`f5`, green (`Shift`) arrow `f1`→`c4`, red (default) highlight on `e5`, and blue (`Alt`) highlight on `b5`. Left-click anywhere on the board clears them.*

## Board setup editor

Click **Board setup** in the right dock to open the **Board Setup** overlay. It starts from the current board position (or start position if empty).

![Knighty Board Setup overlay with piece palette, FEN preview, side to move, and castling rights](images/board-setup.png)

*The **Board Setup** overlay: choose a piece brush or **Eraser**, set **Side to move** and **Castling rights**, check the live FEN preview, then **Apply position**.*

- **Piece brush** palette: six white-piece buttons and six black-piece buttons; click a piece to choose the active brush, or click **Eraser**. The default brush is a white pawn. Active brush is highlighted.
- **Left-click** places the active brush; clicking a square that already holds the active piece removes it. **Left-drag** paints the active brush across squares continuously.
- **Right-click / right-drag** erases pieces.
- **Start pos** resets to the normal initial layout with White to move and all castling rights; **Clear** empties the board, sets White to move, and turns castling rights off. **Side to move** picker selects `White` or `Black`. **Castling rights** checkboxes `K Q k q` control castling availability.
- The FEN preview updates live. Validation reports an error if there is not exactly one White king, not exactly one Black king, or a pawn is on rank 1 or rank 8.
- Castling rights are only emitted into the FEN when the relevant king and rook are physically on their home squares; the FEN always ends with `- 0 1` (en passant and move counters are not editable here).
- **Cancel** discards changes; **Apply position** validates again and sends the position to `fastchess --gui`, stopping active play/watch, resetting clocks and annotations, and resyncing analysis for the new position. It reports `Position applied from Board Setup.` (or a game-over status if the position is terminal). If the daemon rejects the FEN, the overlay shows `Position rejected: <reason>`.

## FEN, PGN, and ECO opening badge

### Copy FEN and Set FEN

- **Copy FEN** copies the backend's current position FEN (`vm.CurrentFen`, the last live board state received from `fastchess --gui`) to the clipboard and reports `FEN copied.` (or `No FEN yet.` if empty). While viewing history, this is still the live state's FEN, not the viewed ply.
- Type/paste into the **Set FEN** entry (`Paste a FEN to load a position…`) and press **Set FEN** or `Enter`. The input is normalized before sending: newlines become spaces and the text is trimmed; matching outer `"..."` or `'...'` quotes are removed; a leading `position fen ` or `fen ` prefix (case-insensitive) is stripped. The `fastchess --gui` backend then canonicalizes the position to a standard six-field FEN, ignoring extra whitespace and any trailing EPD opcodes, so pasting an EPD/FEN line is accepted as long as the placement, side to move, castling, and en-passant fields are valid.
- Applying a FEN stops active play/watch, loads the position through `fastchess --gui`, resets clocks/annotations, resyncs analysis for the new position, and reports `Position set from FEN.` If the FEN is a terminal position it reports `Game over: <result> (<termination>)` instead. Invalid FENs show `FEN rejected: <reason>`.

### Open PGN and Save PGN

- **Open PGN** opens a file picker titled `Open PGN`, reads the PGN, and splits it with `PgnSplitter`:
  - If more than one game is found, a picker overlay appears titled `Open PGN: <filename> — choose a game (<N> found)`. Each row is a button showing `#<index>`, the optional Event, optional `Round <round>`, `<White> vs <Black>`, and `<Result>`, separated by `·`. Click one to import it (`Loaded PGN: game #N (White vs Black)`), or click **Cancel** (`PGN selection cancelled.`).
  - If the file has one game (or no split games), the whole file is imported directly and reports `Loaded PGN: <filename>`.
- Importing a PGN stops active play/watch, resets clocks/annotations, imports through `fastchess --gui`, resyncs analysis for the new position, and shows `PGN import failed: <reason>` on error. Imported PGN games use the generic Human/engine names unless names came from a tournament handoff.
- **Save PGN** exports the current game through `fastchess --gui` and writes it automatically to `<Documents>\knighty-<yyyyMMdd-HHmmss>.pgn`, reporting `Saved PGN: <path>` (`PGN save failed: <reason>` if it fails).

### ECO opening badge

- A small accent-colored opening line appears under the Game header whenever the current moves (from the standard start position) match an opening in the built-in ECO catalog. Labels look like `B90 · Sicilian: Najdorf Variation`, reflecting the longest matched move prefix.
- The badge updates as you scrub history (it reflects the opening matched up to the viewed ply) and is hidden when no ECO opening matches or the start position is non-standard. File-book entries loaded from an Engine Match (a FEN or PGN opening) show the book entry's label when no ECO move-history match overrides it.

## Console dock

Click **Console** in the primary toolbar to open the raw console dock at the bottom (hidden by default); the button label changes to **Hide console**. Drag the splitter above it to resize (default 150 px, clamped 80-360 px), or double-click the splitter to reset its height.

![Knighty Console dock showing raw fastchess --gui NDJSON traffic](images/console-dock.png)

*The Console dock: toggle it with **Console** / **Hide console** to inspect requests (`>>`), replies/events (`<<`), and stderr (`[stderr]`) lines while playing or diagnosing an engine.*

- Lines sent to `fastchess --gui` are shown with `>> ` followed by the JSON request.
- Lines received are shown with `<< ` followed by the raw NDJSON event/reply.
- Engine stderr is shown with `[stderr] `.
- The console keeps the latest 24,000 characters and up to 500 pending lines; when hidden, lines are queued and flushed when you open it. Use it to diagnose engine load/compliance errors, protocol latency, or unexpected engine output.

## Related guides

- Set up engines and options: [Engines](engines.md)
- Run quick engine-vs-engine matches and opening books: [Quick Engine Match](quick-engine-match.md)
- Run tournaments and analyze tournament games: [Tournaments](tournaments.md)
- Splitters, themes, sound, and full shortcut reference: [Interface and Shortcuts](interface-and-shortcuts.md)
