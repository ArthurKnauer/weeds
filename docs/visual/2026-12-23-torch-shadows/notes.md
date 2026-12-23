# Torch shadows (2026-12-23)

The torch casts shadows by default. It burns 1 m above the eyes and follows them: measured 1.00 m above, standing (1.73 m) and
crouched (1.00 m). F7, Image, "Torch" keeps its rows.

**Why they hardly showed:** the blades did not cast at all. `Grass:ShadowCastingDistance` is 0 in the scene (the sun's blade shadows are
off), and that also took the blades out of the torch's. Boulders, a test box and the flowers cast, and everything received. Bias,
range and the light's height were not the cause: with other biases, both omni modes and a light 4 m to the side the blades still cast nothing.

**What changed**
- While the torch is lit with shadows, blades within 12 m cast (`GrassField.TorchCasts`), fading out over the last 4 m.
- With the sun's blade shadows off these casters are on render layer 19, which `Sun` and `CanopySun` leave out (`shadow_caster_mask`),
  so the sun and moon look as before. With them on, the sun's reach at least 12 m while the torch is lit.
- The blade culling keeps blades just outside the view whose torch shadow may fall into it.
- The grass shaders ask `IN_SHADOW_PASS`: the old test knew only the sun's orthographic cameras.

A boulder's shadow lies mostly behind it, as the light is so near the eyes; it shows under its edge and to the sides.

| GPU ms, 23 h, 1600x900, clouds on, two runs | |
|---|---|
| frame without the torch | 4.234, 4.235 |
| torch without shadows | +0.121, +0.123 |
| torch with shadows, blades casting | +0.524, +0.526 |
| the same before, blades not casting | +0.423, +0.415 (another build) |

Torch out: 0 px differ from the build before, and the grass costs the same (old 0.608, 0.603; new 0.603, 0.607). That is over the
0.52 budget at this hour in both.

Images (`before-after.jpg`; before = shadows off): grass, a boulder in the grass, the same place with the plants hidden.
