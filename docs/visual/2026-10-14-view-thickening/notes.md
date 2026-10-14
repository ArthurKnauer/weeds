# View-space thickening of edge-on blades

**Change:** research doc G5, from Ghost of Tsushima as reported. A blade seen
edge-on is a hairline of a pixel or less, which shimmers and glints. The
blade's width axis now turns toward the camera by up to `view_thicken` (0.5),
as it nears edge-on (`smoothstep(0.5, 1, |side · to_eye|)`). Only the width
axis turns: the lean and the wind still use the blade's own facing, so
nothing moves when the camera turns. Shadow passes (orthographic) keep the
real blade. It's tunable in F7 → Blades → Anti-aliasing.

**Images:** `before.png` / `after.png` at the default spawn, the same in morning
light. `crops.png` shows near grass on top (before left, after right) and
the horizon band at 3× below.
- **Horizon:** the single bright pixels (glints of edge-on blades) are gone.
  The far field reads smoother.
- **Near:** fewer hairline blades; edge-on blades show as narrow ribbons.

Diff, golden hour: 517 k pixels changed, 200 k by more than 8/255, mean 2.8/255.
Morning: 537 k changed, 255 k by more than 8/255, mean 3.5/255.

**Bench** (`--bench=5`, RX 6800, two runs): grass 0.974 / 0.979 ms before,
0.956 / 0.961 ms after. That is slightly cheaper: fewer sub-pixel slivers.

**Flicker** (added later, measured in docs/visual/2026-10-14-pixel-width-strips):
I recorded 20 frames with Movie Maker and compared consecutive frames in the
far band. The mean change fell from 5.33 to 1.81/255. The pixels changing by
more than 32/255 per frame fell from 3 414 to 131.

