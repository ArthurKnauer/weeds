# Twilight, night and low-sun shadows: check (2026-12-22)

No code changed: a look check of sky-todo section 2's "Twilight and night lighting
of the meadow" and "Shadows at low sun". Month 6, latitude 52 (sunset 20.2 h, the
sun→moon light switch ~20.28 h, deepest at 23.5 h: −14.4°, no astronomical night
in June). 1600x900, `--windowed --background --fixed-fps 60`. PNGs local, JPEG
montages committed: `poses.jpg` (the *-before.png set, the camera faces the light),
`dusk-sweep.jpg` (20.5 / 21.4 / 22.0 / 23.0 h, yaw 140 pitch −10),
`night-from-height.jpg` (40 m, 21.4 and 23.0 h).

## Shading terms (fine)
Every grass light term (diffuse, transmission, sheen/fuzz specular, rim, glints)
is scaled by `LIGHT_COLOR * attenuation` in `GRASS_LIGHT_SUN`, and the per-vertex
specular/scatter use the `sun_direction` global, which SunGlobals publishes from
the one light's own basis: after the switch every term follows the moon, at the
moon's energy. No term uses a fixed sun. The sky fuzz follows `atmo_sun_direction`.

## Sun→moon switch (fine, no pop)
Mean of the ground / sky band at fixed yaw (140) across the switch:

| h | 20.20 | 20.24 | 20.26 | 20.28 | 20.30 | 20.32 | 20.36 |
|---|---|---|---|---|---|---|---|
| ground | .106 | .097 | .093 | .090 | .088 | .085 | .079 |
| sky    | .185 | .146 | .124 | .110 | .104 | .100 | .091 |

Smooth steps; the shadow direction flips where both lights are ~1e-4 of sunset's.

## Belt of Venus / Earth's shadow (present)
`belt-of-venus-20.5.png` (anti-sun, sun −2.4°, clouds off): sRGB along a column
at the horizon: pink peak (0.26, 0.13, 0.16) ~3° up, darker band below it
(0.14, 0.07, 0.13) down to the horizon, ~3° high, as the sun's depression
predicts. The shadow band is purple-dark rather than the real blue-grey.

## Shadows at low sun (fine)
Close-up (`lowsun-closeup-19.9.png`, sun 2.5°) and from 15 m
(`lowsun-height15-19.9.png`): no acne, no cut-off line, hill shadows soft; the
canopy shadow is depth-based (no shadow map, no range). The shadows fade out with
the sun's energy (continuous to the switch, table above). Swimming under motion
not checked (stills only).

## Found, not fixed (decisions)
1. **Dusk brightness is not monotonic** (yaw 140 sweep, ground / sky):
   20.0 h .115/.245, 20.5 h .054/.058, 20.9 h .079/.076, 21.4 h .091/.085,
   22.0 h .019/.010, 23.0 h .012/.038. The image darkens past sunset, brightens
   1.7x into nautical twilight, then drops 5x by 22 h. Cause: the exposure Curve
   (`DayExposure.Table`, 5 from −3° to −6°, down to 1.3 at −12°) and the newer
   `PreExposureTable` (rising from −3°) both compensate in −3°..−9°.
2. **Low moonlight is gold**: at 21.4 h the moon (~7° up, reddened by the air)
   gives the grass a warm rim/glint that reads like a sunset from the other side
   (physically right colour, but the eye sees no colour then: Purkinje item).
3. **Night ground pitch black** with a low moon (23.0 h, ~14° up): ground mean
   0.012–0.017 with or without clouds, while the moonlit clouds are bright
   (`night-from-height.jpg`). Missing: the moonlit sky as ambient (open item
   "Night sky, rest") and the pre-exposure at −12°..−15°.
