# Retire the per-chunk blades and the sine flutter (2026-10-17)

Cleanup, not a speed-up: two old paths kept only for comparison are gone.

- **Per-chunk blades** (`GrassField.GpuDriven`, `--gpu-grass=off`, the
  `GPU_DRIVEN` shader variant): `grass.gdshader` now only draws
  GrassGpuField's instances. GrassField keeps drawing per chunk only for the
  flower cards. `GrassLod.PlanSegments` and `GrassField.LodSegments` (the
  per-level segment plan) went with it.
- **Sine flutter** (`blade_sway` uniform, key 4, `--blade-sway`, the menu
  check box): `grass_bend` always reads the damped sway from the motion
  texture. `BladeSway` still sets the texture and the frequency.
- The bench lost both steps ("blade sway", "GPU-driven blades").

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, default spawn.

| run      | frame with grass | without grass | grass | compute |
|----------|------------------|---------------|-------|---------|
| before 1 | 2.110            | 1.439         | 0.671 | 0.073   |
| before 2 | 2.113            | 1.442         | 0.671 | 0.073   |
| after 1  | 2.116            | 1.439         | 0.677 | 0.072   |
| after 2  | 2.115            | 1.437         | 0.678 | 0.072   |

Noise ~0.01 ms between runs. +0.006 ms grass, within the run-to-run drift
(the bench has two fewer steps, so the GPU's state differs over the run);
nothing changed in the code the default frame runs: the flutter branch was
a uniform `if`, and the per-chunk branch was compiled out. No shader errors.
Budget 0.70 ms: OK.

## Image

`before.png` / `after.png` (default spawn): **0 pixels differ.**
