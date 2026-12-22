# Moonless nights, clouds in the camera's exposure, long sun path switch (2026-12-22/23)

Follows `2026-12-22-exposure-adaptation` and `2026-12-22-milky-way`. RX 6800, 1600x900, `--windowed --background
--fixed-fps 60`, month 6, latitude 52, yaw 140, pitch -10 unless said. "Before" is f8f19bb. PNGs local; JPEGs committed.
The user's Godot editor was open during the benches.

## 1. Dark adaptation and starlight

- **Gain** (`DayExposure.DarkAdaptation`), a factor of the pre-exposure (so ambient, lights, sky and clouds take it
  once, and the Purkinje shift divides it out again): follows the light on the grass, twilight + moon + the moon's sky +
  stars, against the light the night's table was made for (a full moon as high as the sun is low). 1 under any full moon,
  20 under the stars alone; never so much that less light looks brighter.
- Light sources: the scene's own moon light (`SceneSettings.MoonGroundLux`, from `PhysicalMoon`); twilight from
  `SkyLuxTable`, the model's sky light, tested against the GPU LUTs (within 10 %).
- `TwilightOnGrass` 3: the last twilight stands on the horizon, which upright grass faces. Without it a moonless June night
  came out twice as bright as a moonlit one. The 3 is an estimate from the diffuse-light view, not a measurement of its own.
- **Starlight 0.8 millilux**: natural reference of the US National Park Service's Night Skies metrics guide; clear nights
  measure 0.6 to 0.9 (arXiv 1807.10593). As an even sky it is 1.52e-8 of the scene's units, against 1.34e-8 for the glow the
  sky shader draws. Godot's ambient already had that glow; the grass's sky colour, the clouds and the far ground did not.
  Now all take `atmo_starlight`; the visible sky keeps its own. The far clouds' haze stays without it (`AirLight`), as they
  glowed against a horizon where the drawn sky has no light left.
- **Moonrise**: the moon's sky lit the haze and the grass only once its disk was up. By night it now always does
  (`NightMoonWeight`), +0.02 ms on moonless nights.

Mean sRGB, ground = rows 60-89 %, sky = top 20 %, this part alone:

| pose | ground | sky | difference (of 255) |
|---|---|---|---|
| 13 h, golden hour | .163, .194 same | same | max 1 in < .001 % of pixels |
| sunset 20.2 h | .094 same | same | max 1, .002 % |
| 21.4 h | .041 same | same | max 1, .3 % |
| 23 h, full moon | .0255 -> .0258 | .0724 -> .0726 | max 1, 22 % (the starlight) |
| 23 h, no moon | 0 -> .024 | 0 -> .009 | |
| December midnight, no moon | 0 -> .009 | 0 -> .012 | |
| Milky Way, no moon or clouds | 0 -> .017 | 0 -> .068 | |

`--dark-adaptation=0 --moon=0` at 23 h: max 1 from before. Moonless June evening, ground: 21 h .042, 21.7 .037, 22 .037,
22.3 .025, 22.6 .019, 23 .024, 23.9 .008. (Full moon: 22 h .039, 22.6 .027, 23 .026, 23.9 .026.)

**No pops:** a waning moon (age 18 days) rising in a December night at 2 minutes a day, 800 frames: ground and sky means
move at most .054 of 255 levels a frame. Unit test: every minute of a day, 5 months, 4 latitudes, 8 moon ages: the gain never moves
faster than the light, and is exactly 1 all night under every full moon.

## 2. Clouds and haze take the camera's exposure

Godot puts the exposure multiplier into lights, sky and emission, not into `FOG` or what a compositor effect writes. Now
`own_radiance_exposure` (multiplier ^ amount) scales the haze's in-scatter (`haze.gdshaderinc`) and, in the clouds'
resolve, the clouds with their haze (`meadow_exposure`). The addon's sky panorama is off here, so the clouds feed no
ambient light and nothing is counted twice. The Purkinje shift now also reads the clouds at their right luminance.

- **Checked against a reference:** at 23 h the same total exposure can be had without the camera's multiplier
  (`--exposure=1 --night-brightness=3.2`), where nothing can be left out. Sky band with clouds: reference .1334, now .1334,
  before .0726. With the long sun path .1234 / .1234 / .0684.
- **0 = before**, pixel-identical in six poses (day, golden hour, 20.2, 21.4, 23 h with and without a moon).

| pose | sky before -> after | max difference |
|---|---|---|
| 13 h (1.1x) | .636 -> .650 | 8 |
| golden hour 18.5 h | .415 -> .465 | 30 |
| sunset 20.2 h | .218 -> .324 | 88 |
| 21.4 h | .086 -> .130 | 54 |
| 23 h, full moon | .073 -> .133 | 89 |

**The full-moon night therefore has brighter clouds than before**; its ground and open sky are the same.
`sunset-sweep.jpg`: 18.5, 19.5, 20.2, 20.8 h (rows); march before, after, long sun path before, after.

**Eye adaptation:** the clouds meter brighter, so its key follows (`CloudKeyTable`, `StarlitKey`). Level view, off -> on, mean of
the largest channel: 23 h .0302 -> .0305, 21.4 h .0313 -> .0315, 20.5 h .0322 -> .0329, 19.5 h .224 -> .218, 16 h .369 -> .365,
13 h .369 -> .335 (as it was: .358 -> .332). Without a moon it is a compromise: a clear starry sky closes a little
(.0069 -> .0048), a cloudy December night is neutral, a cloudy June one opens to nearly 2x.

## 3. Long sun path

F7, Sky, Clouds: quality and cost: "long sun path (low-sun shadows)" = `--volumetric3=light_cache=true`. Off by default.

## Cost (`--bench=5 --bench-quick`, two runs, ms)

| | before | after |
|---|---|---|
| day, frame / without grass | 1.659 1.658 / 1.188 1.185 | 1.659 1.661 / 1.184 1.187 |
| day with clouds | 3.751 3.758 / 3.247 3.254 | 3.755 3.752 / 3.250 3.250 |
| 23 h, no moon (part 1 only) | 1.571 1.572 / 1.013 1.014 | 1.593 1.599 / 1.031 1.039 |

Day: 0. Moonless night: +.02 to .03. Grass budget OK by day (.47, with clouds .50, of .52); at 23 h the grass is over it before and
after alike (.56), as noted before for this pose.

## Tests

Unit tests 161 passed. Smoke steps `time` and `lighting` pass. `tuning` fails at "closing the tuning panel must give
back mouse look" with `--background`, which never captures the mouse; f8f19bb fails there too. So the end of that step is not
checked: it needs a run without `--background`.

## Limits

- The moon's age has no F7 row or menu entry: `--moon=<days>` only (0 new). At the default full moon the dark adaptation
  never acts.
- Godot still counts the multiplier twice in the sky's ambient light on the ground.
- Deep moonless nights are dim (.009). `--starlight=4` gives .098.
