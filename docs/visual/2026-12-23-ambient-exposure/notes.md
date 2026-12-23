# The camera's exposure counts once in the sky's ambient light (2026-12-23)

Follows the seam in `2026-12-23-haze-check` and the finding in `2026-12-22-exposure-adaptation`. RX 6800, 1600x900,
`--fixed-fps 60 -- --windowed --background`. PNG pairs local, JPEGs committed (before left, after right). "Before" is 9eefb12.

## Cause and fix

Godot 4.8-stable (read again in its source): `render_forward_clustered.cpp` multiplies the sky by the exposure as it is drawn into
the radiance map, `render_scene_data_rd.cpp` multiplies by it again where a surface reads the map, as `sky.cpp` stores only
the luminance multiplier as `baked_exposure`. So sky light and reflections on surfaces went with multiplier², the sky's own far ground
with multiplier.

`shaders/sky.gdshader` divides one out in the cubemap pass (new global `camera_exposure`, from `SceneSettings.CameraExposure`: the
attributes Godot renders with). The map no longer depends on the multiplier, so one that moves before the map is
redrawn is still right.

## Rebalance

With the fix alone the sky is pixel-identical in brightness and the meadow falls (`fix alone` below). `DayExposure`:

- `PreExposureTable` × 2.2 (night) to 2.8 (−2° to −10°), and it now starts above the horizon: 2.19 at 0°, 1.72 at 2°, 1.42 at 5.5°,
  1.1 at 12°, 1 from 20° up. The camera's table is unchanged, so `--cloud-haze-exposure` keeps its range (0: clouds 3.2x darker than the sky).
- `MaxDarkAdaptation` 20 → 26 and its curve a little straighter (.78/.22, was .675/.325), so less light still never looks brighter:
  a starlit meadow is lit by the sky alone and lost the most.
- Eye adaptation's `KeyTable` measured again: a level view keeps the gain it had (table below).
- Not needed any more: the rule that only one of the two gains moves at a time (test changed: monotonic, no jumps).

Mean sRGB; ground = rows 60-89 %, sky = top 20 %; June, latitude 52, yaw 140, pitch -10, full moon; clipped = pixels ≥ .98:

| h | sun | ground before | fix alone | after | sky before | after | clipped before | after |
|---|---|---|---|---|---|---|---|---|
| 13 | 59° | .163 | .156 | .156 | .651 | .651 | 0 % | 0 % |
| 18.5 | 13° | .133 | .111 | .119 | .547 | .564 | .4 | .5 |
| 19.5 | 5° | .133 | .089 | .124 | .486 | .566 | .3 | .9 |
| 20.0 | 1.5° | .103 | .043 | .085 | .407 | .542 | .4 | 2.5 |
| 20.25 | 0° | .083 | .023 | .071 | .324 | .505 | .4 | 3.6 |
| 20.5 | −2° | .054 | .007 | .052 | .177 | .355 | 0 | .5 |
| 20.75 | −3.5° | .045 | .005 | .045 | .160 | .331 | 0 | 0 |
| 21.0 | −5° | .042 | .005 | .042 | .151 | .318 | 0 | 0 |
| 21.4 | −7.5° | .041 | .004 | .043 | .130 | .288 | 0 | 0 |
| 21.7 | −9° | .038 | .004 | .038 | .120 | .274 | 0 | 0 |
| 22.0 | −10° | .039 | .006 | .039 | .097 | .234 | 0 | 0 |
| 22.5 | −12° | .027 | .004 | .026 | .128 | .252 | 0 | 0 |
| 23.0 | −13.5° | .026 | .006 | .026 | .137 | .248 | 0 | 0 |
| 23.9 | −15° | .026 | .008 | .028 | .170 | .291 | 0 | 0 |
| 23, no moon | | .024 | .002 | .021 | .010 | .056 | 0 | 0 |
| December 23.9, no moon | | .009 | .000 | .010 | .014 | .074 | 0 | 0 |
| December 23.9, full moon | | .060 | .019 | .062 | .233 | .377 | 0 | 0 |

**The trade-off.** Meadow and sky cannot both stay: the old ratio was the error. From −2° down the meadow is held and the sky is about
twice as bright on screen (2.2 to 2.8x in light). From sunset up to 20° the gain is a compromise: holding the meadow fully at sunset
takes about 8.2x in all instead of 7x and clips about 4.5 % of the picture, with pale clouds. `sunset-choices.jpg` (20.25 h): before, fix alone,
chosen (7x), 10x. Moonlit and sunlit blades stand out more from the shade between them (same mean, more contrast).

**By day** the change is the multiplier's share of the sky light: noon −4 % (max 4 of 255, mean 1.0), nothing hidden. At golden hour the
fix alone takes 17 % off the ground; with the 1.1x it is −11 %, the sky +3 % (max 11 of 255, mean 3.7).

## Seam at 2.4 km

Luminance just inside the ring over just outside, linear, clouds and Purkinje off (temporary switch, removed); before = the double count,
after = without it:

| | noon | golden | dusk | full moon | moonless |
|---|---|---|---|---|---|
| 150 m | .88 → .87 | 1.02 → .95 | 2.15 → .89 | 1.19 → .91 | 3.84 → 1.42 |
| 1500 m | .76 → .76 | 1.11 → 1.00 | 2.41 → 1.00 | .93 → .69 | 3.25 → 1.04 |

Eye height: hills hide the edge at this place, nothing to measure. The rest:

- **Direct light**, .7 to .9 under a high sun or a full moon: the ring's relief takes less direct light than the flat plane. By day as before; under a
  full moon the double ambient used to hide it, so from 1500 m that edge is **plainer than before**.
- **150 m, moonless, 1.42:** cause not traced. The terrain has a sheen at grazing angles that the plane lacks (a guess); in the picture it is near black.
- The mottling stops at the ring, as noted before.

## What relied on it

- **Purkinje shift:** unchanged code; it divides by pre-exposure × multiplier, now right for the sky-lit ground too, which read 3.2x too
  bright. The rods take over earlier: at 21.4 h the meadow is greyer and bluer (`evening-before-after.jpg`, 4th row).
- **`--exposure=`:** `1` at noon is pixel-identical; at golden hour it now includes the pre-exposure (1.1x, ground .079 → .085). `auto`: same means.
- **Cloud and haze exposure 0:** ground as with 1; clouds rise with the pre-exposure (sky band at 20.25 h .214 → .360, 23 h .075 → .154), still 3.2x under the sky.
- **Moon's age**, December 23.9 h, ground: 0 and 3 days .009 → .010, 7.4 days .010 → .011, 11 days .004 → .006, full .060 → .062.
  A gibbous moon behind this view showing less than no moon was so before; not looked into.
- **Starlight 4:** .098 → .096. **Dark adaptation 0**, no moon: black as before.
- **Boulders:** ground band golden .199 → .212, dusk .043 → .040, full moon .042 → .044. Flowers and cards take the same ambient; seen in the meadow
  pictures only.
- **Eye adaptation**, gain for a level view at 1080 lines, range opened to 2 stops, before → after: 13 h .84 → .84, 16 h .96 → .97, 18.5 h 1.00 → 1.00,
  19.5 h .91 → .90, 20 h .47 → .48, 20.5 h .89 → .88, 21.4 h .94 → .94, 23 h .96 → .96; no moon, June 1.48 → 1.99 (the default range
  stops at 1.52), December 1.15 → 1.16; December full moon .52 → .52. (After measured before the dark adaptation's curve was straightened.)

## Cost (`--bench=5 --bench-quick`, two runs, GPU ms)

| | before | after |
|---|---|---|
| frame with grass | 1.659 / 1.658 | 1.658 / 1.658 |
| without grass | 1.181 / 1.182 | 1.182 / 1.184 |
| grass (budget 0.52, OK) | .478 / .476 | .476 / .474 |

## Tests

New, rendered: a white matt floor and a metal one under the scene's sky at multipliers 1, 2 and 3.2, at 13, 20.5 and 23 h: both scale once (2 %), and
the matt floor matches the far ground's sky light (5 % by day, 1 % at dusk, 20 % at 23 h, where Godot's blurred map spreads the
last twilight; limits 10 % and 25 %). Without the division it fails (4x at multiplier 2). Unit tests 172 passed; smoke steps `time` and
`lighting` passed (with `--background`).
