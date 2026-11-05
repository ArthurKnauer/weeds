# Level pitch and 20–30 cm grass — 2026-11-05

The pitch is level at its centre's original elevation, with a 5 m level apron
and an 8 m smooth transition into the meadow. Ground queries, ball collision
patches and baked terrain/plant roots use `PitchSurface`. Baked slopes also
supply the terrain normal. Pitch blades and their shadow canopy use 20–30 cm
height; meadow blades retain their height. Boulders are kept off the pitch.

Measured with Godot 4.7.2 .NET, Vulkan Forward+, AMD RX 6800 (RADV NAVI21),
default rendering settings, 1600×900, fixed 60 FPS, vsync disabled. Each run:

```
Godot --path . --fixed-fps 60 --disable-vsync -- --windowed --background --spectator --bench=5 --bench-quick --banner='Codex: grass comparison (about 30 s)' --banner-seconds=30
```

Only with/without grass, 300 sampled frames per step, GPU medians; compute
passes included. Spectator keeps the original spawn/camera for both sides.
Bench mode also selects spectator automatically, keeping future comparisons stable.

| GPU time (ms) | Before 1 | Before 2 | After 1 | After 2 |
|---|---:|---:|---:|---:|
| Frame with grass | 1.147 | 1.147 | 1.157 | 1.158 |
| Frame without grass | 0.954 | 0.956 | 0.947 | 0.946 |
| Grass including compute | 0.193 | 0.191 | 0.210 | 0.212 |
| Grass compute | 0.062 | 0.062 | 0.061 | 0.061 |

Run-to-run noise is 0.001 ms for frames and 0.002 ms for grass. Mean grass
cost rose 0.019 ms; it passes the existing 0.55 ms budget. This is a gameplay
and visual change, with extra pitch-height checks, not a performance optimization.
No shader compilation errors in either final run.

The first after runs exposed native invalid-transform warnings when time
freeze left the resting ball's solver active at zero delta. `GameTime.Frozen`
now also pauses the physics server, retaining its velocities; the two final
runs above have no such warnings. One exit reported an ObjectDB cleanup warning.
Earlier diagnostic runs are not used for the final comparison.

Image pair: `pitch-before.png` / `pitch-after.png`, fixed 60 FPS, identical
spectator pose `--fly=20 --pitch=-45` and capture time (4 s). The changed
image is intentional: even ground, shorter blades, clearer markings, and
updated player/ball positions from play on the level pitch. The camera pose
is unchanged. Exact pixel-difference measurements are recorded below.

Pixel diff (RGB, 1600×900): 1,186,873 / 1,440,000 pixels differ (82.42%). Mean absolute channel difference 15.045/255, maximum 255/255. The change covers the pitch, grass and moving actors; the far sky/meadow confirms the camera alignment. No image edits were applied.
