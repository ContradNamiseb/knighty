# Interface, Layout, Themes, and Shortcuts

Knighty uses an Arena-style workspace: a Main Board with player bars and analysis dock, plus separate **Engines…** and **Tournament** pages. All three pages are kept alive by the shell so navigation is fast; each page resets its transient form/tournament state when you enter it. There is no menu bar or settings page — all actions are on the toolbars, page headers, and dialogs.

## Window and navigation

- **Window title:** `Knighty` (with the application icon in the title bar and taskbar). The title bar uses the selected theme's background and text colors and updates when you switch themes.
- **Window sizing:** opens centered on the primary display at about 92% of the logical desktop size, clamped to a default width of 900–1500 and height of 560–940 DIP. The minimum window size is **900 × 540** logical DIP. Pane sizes scale proportionally as the window resizes.
- **Navigation:** buttons in the Main Board toolbar:
  - **Engines…** opens the Engine Manager; **← Back** returns to the Main Board.
  - **Tournament** opens the Tournament Manager; **← Back** returns to the Main Board.
  - **Open in Analysis** on the Tournament page returns to the Main Board with the watched game loaded (confirming first if a tournament is still running).
- Window size/position, chosen theme, and sound state are not persisted across launches; splitter layout is persisted (see below).

![Knighty Main Board layout](images/main-board-analysis.png)

*The Main Board layout: primary toolbar and engine bar across the top, eval bar and player bars beside the board, right dock with analysis/game tools, and the status bar at the bottom.*

## Resizable splitters and layout persistence

Every adjustable pane boundary uses the same 10 px splitter strip with a subtle center line and grip pill. Hover highlights the splitter with the active theme accent and changes the mouse cursor. Use the mouse handles to drag; **double-click** a splitter handle to reset that pane to its default size. On Windows a double-click is detected as a second left press within 380 ms and 6 px.

| Page | Splitter | What it resizes | Default |
|---|---|---|---|
| Main Board | Vertical splitter between board column and right dock | Right dock width (minimum 260; board keeps at least 260 plus 60 reserved) | Right dock ratio `0.30` |
| Main Board | Horizontal splitter above the Console dock (visible when Console is open) | Console dock height (80–360, leaving at least 320 for content) | `150` |
| Tournament Manager | Vertical splitter between live watch card and right control card | Right control card width (min 268; watch side min 380 plus 10 reserved) | Control ratio `0.34` |
| Tournament Manager | Vertical splitter inside watch card between board and notation card | Watch notation card width (min 145; board side min 210 plus 60 reserved) | Notation ratio `0.26` |
| Tournament Manager | Horizontal splitter above the watch eval graph | Watch graph height (44–220, leaving at least 240 for the watch card) | `68` |
| Engine Manager | Horizontal splitter between form and saved engines list | Editor form height (min 160; list side min 110 plus 10 reserved) | Form ratio `0.62` |

Dragging updates the pane live without continuous disk writes; the new ratio/height is saved when the drag completes (and on double-click reset). Tracking is window-relative so dragging remains smooth while adjacent Grid tracks resize.

![The Console dock open on the Main Board](images/console-dock.png)

*Toggling **Console** opens the raw traffic dock; its horizontal splitter controls the console height above the status bar.*

### Layout storage and reset

Splitter settings are stored in:

```text
%APPDATA%\Knighty\layout.json
```

Keys and defaults:

```json
{
  "MainRightDockRatio": 0.3,
  "MainConsoleHeight": 150,
  "TournamentControlRatio": 0.34,
  "TournamentWatchNotationRatio": 0.26,
  "TournamentEvalGraphHeight": 68,
  "EnginesFormRatio": 0.62
}
```

- Ratios are clamped to `0.12..0.78`, console height to `80..360`, and graph height to `44..220` on load and save. Missing, corrupt, or invalid JSON falls back to defaults; unknown keys are ignored. Layout is loaded at app startup.
- **Reset one pane:** double-click that splitter handle.
- **Reset all panes:** close the app, delete or rename `%APPDATA%\Knighty\layout.json`, then relaunch. There is no global "Reset layout" button/menu. Deleting the file while the app is running may let the next drag completion recreate it from in-memory values, so close first.
- Very narrow windows use proportional fallback sizing instead of overflowing; pane minimum sizes are relaxed proportionally when the available space is smaller than the sum of minimums.

## Themes

Pick a theme from the **Theme** picker in the Main Board's top primary bar. The theme applies immediately across the Main Board, Tournament Manager, Engine Manager, dialogs, and overlays. The default on every launch is **Neon Lime**. Theme choice is not persisted.

| Theme | Look | Background | Accent | Board light / dark |
|---|---|---|---|---|
| **Copper Steel** | Dark | `#0a1420` | `#c08050` | `#d8cfc0` / `#4a5a6a` |
| **Glacier** | Light | `#bcdde5` | `#1f5f73` | `#e6f2f5` / `#7098a5` |
| **Gold Charcoal** | Dark | `#202020` | `#e0c090` | `#d0c0a0` / `#5a4a30` |
| **Green Gold** | Dark | `#101a14` | `#d0b090` | `#d0b090` / `#204030` |
| **Light Cream** | Light | `#ead8c5` | `#6a3018` | `#ead8c5` / `#7a543d` |
| **Neon Lime** (default) | Dark | `#060612` | `#a0f070` | `#dfe8cf` / `#2e4a2e` |
| **Rust** | Dark | `#9e4932` | `#ffd8bd` | `#f2e2d8` / `#783421` |
| **Ultraviolet** | Dark | `#0a0a0a` | `#9060d0` | `#cfc8e0` / `#3a3450` |

The picker lists the eight bundled themes from embedded JSON files in `src/Knighty.Core/Themes/themes/`. There are no theme shortcuts and no separate theme controls on the Engines or Tournament pages (they follow the shared selected theme).

## Sound

- The Main Board button toggles **Sound: On** / **Sound: Off** and shows status `Sounds on.` / `Sounds muted.`. Sound is on at launch; muting suppresses playback entirely, and the button state is not persisted across restarts.
- Four short generated tones play in the Main Board when a move is applied (exactly one priority choice per move):
  - **game end** (`end.wav`) if the move ends the game,
  - **check** (`check.wav`) if the move gives check,
  - **capture** (`capture.wav`) if the piece count decreased,
  - **move** (`move.wav`) otherwise.
- Loading a game, setting FEN/PGN, scrubbing history, board setup, and Tournament Manager watch updates do not play sounds.

## Keyboard shortcuts

Custom keyboard shortcuts are registered on the Main Board only (Windows). They are **ignored while focus is inside a text box or picker** (`TextBox`, `PasswordBox`, `AutoSuggestBox`, or `ComboBox` — corresponding to MAUI Entries, password entries, and Pickers), so typing `f`, arrows, `Home`, or `End` in an Entry edits the text instead of moving the board.

| Key | Action | Notes |
|---|---|---|
| `F` | Flip board | Flips board orientation, eval bar, player bars, and clocks. |
| `←` | Previous ply | Scrubs one ply earlier (clamped at 0). Also restarts analysis on the newly viewed ply if analysis is active. |
| `→` | Next ply | Scrubs one ply later (clamped at the live position). |
| `Home` | Start position | Scrubs to ply 0. |
| `End` | Live / latest | Scrubs to the latest move. |
| `Esc` | Cancel/close | In priority order: closes the Engine Match dialog, Board Setup editor, or PGN picker; otherwise cancels an armed premove. `Esc` does nothing if focus is inside a guarded text Entry/Picker; it does not close the Full compliance overlay on the Engine Manager page — use its **Close** button. |
| `Enter` | Apply entry | In the FEN entry (`Paste a FEN to load a position…`) applies the same action as **Set FEN**. In a custom TC entry, validates/applies the custom time control. Enter has no custom handler in the Engine Match limit entry. |

- `F`, `←`, `→`, `Home`, and `End` are **not disabled while a dialog overlay is open** unless focus is in a guarded Entry/Picker; they can still act on the Main Board behind an overlay. Click **Cancel**/outside controls or use `Esc` to close overlays.
- `Tournament Manager` and `Engine Manager` have no custom keyboard shortcuts. Native Enter/Space activation on focused buttons and native dialog behavior are provided by the UI framework.
- There are no custom shortcuts for New Game, Analyze, Engine Match, Console, Sound, Theme, Takeback, or Resign, and no mouse-wheel or hover scrubbing.

## Mouse and board interactions

### Main Board gestures

| Gesture | Result |
|---|---|
| **Left click own piece** | Selects it and shows legal-move dots/capture rings. Clicking another own piece reselects when legal; clicking the same square deselects. |
| **Left click destination** | Plays the move if legal. Clicking a non-legal square deselects; dropping a dragged piece on an illegal destination reports `Illegal move: <from><to>`. |
| **Left drag piece** | Lift after moving more than 6 px; shows lifted piece with shadow, hover legal-target highlight, and commits on release over a legal target. Release on origin/same square behaves as a click. |
| **Promotion** | A pawn promotion move opens an action sheet: **Promote to** → **Cancel**, **Queen**, **Rook**, **Bishop**, **Knight**. Pre-moves auto-promote to queen when executed. |
| **Left click anywhere on board** | Clears all user annotations first (before moving/selecting). |
| **Premove click** | While the engine is thinking on your opponent's turn (not while viewing history/game over/watch), click your piece then destination (or drag your piece to destination) to queue a premove. Status: `Premove queued: <from><to> (right-click or Esc to cancel).` The premove is executed automatically after the engine reply when legal. |
| **Right click on board** | Cancels an already queued premove (and suppresses square annotation for that click). Otherwise toggles a square highlight. With no queued premove, right-clicking a square toggles a highlight. |
| **Right drag** | Shows a live arrow preview; releasing over another square toggles a user arrow between the two squares. Knight moves draw an L-shaped arrow. Right-dragging back to the same square toggles a square highlight instead. |
| **Right click while armed premove selection only** | Does not cancel the armed origin selection (right-click cancel applies once a premove is queued); use `Esc` or click the origin again. |
| **Click notation move button** | Scrubs Main Board to that ply. |
| **Click eval graph** | Scrubs to the nearest ply across the whole game (also restarts analysis if active). |
| **Click `Live` / scrub buttons (`\|◀` `◀` `▶` `▶\|`)** | Jump to first/previous/next/last/live position; ignored when no board state exists. |

While viewing history (`GameLabel` shows `History X/N`), board moves are blocked with the status message `Viewing history — press Live to move.`. Clicking **Live** (or clicking the right edge of the eval graph in Tournament watch) returns to the live position.

### Annotation colors and toggling

Right-drag arrows and right-click square highlights use these modifier colors (Shift has priority over Alt, which has priority over Ctrl):

| Modifier held | Right-drag arrow | Right-click square |
|---|---|---|
| None | Orange | Red |
| `Ctrl` | Red | Orange |
| `Shift` | Green | Green |
| `Alt` | Blue | Blue |

- Toggling the same arrow/square with the same color removes it; using another color recolors the existing annotation.
- Annotations are session-only (not saved to `engines.json`/`layout.json`), remain visible while viewing history or analyzing, and are cleared by the next left press on the board or by operations that replace the position (PGN import, Set FEN, Board Setup apply, loading an opening, starting an Engine Match). They are not cleared by **New Game** or **Takeback**.
- The board is not interactive for play/selection while an Engine Match or Watch is running (the watch board on Tournament Manager is view-only); you can switch games, scrub, and click its eval graph.

### Board Setup editor gestures

Open **Board setup** on the Main Board right dock. The overlay title is **Board Setup**, with the hint `Left-click/drag to place · Right-click to erase`.

- Pick a piece brush from the **Piece brush** palette (white and black piece buttons) or click **Eraser**.
- **Left-click** a square to place the active brush; clicking the same piece already there toggles it off.
- **Left-drag** paints the active brush continuously across squares (without re-toggling previously painted squares).
- **Right-click or right-drag** erases (draws no piece).
- **Start pos** resets to the standard initial position; **Clear** empties the board.
- Set **Side to move** (`White`/`Black`) and **Castling rights** checkboxes `K Q k q`; the overlay shows a live FEN preview and basic validation errors (exactly one king per side, no pawns on rank 1/8).
- **Cancel** closes without applying; **Apply position** sends the position through `fastchess --gui`, stops active play/watch, resets clocks and annotations, resyncs analysis for the new position, and reports `Position applied from Board Setup.` (or game-over status if the position is terminal). The overlay performs basic validation before sending (exactly one king per side, no pawns on rank 1/8); if `fastchess` rejects the FEN, the overlay shows `Position rejected: <reason>`.

### Quick Engine Match and dialogs

- In the Engine Match dialog, **⇄** swaps White and Black; pickers and mode changes update fields immediately. **Load opening only** appears for opening-browser modes and loads the highlighted opening on the Main Board without starting engines.
- The PGN multi-game picker lists each game as `#N` plus optional Event, optional `Round <round>`, `<White> vs <Black>`, and `<Result>`, separated by `·`; click one to import it, or **Cancel** to close (`PGN selection cancelled.`).
- Native Windows file pickers are used for engine executable, working directory, opening books, PGN open, tournament PGN output, config save/resume paths, and option Browse buttons. (The Main Board **Save PGN** auto-saves under Documents without a picker.)

## Visible navigation and controls reference

Quick reference for where things live:

- **Main Board toolbar:** `New Game`, `Analyze` / `Stop analysis`, `Engine Match` / `Stop Match`, `Tournament`, `Engines…`, `Flip`, `Console` / `Hide console`, `Sound: On` / `Sound: Off`, `Theme` picker; right-side `TC` picker (+ `Custom…` entry) and `Play as` picker (`White`, `Black`, `Random`).
- **Main Board engine bar:** `Engine` picker, `MultiPV` picker (`1`–`4`), `Auto reply` switch, `Ponder` switch, `Engine move`, `Move now`, `Opponent` picker, `Watch` / `Pause` / `Resume`, `Arrows` switch.
- **Main Board right dock:** engine eval card + analysis lines, `Game`/`History` header with `Live`, `|◀`, `◀`, `▶`, `▶|`, opening label, move-quality report, eval graph, notation, `Takeback`, `Resign`, `Open PGN`, `Save PGN`, `Copy FEN`, `Set FEN`, `Board setup`, FEN entry.
- **Engine Manager:** `← Back`, `Engine Manager`, editor fields (`Name`, `Executable`, `Arguments`, `Work dir`, `Options` / `Filter UCI options…`), `Save engine`, `Discover & Test`, `Full compliance`, `Delete selected`, `Reset defaults`, compliance overlay `Close`.
- **Tournament Manager:** `← Back`, `Tournament Manager`, `Open in Analysis`, `Flip` (watch board), live watch card with eval bar/player bars/notation, `Engines (select 2 or more)`, `Type`, `Rounds`, `Games`, `Limit` mode + value, `Opening book`, `PGN output`, `Save config`, `Resume config`, adjudication/SPRT inputs, `Start tournament` / `Stop / Abort`, `Standings` / `Crosstable` toggle, `Games (click to watch live)` list.

See [Engines](engines.md), [Tournaments](tournaments.md), [Quick Engine Match](quick-engine-match.md), and [Playing and Analysis](playing-and-analysis.md) for the behavior behind each control.
