# Where the blade lighting goes on the RX 6800

Measurement only, no change to the game. After E3
(`docs/perf/2026-10-22-strand-shine-per-vertex`), commit d4b4728 plus the
new `received` bench step.

RX 6800 (RADV), default spawn, 4x MSAA (the project's), 1600x900 window,
`--bench=5`, two runs each. No shader errors, every run exited 0.

## New bench step: `received`

`BENCH_NO_RECEIVED_SHADOWS` adds `render_mode shadows_disabled` to the
blades: they receive no shadows (Godot skips the shadow lookup in its
light loop). Casting is a separate setting (`ShadowCastingDistance`, 0 on
the Grass node: the blades cast nothing). What they receive is the sun's
shadow map from the terrain, boulders and flowers (cast within 12 m); the
canopy's own shadow comes from its depth in `light()`, without a shadow
map. `--bench-steps=received`.

## Results

`--bench-steps=unshaded,fuzz,glints,transmission` and
`--bench-steps=unshaded,received,shadowfilter`:

| step | run 1 | run 2 | cost (ms) |
|---|---|---|---|
| grass | 0.496 / 0.500 | 0.498 / 0.500 | ~0.498 |
| lighting (unshaded blades) | 0.384 / 0.383 | 0.385 / 0.383 | **0.384** |
| received shadows | 0.120 | 0.118 | **0.119** |
| fuzz and rim | 0.028 | 0.024 | 0.026 |
| glints | 0.012 | 0.009 | 0.011 |
| transmission | 0.010 | 0.009 | 0.010 |
| soft shadow filter 3 over 1 (frame) | −0.013 | 0.040 | unresolved |

- Of the ~0.38 ms lighting, the shadow the blades receive is ~0.12 ms
  (31 %), our own blade terms ~0.05 ms together. ~0.21 ms is left for the
  rest of Godot's lighting: the diffuse, the sky ambient and reflection,
  fog, the light loop itself.
- The shadow filter step doesn't repeat (frame 1.880 vs 1.824 ms at
  quality 1): not resolved by two runs. It changes the whole frame's
  shadows, not only the grass's.
- Unlike the M5 (fuzz ~1.0, transmission ~0.9 ms at 4x), the blade terms
  are cheap here, at the same 4x MSAA. Why the M5 pays so much more for
  the same ALU is not known.
