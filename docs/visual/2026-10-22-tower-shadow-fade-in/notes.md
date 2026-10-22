# Tower shadows: a short fade-in instead of half the occluder's width

## What changed

A tower's shadow builds up with the distance `t` towards the sun from the
occluder's flat card plane (the "depth ramp" in `six_way_sun_through`,
`shaders/sky.gdshader`). It was full only at **half the occluder's width**
(2–11 km for towers at 0.4–2× scale), so a tower a few km behind another
got a faint shadow and kept its silver lining. Clouds are nearly opaque
within a few hundred metres: the ramp now only hides the straight line
where the plane cuts another tower, over **`TowerShadowFadeIn`, 500 m**
(F7 → Sky → "More towers" → shadow fade-in, `--tower-shadow-fade-in=M`,
uniform `six_way_shadow_fade_in`).

The shading view "cloud shadow depth" stripes the part still fading in.

## Images (1600x900, `--fixed-fps 60`)

- `repro-*`: the user's saved tuning, `--sun=17.2,6,52 --tower-count=9
  --tower-shadow-softness=0`; `scene`, `light` (`--shading-view=cloud-light`),
  `depth` (`--shading-view=cloud-shadow-depth`).
- `default-*`: the default view.
- `repro-compare.jpg`: scene before, after, depth view after.
  `default-zoom.jpg`: before, after, depth view after (centre right).

| pair | pixels differing |
|---|---|
| repro-scene | 2 516 |
| repro-light | 1 301 |
| repro-depth | 4 126 |
| default | 12 680 |

All differences are tower shadows getting stronger where the shading tower
stands 0.5 km or more (but less than half its width) towards the sun: the
top of the right tower in the repro is now as dark as its lower shadow, and
in the default view the rims inside the front towers' shadows no longer
glow. No straight cut lines seen.
