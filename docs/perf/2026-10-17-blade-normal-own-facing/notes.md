# Blade shading by the turned or the own facing (F7 toggle)

**Problem:** `view_thicken` turns blades seen edge-on toward the camera, and
the normal turned with them. Every blade near edge-on then showed its face
to the viewer: looking toward the sun they all went dark, away from it all
lit. Shading followed the camera instead of the world.

**Change:** `blade_shading` (grass material, F7 → Blades → Anti-aliasing,
"shade by facing"), default `turned`:

| mode   | lit / dark (diffuse N·L, light through) | fuzz, rim, specular |
|--------|-----------------------------------------|---------------------|
| turned | turned normal                           | turned normal       |
| own    | blade's own normal                      | own normal          |
| split  | own normal                              | turned normal       |

`own` keeps shading fixed in the world, but near-edge-on blades glint: their
own normal is almost perpendicular to the view, so the grazing terms
(`(1 − |n·v|)^p` fuzz, rim, Fresnel) run at full strength over the widened
blade. First impression in the game: the many side glints look believable.
`split` keeps the lit side fixed in the world without those glints.

For `split`, `canopy_light_split` takes a second normal for the diffuse N·L
and Burley's light term (`canopy_light` passes the same normal twice, so the
ground, flowers and cards are unchanged). The grass passes it from fragment()
in `v_diffuse_normal`. The turned normal is rebuilt in fragment() from
`TANGENT`, `BINORMAL` (the turned axis) and `UV.x`: a varying of its own
would exceed Godot's 32. The panel gained a dropdown row for `hint_enum` int
uniforms.

## Bench

`dotnet build; godot --path . --fixed-fps 60 --disable-vsync -- --bench=5`,
RX 6800, default settings (`turned`).

| GPU median, ms   | before                | after         |
|------------------|-----------------------|---------------|
| grass            | 0.652 / 0.653 / 0.672 | 0.671 / 0.673 |
| frame with grass | 2.064 / 2.061 / 2.078 | 2.082 / 2.084 |

The third "before" is the old code re-run between the after runs: the GPU
drifted by ~0.02 ms during the session. No measurable cost. No shader errors.

## Images

Default spawn. `shading-turned.png` matches the code before the change
except for one channel of a handful of pixels by 1/255 (compiler
reordering around the new branch). Against it, `shading-own.png` differs by
5.5/255 on average, all grass, sky identical; `shading-split.png` by 2.8/255.
`crop-turned-own-split.jpg`: the same strip in turned, own, split (top to
bottom): thin white streaks in own, none in split.
