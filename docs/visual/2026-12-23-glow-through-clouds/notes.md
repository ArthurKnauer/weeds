# Sun and moon glowing through clouds (2026-12-23)

Reported: "moon and sun are visible through clouds, at least their screen space glow effect is". It was a round, soft spot about 10° wide on
dark, opaque cloud in front of either. RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`, camera aimed at the disk, clouds not drifting.

Poses (June or as given, 52° N; coverage, seed): sun-thin 13 h, .65, 5; sun-medium 17 h, .65, 12; sun-edge 17 h, .581, 94; sun-thick542 17 h, .65, 542;
sun-thick496 13 h, .67, 496; sun-low 19.3 h, .65, 9; moon-thin / -medium / -thick542 / -thick496 March 23 h, .65 / .65 / .65 / .67, seeds 3 / 8 / 542 / 496;
moon-thick2 December 19.5 h, .65, 2. `-eye-`: eye adaptation on. The clouds let .35 / .05 of the disk through at sun-thin / -medium, .31 / .10 for the
moon, nothing at sun-edge and the thick ones (the march counts 98 % as opaque).

## Where it came from

HDR luminance (before the tonemap) in the middle (0-0.5°) over that at 7-11°, one contributor switched off at a time:

| | sun-thick542 | moon-thick2 |
|---|---|---|
| all | .370 / .201 = +.169 | .081 / .048 = +.033 |
| without the clouds' backlit glow | .143 / .129 = +.014 | .037 / .034 = +.003 |
| without the haze | .286 / .140 = +.146 | .068 / .035 = +.033 |
| without the haze and the glow | .056 / .064 = none | .020 / .019 = +.001 |
| without the screen-space shafts | .356 / .199 = +.157 | the same as all |
| without the bloom | .371 / .199 = +.172 | the same as all |
| without the disk | .371 / .201 = +.170 | the same as all |

- **The clouds' backlit glow, about 90 %** (`backlit_glow`, FableFlight's `cloud_glow`). Its slow term falls only as 1 / (1 + 0.3 tau) with the depth
  toward the light but kept a sharp forward phase (g 0.85), so any thickness of cloud showed the light's place.
- **The haze in front, about 10 %** (sun; within the noise of this split for the moon). The clouds' shadows have strength 0.85, so 15 % of the direct light stayed in shadowed air, with
  the haze's full forward peak.
- **Shafts** put .013 on top at sun-thick542 (they gather sky above 0.3, which the spot was). **Bloom 0** there: nothing reaches its threshold of 1.2.
- **Disk 0.** It is composited under the clouds before bloom and shafts, so both already see it dimmed. In thin and medium cloud bloom and shafts do add
  a lot (sun-medium 27.3 in all, 21.8 without bloom, 25.2 without shafts, 26.7 without the disk, 13.6 without the backlit glow), spreading light that did come through.

## Fix

- `cloud_backlit_glow()` (`shaders/cloud_light.gdshaderinc`, called by the raymarch): the slow term loses its peak with depth, down to an even
  spread; past an optical depth of about 12 the other two terms' peaks go faster too. At depth 0 it is the old formula.
- `aerial_cloud_sun()` (`shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc`): the 15 % left in shadowed air came through the cloud, so it scatters
  without the forward peak (`aerial_shadowed_phase()`), for sun and moon. Where the phase is under the even one it stays as it was.

## Before and after

HDR luminance over angle from the disk, before bloom and shafts, before -> after:

| | 0-0.5° | 2-4° | 4-7° | 7-11° | 11-17° |
|---|---|---|---|---|---|
| sun-thick542 | .355 -> .095 | .319 -> .094 | .255 -> .093 | .198 -> .099 | .168 -> .115 |
| sun-thick496 | .382 -> .128 | .343 -> .125 | .276 -> .122 | .209 -> .119 | .163 -> .117 |
| moon-thick496 | .102 -> .042 | .092 -> .040 | .075 -> .038 | .059 -> .037 | .058 -> .046 |
| moon-thick2 | .085 -> .025 | .077 -> .025 | .062 -> .025 | .047 -> .025 | .037 -> .026 |
| sun-edge | 3.77 -> 2.56 | 3.85 -> 2.92 | 4.69 -> 4.18 | 2.67 -> 2.44 | 1.87 -> 1.78 |
| sun-medium | 20.3 -> 19.7 | 12.6 -> 12.0 | 7.24 -> 6.89 | 2.80 -> 2.63 | 1.25 -> 1.18 |
| sun-thin | 42.5 -> 42.4 | 15.8 -> 15.7 | 8.46 -> 8.32 | 2.98 -> 2.85 | 1.83 -> 1.77 |
| moon-medium | 4.09 -> 3.88 | 1.19 -> 1.10 | .484 -> .444 | .183 -> .168 | .107 -> .100 |
| moon-thin | 9.37 -> 9.34 | 3.84 -> 3.75 | 2.71 -> 2.63 | 1.00 -> .95 | .317 -> .295 |

Profile across the disk, final image, pixels from it (10.8 per degree):

| | -150 | -100 | -60 | -30 | 0 | 30 | 60 | 100 | 150 |
|---|---|---|---|---|---|---|---|---|---|
| sun-thick542 before | .193 | .202 | .265 | .335 | .370 | .333 | .263 | .192 | .147 |
| after | .141 | .102 | .094 | .096 | .096 | .096 | .095 | .092 | .095 |
| moon-thick2 before | .042 | .049 | .062 | .074 | .081 | .074 | .061 | .047 | .038 |
| after | .032 | .030 | .029 | .029 | .029 | .029 | .029 | .028 | .028 |

8-bit luma in the middle: sun-thick542 160 -> 81 (eye adaptation on 141 -> 66), sun-thick496 162 -> 97 (185 -> 122), moon-thick496 82 -> 47 (85 -> 52),
moon-thick2 73 -> 32 (54 -> 21).

**Other cloud:** the cloud in the old spot is now as dark as the cloud around it. More than 30° from the light the picture's mean falls by 0.1 to 1.7 of 255.
Looking away from the sun the mean HDR change is -0.02 %, at right angles to it -0.3 % (17 h) and -0.1 % (19.3 h).

**Clear view:** with clouds off, 0 px differ in the HDR image (sun 17 h and 19.3 h, moon, away, sideways). With clouds on at coverage 0: 0 px in the
screenshots; in HDR 12 px differ by one half-float step at 19.3 h, none in the other two.

**Stars and Milky Way** are composited under the clouds as before (not changed). Turning the star field behind coverage 1 on a moonless night changed 173 000 of
1.44 M px, by at most .037 where a clear sky's change is up to 22.6; not traced further, so whether those px are all thin cloud is not shown.

## In motion

8-bit luma within 20 px of the disk, every frame, old -> new. Largest step between frames: turning past sun-thick542 at 6°/s .48 -> .20; cloud passing at
400 m/s (50 times the real drift) sun .10 -> .18, moon 1.51 -> 1.90 as it comes clear; largest back-and-forth between frames .09. No flicker or popping seen in these
numbers; the clouds' history and interlace are untouched. Frozen: 30 frames identical.

## Cost

`--bench=5 --bench-quick --clouds=on`, GPU ms, two runs each: without grass 3.393 / 3.392 -> 3.399 / 3.395, grass .504 / .505 -> .502 / .503 (budget .52, OK),
haze froxels .063 -> .064. Within the noise.

## Tests

- Unit test "The glow of a backlit cloud" (C# and shader agree). New smoke step `glow`: sun and moon behind opaque cloud, no brighter than the cloud 8-12° beside them,
  and the same without the disk. With the old shaders it fails (sun 158.7 against 120.6); now sun 81.4 against 84.8, moon 32.5 against 33.3.
- 179 unit tests passed; smoke steps `glow` and `time` passed. The other smoke steps were not run.
- Godot's importer does not notice a change in an include: after editing only `cloud_light.gdshaderinc`, delete
  `.godot/imported/SunshineClouds3Raymarch.glsl-*` and run `--headless --import`, or the old raymarch keeps running.
