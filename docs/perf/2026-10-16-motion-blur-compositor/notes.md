# Motion blur as a compositor effect: the grass blurs again

The motion blur was a full-screen quad drawn first among the transparent
objects, reading Godot's screen texture. That texture only ever holds the
opaque pass. Since the near fade became MSAA coverage (`55b9115`), the
grass shader writes `ALPHA` and all blades render in the alpha pass, as the
flower cards always did (alpha-to-coverage edges). So the blur smeared the
terrain and sky, and the grass and flowers were drawn sharp on top. The
`blur` smoke step had failed since then (turning: detail 12.6 vs 13.0).
Godot 3D cannot copy the screen again after the alpha pass, so the quad
could not simply move later.

Now `MotionBlurEffect` (a `CompositorEffect` on the camera, set up by
`MotionBlur`) runs after the transparent pass and the MSAA resolve, before
glow and tonemapping:

1. `shaders/motion_blur_mips.glsl` (compute) copies the image into a mip
   chain, each level a 2×2 average of the one above.
2. `shaders/motion_blur.glsl` draws a full-screen triangle into the image
   with the same maths as the old shader (depth → view position → last
   frame's clip space, centred taps from a mip as wide as the tap gap,
   highlight knee). Pixels moving less than half a pixel are discarded.

Three things learned on the way:

- With MSAA the resolved colour buffer has no storage bit (only sampling,
  colour attachment, copy-from), so the blur is a raster pass, not compute.
- It must use the colour and depth textures themselves
  (`get_texture("render_buffers", "color")`), not `get_color_layer()` slices.
  With slices the render graph ordered the passes before Godot's MSAA
  resolve, which then overwrote the blur (no effect at all with MSAA).
- `RenderSceneDataRD.get_cam_projection()` already carries Godot's depth
  correction (reverse Z in [0, 1], its y flip). Correcting it again broke
  the depth to distance mapping. Turning does not depend on depth, so the
  turn probes matched the old blur anyway; walking forward blurred far too
  much, and the small motion left after stopping (speed decaying, head bob
  easing out) blurred visibly for about a second. A forward probe
  (`--blur-probe=0,0,0.08`) shows it at once. A y flip error, in turn, only
  shows on a diagonal turn (a centred blur is symmetric).

`--blur-probe=YAW,PITCH[,FORWARD]` makes the blur see a camera turned by
these degrees and moved FORWARD metres every frame, so screenshots and the
bench show it deterministically.
`--motion-blur=off` starts without it.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800 (RADV), 1600×900,
MSAA 4×, GPU medians, two runs each. Noise ~0.005 ms. No shader errors.

| | frame with grass (ms) | frame without grass (ms) | grass (ms) |
|---|---|---|---|
| before, camera still | 2.491, 2.493 | not recorded | 1.293, 1.296 |
| after, camera still | 2.373, 2.372 | 1.071, 1.070 | 1.303, 1.302 |
| before, blur active (`--blur-probe=1,0`) | 2.537, 2.537 | 1.244, 1.243 | 1.293, 1.294 |
| after, blur active (`--blur-probe=1,0`) | 2.502, 2.496 | 1.192, 1.192 | 1.310, 1.304 |

- **Still: −0.12 ms.** The old quad copied the screen, built its mips and
  ran over every pixel each frame; the effect is now disabled while the
  camera is still, so Godot does not call it.
- **Blur active: −0.04 ms**, although it now blurs the grass and flowers
  too. The blur costs 0.13 ms while the camera moves.
- Grass cost unchanged (1.30 ms), within the 1.43 ms budget.

Managed allocations (`--perf-dump`): standing still 0.8 KB/frame, as before
today. While the blur runs, Godot wraps the render data in new C# objects
each frame; the buffers' wrapper is kept (Godot then returns the same one)
and the others are disposed at once, so none waits for the finalizer (R7b).
The uniform sets and framebuffer are built once per render-buffer change.

## Images

**Still** (`still-before.png` / `still-after.png`): mean 0.26/255, max 32/255,
in the distant band along the horizon and some blade edges. Not the blur:
with the camera still the effect on and off are pixel-identical. The old
quad wrote the resolved opaque image back into the MSAA buffer every frame,
flattening each pixel's samples under everything drawn after it in the alpha
pass (the coverage-faded grass, the flower cards, the motes). With the
opaque dither grass (`--fade-dither`), old and new code differ in only 43
pixels, at the distant flowers. The new image is the correct MSAA result.

**Turning** (`--blur-probe=0.7,-0.5`, `turning-before.png` /
`turning-after.png`): mean 5.0/255. Before, the grass stays sharp; after, it
blurs with the turn (`turning-grass-crop.jpg`: before left, after right).

**Parity with the old blur** on opaque grass (`--fade-dither`, where the old
quad did blur it), same probe: mean 0.07/255 for yaw, pitch and diagonal
turns, 0.03/255 for a forward step of 8 cm. The old shader's maths carried over; the remaining differences are
the mip chain (2×2 averages here, Godot's screen-texture mips before).

## Tests

77 unit tests pass. Smoke steps `blur` (now passes: detail while turning
15 % of the unblurred view), `motes`, `origin` and `menu` pass.
