# Adding a theme from a photo

Themes are JSON files in `themes/`. The app loads every `*.json` at startup,
so adding a theme is adding a file — no code changes, no rebuild of the manager.

## Steps

1. Open the photo. Pick:
   - **background**: the darkest large area (chrome).
   - **accent**: the most saturated glow colour (actions, eval marker, highlight).
   - **lightSquare / darkSquare**: two board tones that flatter the pieces —
     sample the photo if it has them, otherwise pair a pale tint of the accent
     with a dark shade of the background.
   - **text**: near-white tinted toward the accent; **muted**: the same, dimmed.
2. Copy the nearest existing file in `themes/` and fill every role below.
3. Run the theme tests (`ThemeLoader.LoadAll` must accept the file).
4. Select it in Settings → Theme; it applies live via `ThemeManager.Apply`.

## Roles (all required, `#rrggbb`)

| Role | Used for |
|---|---|
| name, dark | display name; whether chrome is dark |
| background, panel, card | app bg, side panel, clock/score cards |
| text, muted | primary and secondary text |
| accent, accentText | primary buttons, active tab, eval marker, live feed, last-move tint; text drawn on the accent |
| secondary | inactive borders, secondary buttons |
| lightSquare, darkSquare | board squares |
| lastMove | last-move highlight (often the accent at reduced opacity) |
| evalWhite, evalBlack | the two halves of the eval bar |
| border | panel dividers, board frame trim |
| success, warning | live feed ok, adjudication/clock warnings |

## Rules

- `accentText` must contrast on `accent` (dark text on bright accents, light
  text on deep ones). The loader checks format, not contrast — eyeball it in
  the mockup first.
- Board pairs must keep both piece colours readable: test a white piece on
  `lightSquare` and a black piece on `darkSquare` before shipping.
- Remaining photo palettes on file (see `/THEMES.md`): teal/bronze,
  amber/midnight, emerald, wine/ice, pastel pop, sunset, earthy, dark rose.
