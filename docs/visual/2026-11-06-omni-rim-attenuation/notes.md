# Omni light rim attenuation (pumpkin light's blocky patches)

**Cause:** `canopy_light` (shaders/canopy_light.gdshaderinc), the custom `light()`
of the grass, cards, terrain and fade ball, added the rim term before the
`attenuation <= 0` early return and without `attenuation`, as Godot's
light_compute does. For the sun that is harmless; for the pumpkin's omni light
every pixel of every Forward+ cluster cell the light's sphere touches got the
rim at full light colour, out to the cells' edges: rectangular yellow patches.

**Fix:** the rim of an omni/spot light is scaled by `attenuation` and skipped
with the rest past the range; the sun's rim is unchanged.

**Image diff** (default view, 1600x900, `--screenshot`): the only change is one
rectangular cell of grass behind the pumpkin ball that was tinted yellow
before (max channel difference 30/255), see `crop-before.png` /
`crop-after.png` / `crop-diff.png`. Everything else matches pixel for pixel.

**Bench** (`--bench=5 --bench-quick`, RX 6800):

| | before | after |
|---|---|---|
| with grass | 1.855 ms | 1.853 ms |
| without grass | 1.154 ms | 1.153 ms |
| grass | 0.701 ms | 0.700 ms |

No cost change (noise ~0.001 ms). Both runs are over the 0.55 ms budget;
the overrun predates this change.

**Night** (`--sun=23,6,52`, same view): before, a sharp-edged rectangle of
lit grass round the pumpkin; after, a soft round pool of light under it
(`night-crop-before.png` / `night-crop-after.png`, `night-crop-compare.png`).
The images differ only there (a 224x43 box round the pumpkin).
