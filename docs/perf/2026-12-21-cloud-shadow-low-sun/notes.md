# Cloud shadows at a low sun: the horizon fade (2026-12-21)

SunshineClouds3 fades its cloud shadows towards a low sun:
`cloud_shadow_horizon_fade` (45°) scales the shadow strength by
`smoothstep(0, sin(fade), sin(elevation))`, baked into the map's optical
depth (`SunshineClouds3.gd`, `shadow.strength`), so our meadow shadows
(`cloud_sun()`) fade with it. Long evening shadows are physically right; the
question is whether the map can draw them. No default is changed here: the
images are for choosing.

## Why the addon fades

1. **Its own screen-space shadows** darken the whole pixel, sky light
   included. At a low sun most light is sky light, so dimming it all looks
   wrong; fading hides that. Ours dim only the sun term, so this reason does
   not apply to the meadow.
2. **March length cap**: the map marches `thickness / sin(elevation)`, capped
   at 8 × the layer thickness (5 km layer, 2-7 km) "or a low sun would march
   hundreds of km". Below asin(1/8) = 7.2° the march stops before the layer
   top: the shadows get lighter and lose their upper cloud parts.
3. **Texel stretch**: the map is square in light space (80 km / 512 = 156 m
   texels); on the ground a texel stretches along the sun by 1/sin(elev.):
   650 m at 14° (golden hour), 1.6 km at 5.5°, 9 km at 1°. With 32 march
   steps over 40 km (1.25 km steps) the edges also get coarser.
4. **Not the extent**: the map is centred on the camera in light space and
   each texel marches the clouds' world density along the sun, so clouds
   20-75 km away (the offset of a 2-7 km layer at 5.5°) still cast onto the
   meadow: nothing is cut off by `cloud_shadow_extent` (80 km), so no larger
   extent was tried.

Sun elevation: golden hour (default, 18.5 h, June, 52° N) about 14°;
`--sun=19.5,6,52` ("low") about 5.5°. Fade factor at 14°: 45° → 0.27,
20° → 0.78, 10° and 5° → 1. At 5.5°: 45° → 0.03, 20° → 0.20, 10° → 0.66,
5° → 1.

## Images

`fade<deg>-<view>.png`, 1600x900, `--volumetric3=cloud_shadow_horizon_fade=<deg>`
(PNGs local only). Views: `golden` = the default view (towards the sun),
`golden-away` = `--yaw=270 --pitch=-8` (sun behind), `low` / `low-away` the
same with `--sun=19.5,6,52`.

Pixels differing from fade 45:

| view | 20° | 10° | 5° |
|---|---|---|---|
| golden | 20.7 % | 20.7 % | 20.7 % |
| golden-away | 44.6 % | 44.6 % | 44.6 % |
| low | 53.0 % | 53.5 % | 53.6 % |
| low-away | 67.0 % | 67.4 % | 67.4 % |

(RMSE golden 0.001-0.002: the differing pixels change by a level or two.)

- **golden**: all four look the same. The view towards the sun lies in sun
  at this moment; looking away, the foreground is already in a cloud's
  shadow at 45°: a thick cloud's slant path is so opaque that even 0.27 of
  the strength passes our softness threshold. The fade only thins the
  cloud edges a little here.
- **low**: 45° leaves the meadow fully lit under a heavy sky (factor 0.03),
  20° shows faint shadows, 10° and 5° look alike: the foreground in shadow,
  a lit hill in the distance, a plausible late-evening look. No streaks or
  blocks from the texel stretch at this elevation.

## Recommendation

**10°**: full shadows down to 10° (golden hour unchanged at full strength,
the late evening gets its shadows), then fading out to the horizon, which
also covers the range where the march cap (below 7.2°) and the texel
stretch would start to show. 5° looks the same at 5.5° but keeps the
clipped shadows between 2° and 7°. No cost difference: the fade only scales
the strength. Changing it is one line: `["cloud_shadow_horizon_fade"] = 10f` in
`VolumetricClouds3.OurDefaults` (the addon's own default is 45°). Note the addon's screen-space mode (when our
meadow shadows are off in the menu) would then darken low-sun sky light
more.
