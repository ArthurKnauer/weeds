# Hillaire steps 7-8: aerial perspective and its cloud shadows (2026-12-22)

With `--sky=hillaire` the scene's haze is the physical sky's aerial perspective
(docs/hillaire-sky-plan.md steps 7-8): 32 × 32 × 32 froxels over the view, 0-32 km in
squared slices, rebuilt every frame, with the valley mist and the clouds' shadows.
`--sky=old` (the default) is unchanged: all five plan poses are pixel-identical to step 6's
`-old` screenshots (AE 0).

All shots: `--fixed-fps 60 -- --windowed --background --clouds=on --sky=old|hillaire` plus

| pose | flags |
|---|---|
| noon | `--sun=13,6,48` |
| golden | `--sun=19,6,48` |
| sunset | `--sun=19.7,6,48` |
| horizon-golden | `--sun=19,6,48 --pitch=2` |
| height150-golden | `--sun=19,6,48 --height=150` |
| far-noon | `--sun=13,6,48 --height=60 --pitch=-4` (over the far ring to the horizon) |
| shafts-sunset | `--sun=19.5,6,48 --pitch=6` (low sun through the clouds) |

`<pose>-old-vs-hillaire.jpg` (committed) is old left, Hillaire right.
`height150-golden-apshadow-off-vs-on.jpg`: Hillaire with `--ap-shadows=off` left, on right.

## Mean luminance (linear mean of the PNG)

| pose | old | hillaire |
|---|---|---|
| noon | 0.202 | 0.183 |
| golden | 0.228 | 0.142 |
| sunset | 0.192 | 0.053 |
| horizon-golden | 0.232 | 0.143 |
| height150-golden | 0.332 | 0.158 |
| far-noon | 0.275 | 0.201 |
| shafts-sunset | 0.220 | 0.078 |

The physical air is far clearer than the hand-tuned haze (0.0016 /m with a 60 m scale height,
about a 600 m visibility at the ground): sebh's Mie at turbidity 2 is 8e-3 /km, Rayleigh 5.8-33e-3 /km.
So the hazed old frames were lifted by the milky haze; Hillaire's are darker and more saturated,
most at low sun (exposure over the day is step 10).

## Look per pose

- **noon:** a clear, saturated meadow; the far hills (2.4 km) take a faint blue, the clouds
  keep their contrast. No milky band at the horizon.
- **golden / horizon-golden:** warm forward scatter toward the sun (Mie phase in the froxels,
  replacing the old glow lobes), the meadow mostly clear.
- **sunset:** much darker than the old (the sun near the horizon is mostly extinguished; sky light
  only): step 10.
- **far-noon:** the ring's edge goes slightly blue; past it, below the horizon, the sky draws the
  meadow continued as a ground plane through the aerial perspective, hazing into the sky at the horizon.
- **height150-golden (the seam):** see below.
- **shafts-sunset:** the screen-space sun shafts still dominate; the AP's own shafts are faint at eye
  height (the sun's light through 1-2 km of near-ground air at 1° is small against multiple scattering).

## Seam verdict at height150

The **horizon itself has no seam**: below the horizon the sky is the meadow plane (world y 0, past
the far ring) through the same froxels, and toward the horizon the distance grows to tens of km, so it
fades continuously into the sky above it (checked pixel-wise: the rows next to the horizon approach the
sky's colour). **A brightness step remains at the far ring's edge (2.4 km):** the band between the ring
and the horizon (the virtual meadow, `atmo_ground_radiance` = sky-material ground albedo × the model's
sun and sky light) is darker than the rendered terrain at the edge (sRGB ~27 vs ~65 at golden, toward the
sun, where the grass is backlit). The old sky hid it under its dense haze; with thin physical air the
ground shows. Fix options (not done, a look decision): a far ring to a few tens of km, or a ground
albedo measured from the far terrain for `atmo_ground_radiance`.

## Cloud shadows in the aerial perspective (step 8)

`height150-golden-apshadow-off-vs-on.jpg`: the shafts are there and follow the clouds: the difference
image shows streaks fanning from the sun over the far ground and the band below the horizon (max 69/255
in the band). At eye height (`shafts-sunset`, `--ap-shadows=off` vs on) the difference is at most 1/255:
the near air is too thin to show them. Verdict: physically right, visible from height and over distance,
invisible at eye height; the screen-space shafts (`shafts`) stay useful for the eye-height look (the
user decides).

## Parity (unit tests)

Froxel (column 16, 16, sun 20°) vs `Atmosphere.AerialPerspective` (400 steps):

| distance | in-scatter error | T GPU / C# |
|---|---|---|
| 0.9 km | 1.2 % | 0.9756 / 0.9759 |
| 4.9 km | 0.3 % | 0.8867 / 0.8869 |
| 20.3 km | 0.1 % | 0.6577 / 0.6578 |
| 0.9 km, mist (ceiling 50 m, 5 /km) | 2.4 % | 0.0928 / 0.0928 |
| 4.9 km, mist | 2.8 % | 0.0844 / 0.0843 |

A fully shadowing cloud map leaves exactly the multiple scattering (0.0016 / 0.0075 / 0.0236 vs the
C# MS-only value; lit 0.0036 / 0.019 / 0.064) and the same transmittance. 125 tests pass, including
`CloudHazeSharesSceneHaze`.

## Bench

`--fixed-fps 60 --disable-vsync -- --windowed --background --clouds=on --bench=5`, RX 6800, two runs each.
Before = 8c96aa3, after = this commit.

| | before | after |
|---|---|---|
| grass cost, `--sky=old` (`--bench-steps=sky`) | 0.501 / 0.499 | 0.508 / 0.506 |
| grass cost, `--sky=hillaire` | 0.507 / 0.506 | 0.513 / 0.514 (`aerial,apshadow,sky`) |
| frame with grass, old | 3.509 / 3.508 | 3.523 / 3.524 |
| frame with grass, hillaire | 3.537 / 3.538 | 3.618 / 3.614 |
| Hillaire path over the old sky (`sky`) | 0.028 / 0.028 | 0.092 / 0.092 |
| `aerial`: the AP over the old haze_of() | - | 0.065 / 0.061 |
| `apshadow`: its cloud shadows | - | 0.030 / 0.028 |
| aerial compute (timestamps, per frame) | - | 0.063 / 0.063 |

Noise ~0.003 ms. The budget (0.53 ms) holds. The grass's +0.007 ms in both modes is the haze's new
branch on `sky_model` (the old mode's frame +0.015 ms overall). The AP is a little over the plan's
estimate (0.03-0.05 + 0.02); the whole Hillaire path (0.092 ms) is inside the plan's 0.1 ms.
