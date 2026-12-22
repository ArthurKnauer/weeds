# Sky cubemap cost while the sun moves, and pops in a running dusk

RX 6800 (RADV NAVI21), Linux/Vulkan, 1600x900 windowed, `--fixed-fps 60 --disable-vsync`, `--bench=5`.

## What changed

- **Bench step `sunsweep`** (`--bench-steps=sunsweep`): the sun swings ±0.5 h every frame, also with
  time frozen (`SceneSettings.SunSweep`), so the sky's radiance cubemap (ambient and reflections) is
  redrawn every frame as in a running day. It prints the frame's median and its slowest frame
  (`GpuCostProbe.StepMaxima`), to see hitches a median hides.
- **`--sky-process=automatic|quality|incremental|realtime`, `--sky-radiance=<px>`** set the Sky for a run.
- **Fast days use a real-time sky**: a day shorter than 10 minutes
  (`SceneSettings.RealtimeSkyBelowMinutes`) switches the Sky to `Realtime` at 256 px; otherwise (and with
  the day stopped, the default) it stays as authored (`Automatic`, 128 px). Restored on exit.
- **Pop at the sun→moon light switch fixed**: the grass's sky fuzz (`grass_fuzz`) put the sky light's
  sunset glow on the light's side (`sun_direction`, the DirectionalLight); when the moon became the light
  the orange glow on the blades swung to the moon's side in one frame. It now uses `atmo_sun_direction`
  (the real sun, which the readback's glow faces).
- **Sun shafts**: they followed the light too, so they went off in one frame at the switch, and they
  were cut hard at 0° elevation. They now follow the sun (`NightSky.SunDirection`) and fade out over the
  first degree below the horizon (`SunShafts.SetDegrees`).
- The light's choice (sun or moon) is a static `SceneSettings.SunOrMoonLight`, with a unit test that the
  switch happens where the light is below 1e-3 of sunset's (it is: ~1e-4 then 5e-7; the light itself
  never popped).

## Sky radiance with the sun moving (`--bench-steps=sunsweep`)

Cost = frame with the sun moving every frame − frame with it still. Still frame 1.650–1.666 ms.

| Sky mode @ radiance | sun moving cost (ms) | frame with it | slowest frame (moving / still) |
|---|---|---|---|
| automatic @128 (authored) | 0.055, 0.056 | 1.710 | 1.83 / 1.77 |
| incremental @128 | 0.056 | 1.713 | 1.84 / 1.77 |
| quality @128 | 0.266 | 1.926 | 2.05 / 1.78 |
| realtime @256 | 0.159 | 1.821 | 1.94 / 1.77 |
| automatic @64 | 0.029 | 1.679 | 1.79 / 1.76 |
| incremental @64 | 0.029 | 1.680 | 1.80 / 1.77 |
| automatic @256 | 0.157 | 1.817 | 1.93 / 1.77 |
| incremental @256 | 0.156 | 1.822 | 1.93 / 1.78 |
| after: `--day-length=2` (→ realtime @256) | 0.146 | 1.830 | — |

Noise: the authored run twice gives 0.055 / 0.056; with/without grass ±0.002 ms. No mode hitches: the
slowest frame rises by about the median cost. Automatic behaves as incremental here (the sky shader uses
no `TIME`): cheap, but it refilters the radiance over 8 frames (8 roughness layers).

Grass cost unchanged (budget 0.52, OK), `--bench-quick` twice each: before 0.478 / 0.479, after 0.479 /
0.480 ms. Sun shafts (`--bench-steps=shafts`): before 0.098, after 0.097 ms. No shader errors.

## Pops in a running dusk

Recorded 18:00 → 22:00 at a 2-minute day (`--write-movie`, 1200 frames, `--sun=18,6,52`), the mean
luma (0–255, ffmpeg `signalstats`) per frame, the frame-to-frame change |ΔY| (wind motion included;
first 40 frames left out):

| | p99 \|ΔY\| | largest jumps (hour: \|ΔY\|) | 8-frame phase means at dusk |
|---|---|---|---|
| before | 1.04 | 20.277: 2.15 (light switch), 20.23: 1.71 (shafts cut at 0°), 20.45–20.50: 1.2 every 8 frames | 0.10 … 0.87 (one phase in 8) |
| after | 0.47 | 20.28: 0.68, 19.8: 0.60 (the trend there is ~0.4/frame) | 0.20 … 0.24 (flat) |

- **Automatic sky in a fast day**: a staircase, the ambient stepping ~1 luma every 8 frames (≈5 % at
  dusk) at a 2-minute day. Quality and realtime are smooth (largest |ΔY| 0.19 / 0.18 in a 200-frame
  dusk clip vs 1.18). At a 10-minute day the steps are ~0.15 luma, below one code value: hence the
  10-minute threshold.
- **Light switch** (20.277 h): `switch-pop-before.jpg` (the two frames, before) shows the blades' orange
  rim glow vanishing in one frame; `switch-pop-after.jpg` the same moment after.
- **Shafts at the horizon** (20.23 h): the rays around the set sun went off in one frame.

## Images

- `default-before.png` / `default-after.png` (day stopped, golden hour): **identical**, 0 pixels differ.
- `dusk-before` / `dusk-after` (`--sun=20.35,6,52`, after the switch, day stopped): differ by design
  (RMSE 0.030, 0.9 % of pixels): before, the glow sat on the moon's side and lit the blades orange in
  this view; after, it stays with the sun, behind this view.
- `switch-pop-before.jpg` / `switch-pop-after.jpg`: consecutive movie frames at the switch.

## Not done

The `time` smoke step fails before this change (frozen frames differ 0.209); left for the user. Smoke
`lighting` not run (the user runs the smoke test). Shafts from the moon (the light at night) are not
drawn now, as before the switch.
