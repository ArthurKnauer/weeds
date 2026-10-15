# Near density fade: own start and end, dithered

The near density boost (x2 blades on the Grass node) used to blend out over a
fixed 1.5x of its distance: 5 to 7.5 m. Blades thin out by shrinking, and over
that short fade you could see the grass "grow" while walking.

Two changes:

1. **Own fade range.** `NearDensityFadeStart` (5 m) and `NearDensityFadeEnd`
   (10 m) replace `NearDensityDistance` and the `GrassLod.NearBlendFactor`
   constant (shader: `lod_near_fade_start` / `lod_near_fade_end`). Both are in
   the F7 panel (Blades → Field) and in the distance markers.
2. **Dithered fade** (`near_fade_dither`, on; F7 Blades → Distance thinning).
   With it the near boost changes no blade's height:
   - blades only the boost adds (culled at the base density) stay full height
     and drop pixels (interleaved gradient noise, `discard`). Their window ends
     at density 1, so up close every blade is solid: `lod_keep`'s ramp never
     reaches 1 for ranks above 0.7, which left blades dithered at your feet in
     a first version.
   - blades the base density keeps take their base height everywhere. Ranks
     ~0.35–0.5 are partly shrunk at the base density; the boost used to raise
     them to full height up close, so they grew through the fade too. They
     are now ~1/3 height up close as well.

Nothing else needed retuning: the fade ends before `FullDensityDistance`
(16 m), and the LOD plan follows the curve (the full level is used to ~10 m;
the levels from 0.25 down start where they did).

Also tried: the near distance at 10 m with the fixed factor (fade 10 to
15 m), `near-after.*`: +0.235 ms and only moved the short fade further out.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, default detail, RX 6800 (RADV), 1600×900.

| | grass | frame with grass | frame without grass |
| --- | --- | --- | --- |
| before (shrink, 5 → 7.5 m) | 1.174 / 1.179 ms | 2.352 / 2.359 ms | 1.178 / 1.180 ms |
| tried: 10 → 15 m | 1.409 / 1.411 ms | 2.588 / 2.589 ms | 1.179 / 1.177 ms |
| shrink, 5 → 10 m | 1.189 / 1.189 ms | 2.367 / 2.367 ms | 1.178 / 1.177 ms |
| dither code, toggle off | 1.222 ms | | |
| **after: dither, 5 → 10 m** | 1.232 / 1.241 ms | | |

Noise ~0.005 ms (dither runs ~0.01 ms). No shader errors. The `discard` alone
costs ~0.03 ms, even with the toggle off; the full-height dithered blades
~0.01–0.02 ms more. Total +0.06 ms of grass. `GrassBench.GrassBudgetMs` 1.30 → 1.36 ms.

## Image diff

Against `near-before.png`:

- `near-dither-after` (committed setting): 29 % of pixels differ
  (`near-dither-diff.jpg`): the 5–10 m band, and near blades of ranks
  ~0.35–0.5, now shorter up close.
- `near-fade-after` (shrink, 5 → 10 m): 3.1 % (`near-fade-diff.jpg`), the 5–10 m band.
- `near-after` (10 → 15 m): 7.2 % (`near-diff.jpg`), the 5–15 m band.

The dither shows as a fine checker on blades 5–10 m out; without TAA nothing
smooths it, but walking through it, it reads better than the growing blades.
