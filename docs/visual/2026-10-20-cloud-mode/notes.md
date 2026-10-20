# Cloud mode switch (2026-10-20)

A `Clouds` node (`scripts/Clouds.cs`) picks the cloud system: Photo (the
sky shader's photo cards and noise layer, `CloudField`, now its child
`Clouds/Photo`) or None. F7 → Sky → Clouds, `--clouds=photo|none`. Preparation
for SunshineClouds2 (`docs/sky-todo.md`), which becomes a third mode.

In None the sky shader skips the noise layer (new uniform `noise_layer`) and
the cards (`cloud_count` 0); `CloudField` also skips its per-frame sort.

- `default-before.png` / `default-after.png`: default view, old and new
  code: identical (`magick compare -metric AE`: 0 pixels).
- `none-after.png`: `--clouds=none`, a clear sky; everything else is the same.

Bench (`--bench=5`, RX 6800): grass 0.561 ms, budget 0.70 ms OK, no shader
errors. Unit tests: 103 passed.
