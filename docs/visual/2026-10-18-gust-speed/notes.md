# Gusts travel slower in lighter wind; the wind view shows the bend

## What changed

- **Gust travel speed follows the strength.** `WindController.Advance`
  moved the gust noise at a fixed `Speed` (7 m/s) whatever the strength, so
  in light air faint gusts raced across the field. Now the speed is
  `Speed × sqrt(CurrentStrength)`: the bend goes with the drag, about the
  wind speed squared, so the wind speed goes with the square root of the
  bend strength. Strength 0.25 → 3.5 m/s, 1 → 7 m/s, 3 → 12 m/s. The
  breathing lulls slow the gusts too; the offsets are integrated per frame,
  so speed changes never jump, and the CPU field (`WindField`, wind audio)
  uses the same offsets. The honami crest frequency stays fixed (the
  plants' own, `docs/wind-research.md` W2), and so does the wavelength.
  F7 → Wind: "travel speed at strength 1 (m/s)".
- **Wind view (key 2) cycles bend → gust pattern → off.** It showed the
  field normalized by the strength, so it looked the same in any wind. The
  first press now shows the bend the grass feels (the field times
  `wind_strength`: lulls darken, strong wind brightens; strength 1 looks as
  before). The second press shows the old normalized view
  (`wind_view_pattern`), which keeps the pattern and its travel readable in
  light air. `--wind-view=pattern` starts in it. The Esc → Debug checkbox
  turns the bend view on or off.
- Unit test: "Gusts travel at the speed times the square root of the
  strength".

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800. Not a performance
change; run because the terrain shader changed (only in the wind view).

| | grass (ms) | grass compute (ms) | frame with grass (ms) |
|---|---|---|---|
| before (4418aa1, same code for the grass) | 0.680 / 0.680 | 0.073 | 2.118 / 2.117 |
| after | 0.678 / 0.676 | 0.072 / 0.073 | 2.116 / 2.121 |

Within the noise. No shader errors; budget OK.

## Image diff

Default pose, screenshot after 4 s at 60 fps.

- `meadow-before` against `meadow-after`: about half the pixels differ.
  Intended: the breathing makes the strength about 1.03 at that moment, so
  the gusts have travelled about 1.5 % further and the grass is bent a
  little differently everywhere.
- `windview-before` against `windview-after` (bend view): differ for the
  same reason, and by the factor 1.03 in brightness.
- `windpattern-after` (pattern view): mean brightness 0.565 against the
  bend view's 0.568, the strength factor of 1.03. In light wind the bend
  view darkens and the pattern view doesn't; that and how the slower
  gusts look in motion are for judging in the game.
