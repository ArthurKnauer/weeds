# SunshineClouds3: multiple scattering (Tailfin step 3)

Meadow patch "scattering orders" (addons/SunshineClouds3, see VENDOR.md):
`sun_scattering()` blends upstream's sun term (transmittance × HG(0.08) +
ms_volume × HG(0.36)) towards Tailfin's phases by `cloud_scattering_orders`
(default 1): single scattering 0.38 HG(0.83, clamped 4.85) + 0.36 HG(0.44) +
0.26 HG(−0.33); second order mix(isotropic, HG(0.3), 0.61); third isotropic,
exp(−0.17 τ), towards the tops. Plus FableFlight's `cloud_glow` ×
`backlit_glow` (default 0.15).

Tried and dropped: Tailfin's extinctions exp(−1.32 τ) direct and exp(−0.34 τ)
second order (with its 5.95/17.7 second-order weight, and with weight 1):
thick cloud went dark blue-grey everywhere. Glow 1 (FableFlight's) and 0.5
blow the evening view out around the sun.

## Setup

RX 6800, Godot 4.8, `--fixed-fps 60 --disable-vsync -- --windowed
--background --bench=5 --bench-quick`, default view. Shaders reimported
(`--headless --import`) before each set: a game run doesn't reimport `.glsl`.

| frame without grass (ms) | run 1 | run 2 |
|---|---|---|
| none, before | 1.097 | 1.098 |
| volumetric3, before | 3.452 | 3.454 |
| none, after | 1.098 | |
| volumetric3, after | 3.521 | 3.518 |

Cloud cost 2.355 → 2.421 ms (+0.066), noise ≤ 0.003 ms. Exit codes 0, no
shader errors.

## Images

`magick compare -metric AE` (pixels of 1 440 000):

| view | AE |
|---|---|
| evening (default) | 76 148 (5.3 %) |
| dusk `--sun=19.75,6,52` | 34 179 (2.4 %) |
| noon `--sun=13,6,52 --lighting=Morning` | 8 426 (0.6 %) |
| evening, `cloud_scattering_orders=0,backlit_glow=0` | 0 |

Intended changes. Evening and dusk face the sun (backlit): the clouds round
the sun glow warm and their rims are brighter, as in the photo cards
(`photo-evening`, `photo-dusk`); bodies away from the sun are a little darker.
Noon: undersides slightly darker. Off = the old image pixel for pixel.
