# Tuft lookup on a 2 x 2 grid

**Change:** blades found their tuft as the nearest jittered centre among the
3 x 3 cells around them (an exact Voronoi lookup, 9 hashes per vertex). The
2 x 2 lookup only checks the cells whose middles are nearest the blade (4
hashes). A centre jittered far into a farther cell is missed, which moves
0.9 % of blades (Monte Carlo), all on tuft borders, to the neighbouring tuft.
It looks the same, so the 3 x 3 lookup was removed afterwards: tufts are on
or off again (`tufts`, `GrassField.Tufts`, key 9 and pause menu → Debug),
and the bench measures them on against off. The comparison below was
measured while all three modes still existed.

## Bench

`dotnet build; godot --path . --fixed-fps 60 --disable-vsync -- --bench=5`,
RX 6800, default settings, two runs. Each lookup is a 5 s step of the same
run.

| frame, GPU median ms | run 1 | run 2 | over no tufts |
|----------------------|-------|-------|---------------|
| tufts off            | 2.666 | 2.664 | -             |
| Voronoi 3 x 3        | 2.754 | 2.758 | +0.087 / +0.094 |
| grid 2 x 2 (in use)  | 2.699 | 2.709 | +0.033 / +0.045 |

Grass with grid: 1.336 / 1.301 ms (Voronoi had 1.371 / 1.372 in
`2026-10-16-tuft-shape-no-fade`). The noise is larger than usual here: the
frame with grass drifted 0.046 ms between the start and end of run 2 (0.012
in run 1). The grid lookup saves about half the tuft cost (~0.05 ms).

## Image diff

`before.png` (Voronoi, the previous commit's `after.png`) / `after.png`
(grid) at the default spawn: 1.9 % of pixels differ by more than 1 %, with a
mean absolute difference of 0.84/255. The differences are scattered single
blades that joined a neighbouring tuft, so they face, lean and are coloured
differently. There is also the HUD line, which now lists "9 tufts". Side by
side, the near field looks the same, with no seams or grid pattern.

## Tuft colour fade removed

The tuft colour still faded over 25 to 40 m (`clump_fade_start` / `clump_fade_end`),
but with the lookup running at every distance that saved nothing. The fade was
also no protection against sparkle: without it, a blade takes the tuft's tint
instead of its own random one, which varies less. Removed with its two
uniforms. Bench (grid): grass 1.331 ms, tufts +0.031 ms over none, Voronoi
+0.088. Against the grid `after.png`, 0.003 % of pixels differ by more than 1 %.

## 3 x 3 lookup removed

Bench with only the 2 x 2 lookup left, two runs: grass 1.304 / 1.306 ms,
tufts 0.023 / 0.021 ms over none. Above the HUD, the screenshot differs from
the grid `after.png` only in the far band (rows 438 to 637, at most 3/255),
which is the colour fade removal. The HUD line now reads "9 tufts on/off".
