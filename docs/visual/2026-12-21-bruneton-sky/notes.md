# Bruneton sky (SunshineClouds3 atmosphere) vs ours: look experiment

No code change. Shown with run-time settings only: the addon's atmosphere on
(`--volumetric3=atmosphere_enabled=true`). Its resolve pass then draws
Bruneton's precomputed sky (plus sun disc) over every sky pixel, lights the
clouds with its sky irradiance and adds its aerial perspective to surfaces;
our sky.gdshader still renders underneath but is overwritten. The addon's
skybox (`skybox_enabled`) only feeds a Sky texture for reflections/ambient and
was left off.

Common flags: `--fixed-fps 60 -- --windowed --background --clouds=on --screenshot=…`, 1600x900.

| pose | flags |
|---|---|
| noon | `--sun=13,6,48` (~65°) |
| golden | `--sun=19,6,48` (~8°) |
| sunset | `--sun=19.7,6,48` (~1.5°) |
| horizon-golden | `--sun=19,6,48 --pitch=2` |
| height150-golden | `--sun=19,6,48 --height=150` |

`<pose>-ours` = defaults; `<pose>-bruneton` = plus `--volumetric3=atmosphere_enabled=true`.

## Observations

- **noon**: Bruneton sky is a desaturated teal/grey-green, not blue; ours is
  blue-violet. Clouds turn cream/yellowish and lose contrast. Grass and
  terrain unchanged. Reads like an unbalanced white point (its solar spectrum
  vs our white-balanced sun colour).
- **golden**: sky turns deep orange/red-brown everywhere, horizon band
  saturated orange. Clouds between camera and sun render as **opaque dark
  brown cut-outs** with glowing rims; the god-ray look of ours is gone. The
  ground keeps our pale haze, so sky and ground no longer match.
- **sunset**: same dark cloud silhouettes, sky dark purple above, orange band
  at the horizon; plausible colours for the sky itself, but the clouds are
  nearly black and the terrain stays green/bright, no match.
- **horizon-golden** (pitch 2): orange haze band along the horizon, sharp
  boundary where the sky meets our whitish far terrain haze.
- **height150-golden**: clearest artifact: a hard horizontal seam at the
  horizon, red-brown sky above, our pale-grey hazed ground below; whole sky
  over-saturated red. Bruneton's known horizon issue (the precomputed
  scattering's discontinuity at the horizon/ground intersection) is not
  separable here from the mismatch with our own haze, which dominates.

Overall: out of the box it is not a better look; the sky colours and cloud
lighting are not calibrated to our scene units/exposure (radiance_scale, sun
colour from our presets), the ground haze is still ours, and clouds against a
low sun go dark. A fair test of Bruneton would need its radiance scale and
our exposure matched and our haze replaced by its aerial perspective.

## Cost (RX 6800, `--bench=5 --bench-quick --clouds=on`, spawn pose)

| | frame without grass | with grass |
|---|---|---|
| atmosphere off (ours) | 3.008 ms | 3.507 |
| atmosphere on | 3.529 ms | 4.054 |
| difference | **+0.52 ms** | +0.55 |

Noise between before/after passes 0.004 ms. One-time precompute: not logged;
the whole run's wall time rose 8.57 -> 9.42 s, so at most ~0.85 s at start.
