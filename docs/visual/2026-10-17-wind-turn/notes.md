# Blades turn into the wind (key 4)

In gusts each blade turns its flat face toward the wind
(`wind_turn`, `wind_twist` in `grass_blade.gdshaderinc`; idea from
GodotGrass, see `docs/todo.md`). The target is the direction of the bend
without the blade's own lean (wind, push, trampling), on the side nearer the
blade's facing. The amount follows the slow gusts
(`wind_twist * smoothstep(0, 0.6, b.sheen)`), not the flutter. Runs once per
blade in the compute pass; `view_thicken`, the normals and the shadows follow
the turned facing. The flower cards don't turn.

On by default with `wind_twist` 0.5, chosen by eye in the game (subtle; in
gusts more blades catch highlights under the sun together). Toggle: key 4,
Esc → Debug, F7 → Wind → Blades. Built off first, so the off path could be
compared with the old code below.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, two runs each.

| | grass (ms) | grass compute (ms) | frame with grass (ms) |
|---|---|---|---|
| before (old code) | 0.678 / 0.680 | 0.072 / 0.072 | 2.115 / 2.116 |
| after, off | 0.678 / 0.677 | 0.072 / 0.072 | 2.115 / 2.116 |
| after, on (the default now) | 0.680 / 0.680 | 0.073 / 0.073 | 2.118 / 2.119 |

Noise about 0.002 ms. Turned on it costs about 0.002 ms; off, nothing.
No shader errors in any run. Budget (0.70 ms): OK. With the default
switched on, a further run gave 0.680 again (one other run, 0.660, drifted
within itself from 2.118 to 2.076 ms and is left out).

## Image diff

- `scene-before.png` (old code) against `scene-after.png` (feature off):
  the hint bar differs (key 4 now reads "wind turn"; it still said "sway",
  removed earlier). Above it 55 pixels differ, by at most 12/255: glints on
  blades seen near edge-on. The off branch isn't taken (a probe that set
  every blade's facing inside it left the image identical to the old code),
  so this is the driver compiling the compute pass differently once the
  branch is in it; glints are the most sensitive to sub-ulp changes of a
  blade's facing. The old code reproduces its own screenshot exactly.
- `turn-on.png` against `scene-after.png`: about half the pixels change.
  In this view the near field turns more face-on to the camera, so it
  looks wider and lighter (`turn-sheet.jpg`, off above, on
  below). How it looks in motion is to be judged in the game.
