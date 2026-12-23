# Low-sun tint from cloud base to top (2026-12-23)

sky-todo section 3, "Clouds: next steps", item 6. RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`.

**Before:** one sun colour for the whole layer (2 to 7 km): the ground light's colour times T(2 km) / T(camera) from the
atmosphere, capped at 4 per channel (`AtmosphereLuts.CloudSunTint`). It followed the ground's sun, so the clouds went dark in the
minutes the sun set on the ground, though the sun still shines on a cloud at 7 km until it is 2.7° down.

**Now** (`meadow.low_sun_tint`, 0..1, default 1): every view sample gets the light above the air times the atmosphere's
transmittance at its own height (the sky's transmittance LUT, one fetch), with the sun as high as it stands over that point of
the curved ground, and the share of the sun's disk over the horizon seen from there: the Earth's shadow climbs the clouds after
sunset. Shader `shaders/cloud_light.gdshaderinc`, C# `scripts/CloudLight.cs`. The clouds choose sun or moon by themselves, when the
sun's last light on the farthest tops (7 km up, 150 km toward the sun) is under the moon's, at about 4° below the horizon; the
ground, its shadows, haze and shafts still switch at sunset. Ambient, exposure and shapes are untouched.
0 is the old image: 0 px differ in all ten poses.

## Brightness (mean of a fixed rectangle, 8-bit luminance, before -> after)

| pose | underside | lit side or top |
|---|---|---|
| noon (13 h) | 136.3 -> 136.4 | 194.4 -> 195.2 |
| golden hour, sun at the side (19.3 h) | 103.5 -> 104.6 | 109.8 -> 112.0 |
| backlit (19.5 h) | 49.5 -> 49.7 | 164.8 -> 170.3 |
| sunset, toward the sun (20.2 h) | 36.1 -> 38.0 | 99.5 -> 119.7 |
| sunset, sun at the side | 76.0 -> 81.3 | 102.9 -> 122.2 |
| sunset, sun behind | 34.9 -> 35.1 | 91.4 -> 100.3 |
| dusk (20.4 h), toward the sun | 14.2 -> 19.1 | 50.7 -> 83.8 |
| dusk, side | 28.1 -> 41.8 | 21.9 -> 63.5 |
| late dusk (20.6 h) | 10.9 -> 10.9 | 44.4 -> 44.4 |
| full moon (23.9 h) | 4.3 -> 4.4 | 60.1 -> 63.2 |

No underside got darker. All at June, latitude 52.

## Cost (`--bench=5 --bench-quick --clouds=on`, GPU ms, two runs)

| | frame without grass | with grass | grass (budget 0.52) |
|---|---|---|---|
| before | 3.241, 3.232 | 3.748, 3.737 | 0.507, 0.505 |
| after, off | 3.250, 3.244 | 3.754, 3.750 | 0.504, 0.505 |
| after, on | 3.273, 3.280 | 3.785, 3.788 | 0.512, 0.508 |

On +0.03 ms against off; off about +0.01, the size of the noise.

## A running day (5-minute day, 20.1 to 21 h, 720 frames, mean of the sky per frame)

| largest step between two frames (levels) | before | after | after, long sun path |
|---|---|---|---|
| 20.12 to 20.25 h | 0.57 | 0.29 | 0.13 |
| at 20.27 h (one frame) | 1.13 | 0.75 | 0.79 |
| 20.30 to 20.6 h | 0.31 | 0.26 | 0.12 |
| 20.6 to 21 h (the clouds' switch to the moon) | 0.09 | 0.09 | 0.09 |

The clouds' switch does not show. The one-frame step at 20.27 h was there before: it is the clouds' shadows in the haze
(gone with `--ap-shadows=off`, largest step then 0.26), whose map turns from the sun to the moon in that frame. Left as it is.

## Tests

Shader against C# on the real LUT (two airs, 32 heights, 96 sun heights: worst 0.0086 of the light above the air); base redder and
dimmer than top, noon the same, the shadow's height, no steps; the switch; the F7 row.
