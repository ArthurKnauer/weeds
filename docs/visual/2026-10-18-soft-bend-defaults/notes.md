# Soft bend limit and tuft stiffness on by default

Defaults now `bend_knee` 0.25 (was 1.25, the hard limit; grass and flowers,
both from `grass_common.gdshaderinc`) and `clump_stiffness` 0.6 (was 0),
chosen by eye in strong wind (`docs/visual/2026-10-18-bend-knee`): the gust
bands no longer lock into a uniform sheet at the limit, and tufts sway as
units.

With knee 0.25 the bend response is a saturating curve: asked 0.5 → 0.50,
0.75 → 0.71, 1.0 → 0.89, 1.25 → 1.01, 2.0 → 1.19. Push and trampling pass
through it too (the flattest trail ends near 1.0 instead of 1.25).

## Bench (`--bench=5`, RX 6800)

| | grass | frame with grass |
|---|---|---|
| before | 0.680 / 0.675 | 2.123 / 2.122 |
| after | 0.677 / 0.675 | 2.119 / 2.119 |

Within noise (~0.005 ms).

## Image diff

`spawn-before.png` / `spawn-after.png` (local; `spawn-compare.jpg`
committed, before on top): 4.6 % of pixels differ by more than 2 %, all on
blades: their bends at this moment. `bend-before/after.png`: 8.7 %.
Motion judged in game.
