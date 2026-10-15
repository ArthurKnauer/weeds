# Canopy shadow: the edge that moves with the player

When the player moves, a hard edge of the canopy shadow moves along at about
15 m, even with the canopy set to reach 100 m ("canopy gone at"). The likely
cause is the canopy sun's second shadow cascade, not the canopy range.
Quick fix: one cascade and a caster mesh sized to the range. Better long-term
route: a shadow computed from the canopy depth in the grass shader.

Analysis from the code and `docs/perf/2026-10-15-canopy-shadow/notes.md`.

## 1. Why the edge is at ~15 m

Two limits cut the shadow; the near one is the cascade split.

- **Cascades (the ~15 m edge, likely).** `CanopySun` uses two cascades
  (`directional_shadow_mode = 1`) with Godot's default `split_1 = 0.1`. At
  "gone at" 100 m the shadow range is 105 m, so the first cascade ends at
  about 10.5 m.
  - The second cascade spreads the same atlas share over ten times the
    distance: texels ten times larger.
  - Godot scales a light's shadow bias with the cascade's texel size.
  - The canopy sheet is only about 0.5 m above the ground (lift 0.78 × blade
    height 0.7 × noise). In the far cascade the bias likely exceeds that gap,
    and the shadow stops.
  - `directional_shadow_blend_splits` is off on this light, so the change is
    a hard line, and it moves with the player.
- **The caster mesh (the next cap).** `CasterCells = 28` × 3 m makes an 84 m
  square, so the canopy ends at about 42 m whatever the slider says. That
  edge is square, not round, and jumps in 3 m steps with the terrain
  snapping.

## 2. Cost, and a larger frustum

The second sun costs about 0.17 ms over the solid one-sun canopy (RX 6800,
`--bench=5`). Most of it is the second directional light with soft filtering
in every lit pixel; its shadow map (a 28 × 28 grid, the ground, the flowers)
is cheap.

A larger frustum costs almost no render time but costs resolution: texels
grow with the range, and that is what loses the 0.5 m gap. For a shadow this
soft, one cascade is better than two: no seam, and at 100 m the texels are
still about 10 cm. Risk: the ground still self-shadows in this light, so watch
for acne if the bias is lowered.

Side effect (already in the perf notes): beyond the canopy sun's range its
75 % share has no shadow, so hill shadows past the range are only 25 % dark.
A longer range pushes that out but does not remove it.

## 3. Fading by distance

It already fades: `canopy_shadow_start` / `_end` lower the sheet toward the
ground.

- **Blades:** a real fade, since less of each blade sits under the sheet.
- **Ground:** no fade. A sheet shadows everything below it at any height,
  until the bias wins and the shadow pops off.

A true strength fade needs the shadow weighted per pixel, which Godot allows
only in a custom `light()` function (section 4).

## 4. Shadow from canopy depth (far grass, soft blades)

The far-grass approximation ("dark below the canopy height") and a soft
shadow along the blade ("× (1 − t)²") are one idea. On a blade, the shadow map
is a step: lit above the sheet, dark below. The shader already has the smooth
version: `grass_sun_through(depth)` in `grass_canopy.gdshaderinc`,
Beer-Lambert, light falling off exponentially below the canopy top, steeper
for a low sun. Today it only feeds the translucency.

- **Soft blades:** `exp(-depth / d)` is the principled form of `(1 − t)²`. It
  uses the depth below the *surrounding* canopy, not the blade's own height
  fraction, so a short blade among tall ones is shaded all the way up.
- **Far grass:** no shadow map, so it works at any distance. No edge, nothing
  to crossfade.

**The catch:** it must dim only the direct sun, not the sky light. Without a
custom `light()` the grass shader cannot reach the sun's term; that is why
the two-sun split exists.

With `light()` in the grass shader each pixel gets
`sun × main shadow × (1 − factor × (1 − sun_through(depth)))`, the formula
from the `CanopyShadow` doc comment. Then:

- The second sun, the caster mesh and the range problems could go away.
- That wins back part of the 0.17 ms, but the custom `light()` costs too;
  only a bench says which is larger.
- The specular term has to be written by hand; the flowers need the same.
- The ground under the grass gets a mean darkening, as it already gets the
  mean sky visibility.

**Lost:** tall patches shadowing shorter neighbours under a low sun. Cheap
fix: look the canopy height up toward the sun (by `depth / tan(elevation)`)
instead of at the blade.

## 5. Plan

1. **Quick fix (done):** one cascade on the canopy sun, a lower shadow bias
   (0.02, normal 0.3) and the caster mesh sized from "canopy gone at", all in
   F7. One cascade alone made the shadow weaker everywhere; the bias is what
   brings it back. Range 100 m by default (0.186 ms, the original 0.190 ms
   at 35 m). Details:
   `docs/perf/2026-10-15-canopy-single-cascade/notes.md`.
2. **Prototype (branch `canopy-depth-shadow`):** the depth-based shadow with
   `light()`, one sun. The frame is 0.20 ms cheaper and the canopy shadow
   costs nothing measurable. Godot's lighting is copied to within 1/255 when
   the shadow is off. The middle and far field are 2–8 % darker, since the
   old fade and range are gone. Details:
   `docs/perf/2026-10-15-canopy-depth-shadow/notes.md`.
