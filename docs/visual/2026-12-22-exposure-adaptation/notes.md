# Evening exposure and eye adaptation (2026-12-22)

Follows problems 1 and 3 of `2026-12-22-twilight-low-sun`. Month 6, latitude 52, full moon, yaw 140, pitch −10,
clouds on, 1600x900, `--windowed --background --fixed-fps 60`. PNGs local; JPEG montages committed.
A Godot process of the user's (no launch options) was open all the while; the bench noise was as usual.

## 1. One gain at a time in twilight

**What the two tables were for.** `DayExposure.Table` set the camera's exposure multiplier; `PreExposureTable`
scales the lights and sky LUTs. The pre-exposure has a precision reason (moonlight is 1/400 000 of the sun, below
half-float range unscaled) but was also the look: nothing divided it out again. Both moved from −3° to −12°.

**Root cause, a third factor.** Godot 4.8 does not apply the multiplier evenly (read in the 4.8-stable source,
checked with pairs of `--exposure` / pre-exposure at the same product):
- twice in the sky's ambient light and reflections: `render_forward_clustered.cpp` puts it in
  `sky_brightness_multiplier`, which `SkyRD::update_radiance_buffers` bakes into the radiance map, and
  `IBL_exposure_normalization` (`render_scene_data_rd.cpp`) applies it again, as `baked_exposure` holds only the
  luminance multiplier. 23 h at the same product, multiplier 1.3 → 5.2: sky identical, ground .028 → .076;
- once in lights, the sky and emission;
- not at all in the clouds and in the haze's in-scatter (custom `FOG`), which write radiance themselves
  (13 h, multiplier 1 → 3: the clouds barely change).

So the sky-lit ground went with multiplier² × pre-exposure: × 25 at −3°..−6° (the rise), × 1.7 by −12° (the drop and
the black night). The project's contrast of 1.1 then clips everything under sRGB ~.045 to black.

**Change.** By day the camera's multiplier moves (table unchanged from 0° up); from the horizon down it stands at
3.2 and only the pre-exposure moves. That scales everything alike, so ground, sky and clouds keep sunset's balance.
Its knots are the wanted ground brightness over the model's sky light (GPU LUTs, full moon). New: `NightBrightness`
(F7 Sky, `--night-brightness=`), × the night, in full from −12°.

Mean sRGB, ground = rows 60–89 % (above the HUD's key hints, which added ~.012 to earlier notes' night ground), sky = top 20 %:

| h | sun | ground before | after | sky before | after | ground linear before | after |
|---|---|---|---|---|---|---|---|
| 19.5 | 5.5° | .133 | .133 | .394 | .394 | .0368 | .0368 |
| 20.0 | 1.7° | .103 | .103 | .284 | .284 | .0223 | .0223 |
| 20.25 | −0.1° | .084 | .083 | .150 | .153 | .0142 | .0142 |
| 20.5 | −1.9° | .042 | .054 | .078 | .116 | .0053 | .0073 |
| 20.75 | −3.5° | .032 | .045 | .063 | .115 | .0038 | .0058 |
| 21.0 | −5.0° | **.085** | .042 | **.110** | .106 | **.0138** | .0055 |
| 21.4 | −7.3° | **.088** | .041 | .108 | .086 | **.0117** | .0042 |
| 21.7 | −8.9° | .048 | .038 | .087 | .075 | .0042 | .0030 |
| 22.0 | −10.3° | .004 | .039 | .018 | .056 | .0002 | .0028 |
| 22.5 | −12.2° | .000 | .027 | .030 | .072 | .0000 | .0015 |
| 23.0 | −13.5° | .002 | .026 | .063 | .072 | .0001 | .0014 |
| 23.9 | −14.7° | .014 | .026 | .171 | .091 | .0008 | .0015 |

The ground falls all evening (its linear luminance strictly until 23 h; the .001 sRGB step at 22 h is the hue turning
blue). The sky band dips at 22 h and comes back by ~.02–.035: the rising moon lights the clouds and nears this view.
Daytime: 13 h, 19.5 h and 20.0 h are pixel-identical to before.

`evening-before-after.jpg` (before left), `night23-choices.jpg` (night brightness 0.7 / 1 / 1.4: ground .012 / .026 / .044).

**Winter.** The night's gain is lower than before (5.1e4 in all against 7.8e4), but the ambient counts more. December
midnight (moon 61° up): ground .047 → about .06, sky .279 → about .14 (measured one iteration before the final knots).

**A new moon's night stays black**: the scene has no starlight or airglow on the ground, and the curve follows the sun only.

**Purkinje shift.** It divides by pre-exposure × multiplier, so lights and sky convert right at any split (the 23 h
sky above is identical at multiplier 1.3 and 5.2). The sky-lit ground reads too bright by the multiplier Godot counts
twice: ×~4 at 21.4 h and ×1.3 at 23.0 h before, ×3.2 now. Rods' share computed for 10 % grass in sky light: 21.4 h .46 → .51
(.78 without the error), 23.0 h 1 → 1. So the strength hardly changes.

**Tests** (`tests/TestRunner.Exposure.cs`): from sunset to −13° the model's sky light × the curve never rises more than
4 % (ripple between knots) over its lowest value, never drops more than 14 % per 0.2°, and ends at 15–40 % of
sunset; camera and pre-exposure never move together. The old tables, in the same model, rose 2.3x between −3° and −5°
even without the double count.
