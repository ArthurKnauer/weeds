# Sun shafts in shaft-friendly conditions; low-sun map vs the clouds (sky-todo 1b item 8)

No code changed. All 1600x900, `--sun-shafts=off --clouds=on --weather=hazy-summer`, the start
facing the sun (no `--yaw`). Effect = final image minus the same with `--ap-shadows=off` (8-bit luma).

## 1. Shaft-friendly poses

Sweep: `--sun=17|17.5|18,6,48` (27 / 22 / 17° high), `--cloud-coverage=0.35|0.45`, `--cloud-seed=1|2|3`,
`--pitch=8`, `shaft-ray` + `shaft-map` each. At 0.35 the camera mostly stands in the sun and the air
toward it is barely shadowed (ray mean 0–0.13); at 0.45 seeds 2 and 3 give clear radial shafts in
`shaft-ray` (sky rows: column-mean p95−p5 0.39–0.73, high-pass std 0.010–0.025).

Best pose (launch it, add `--ap-shadows=off` to compare):

    -- --windowed --sun-shafts=off --clouds=on --weather=hazy-summer --sun=18,6,48 --cloud-coverage=0.45 --cloud-seed=3 --pitch=8

Runners-up: `--sun=17.5,6,48 --cloud-coverage=0.45 --cloud-seed=2`, `--sun=17,6,48 --cloud-coverage=0.45 --cloud-seed=3`.

| pose | region | effect mean | column-mean p5/p95 | column high-pass std |
|---|---|---|---|---|
| 18h seed 3, pitch 8 | sky | −6.8 | −12.8 / −1.6 | 0.45 |
| | low sky | −7.6 | −15.1 / −3.0 | 0.75 |
| 17.5h seed 2 | sky | −6.8 | −18.6 / −0.1 | 0.27 |
| 17h seed 3 | sky | −6.6 | −18.3 / −1.4 | 0.56 |
| 18h seed 3, `--height=150 --pitch=5` | sky | −7.1 | −14.4 / −1.9 | 0.48 |
| 18h seed 3, pitch 17 | near horizon | −8.0 | −17.6 / −3.1 | 1.04 (max 48) |

Over the terrain the effect is ~0 (short rays). **Verdict:** the air holds real shafts (`shaft-pose-ray.jpg`),
but the final image shows a smooth darkening of the sky, varying by under 1/255 from column to column:
no visible bands (`shaft-pose-normal.jpg` vs `shaft-pose-noshadows.jpg`, `shaft-pose-diff-x6.jpg` = 128 + 6 × effect).
The loss is bounded by the shadowed in-scatter's share of the light, which is small at these poses.

## 2. Low-sun map vs the clouds

Golden hour `--sun=19,6,48 --cloud-seed=3 --pitch=7.8 --ap-shadows=off` (`golden-map-vs-clouds.jpg`:
clouds, `--clouds=off`, `shaft-map`). Clear sky = pixels within 10/255 of the cloudless image; view rays at
the sun's elevation (3–8°) cross the layer at the same slant as the map's.

| coverage | clear sky at 3–8° | at 8–15° | map lit (T > 0.5) |
|---|---|---|---|
| 0.4 | 52 % | 45 % | 72 % (mean T 0.72) |
| hazy default | 5 % | 6 % | 3 % (mean T 0.03) |

The map does not close the gaps (if anything it is more lit: `cloud_shadow_strength` 0.549 thins its
optical depth). The 93 % opaque map at golden hour is the clouds' own coverage, not texels, the
8×-thickness cap or blur. No fix.

## Recommendation

Not range or option 3 yet: both would sharpen or extend a signal of ~1/255 across columns. First find
why the shadowed in-scatter is so small a share of the sky here (`shaft-sky` at the best pose; haze
scattering vs the sky beyond 32 km), or accept a stylised gain.
