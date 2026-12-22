# Milky Way (2026-12-22)

The light of the stars the catalogue leaves out, at its measured brightness, turning with the stars.
**At today's night exposure it is there but not visible** (see "Exposure"). 1600x900, `--windowed --background
--fixed-fps 60`. PNGs local; JPEGs committed. A Godot process of the user's was open all the while.

## Source and licence
- **NASA SVS "Deep Star Maps 2020"** (https://svs.gsfc.nasa.gov/4851), the 4k EXR files `hiptyc` (stars to V 11.5) and
  `milkyway` (Gaia DR2, fainter). NASA's guidelines: its images and texture maps "generally are not subject to
  copyright in the United States", NASA to be acknowledged. Credit and terms: `assets/milky_way/README.md`.
- Not used: a map summed from the Gaia archive itself (better photometry, but the data are CC BY-NC 3.0 IGO). NASA's
  picture is drawn from Gaia DR2 too; NASA publishes it without that restriction.
- In the repo: `milky_way.png`, 1024x512, 8 bit grey, 157 kB, baked by `tools/build_milky_way.py`.

## Brightness
- Checked against the catalogue: `hiptyc` is photometric (V 4 to 6.5 all give the same scale), the Gaia layer is not:
  twice too bright at the galactic poles, about 7x in Sagittarius (V 18.1 mag/arcsec²).
- So a curve of three numbers maps it to the **Pioneer 10/11 photometer's** sky (Gordon et al. 1998, ApJ 498, 522:
  measured beyond the zodiacal dust, stars brighter than 6.5 left out). Correlation of the logs .98; after the curve
  14 % scatter over the sky, medians within 7 % from 0 to over 400 S10. The Pioneer pixels are not in the repo (their page
  reserves all rights). Pioneer has blue and red; V is taken between them.
- Result (unit-tested, over the darkest sky): Sagittarius cloud **20.35**, Cygnus **21.44**, winter band **22.32**
  mag/arcsec². Brightest texel 1165 S10, 20.1.
- **No star twice:** the catalogue's stars are cut out of the map (0.3°, the brightest 0.45°) and the holes filled from
  around them. The darkest sky's 35 S10 are taken off, as the sky's `NIGHT_GLOW` (21.6) already holds them.
- **Colour:** one for all, B−V 0.98, from Pioneer's blue over red (.69 of the sun's). At 10⁻³ cd/m² the Purkinje shift
  makes it blue-grey, like the stars.

## Drawing
- `shaders/milky_way.gdshaderinc`, one texture read, by the stars' own `star_basis`; × the transmittance along the ray and
  the pre-exposed sun, as the stars. No fade by hand. Skipped where even its peak is under 1/1000 of the sky (all day).
- The moon's whole disk, lit or not, now hides the Milky Way and the stars. Stars shone through it before.
- Not in the sky's radiance cubemap: its light on the ground is left out (the black new-moon ground is unchanged).

## Exposure: why it doesn't show yet
The night's exposure is set for a full moon. The band is roughly a tenth of a moonlit sky or less (estimated) and falls under the contrast setting's
black (sRGB ~.045), as do the ground and most stars. `--night-brightness=4` (the flag's limit) makes it just visible.
At **x20** (`--night-brightness=4 --exposure=16`, the `x20` pictures) it looks as it does to a dark-adapted eye: the rift,
the star clouds, the faint stars. A real eye gains that and more once the moon is gone; the curve only follows the sun.
Not changed here. (At x20 the ground is too bright: Godot counts the camera's multiplier twice in the sky's ambient,
`2026-12-22-exposure-adaptation`.)

## Images (`milky-way-before-after.jpg`, rows in this order; before left)
| pose | flags | difference (of 255) |
|---|---|---|
| south-moonless | `--sun=0,7,35 --moon=0 --clouds=off --yaw=180 --pitch=22` | max 5, mean .0004: not visible |
| south-moonless-x20 | the same at x20 | max 50, mean 3.7 |
| overhead-moonless-x20 | `--sun=23.5,8,52 --moon=0 --clouds=off --yaw=120 --pitch=50` at x20 | max 38, mean 4.6 |
| overhead-clouds-x20 | the same with clouds: only in the gaps | max 38, mean 1.5 |
| south-fullmoon | south with the full moon: washed out | max 2, mean .11 |
| halfmoon-x20 (local) | `--sun=20,9.7,20 --moon=7.4 --clouds=off --yaw=200 --pitch=40` at x20: washed out | max 14; 0 on the moon's dark half |
| day, day-noon (local) | the default; `--sun=13,6,52 --yaw=140 --pitch=20` | **identical** |

## Cost (RX 6800, `--bench=5`, GPU medians ms, two runs each, noise ≤ .003)
| | before | after |
|---|---|---|
| day: frame / without grass / grass | 1.657 1.657 / 1.181 1.183 / .476 .474 | 1.654 1.659 / 1.184 1.185 / .471 .473 |
| night south: frame / without grass | 1.364 1.362 / .854 .852 | 1.374 1.371 / .863 .861 |
| night overhead (all sky): last step with grass / without | .646 .645 / .569 .570 | .658 .659 / .584 .584 |

Day: **0** (step `milkyway` −.000 / .001). Night: **.009** (south, step .008) to **.015** (all sky). Budget OK (.473 ≤ .52).
In the overhead pose the bench's first step reads .24 too high with the old code too (GPU clocks, presumably), so
its `milkyway` line (.128) is wrong there; the table compares the later steps.

## Tests
Unit tests: 153 passed. New (`tests/TestRunner.MilkyWay.cs`): the band's middle within 8° of the galactic equator at 12
longitudes, dark poles, both Magellanic Clouds; the galactic centre and pole at their distances from γ Sgr, λ Sco and
β Com, and due south at the right height for three latitudes; the brightness above; shader = C# over the whole sky.
`tools/test_build_milky_way.py`: 4 passed. Smoke test skipped (rendering only).

## Limits
- Detail to about 0.3°. Clusters fainter than the catalogue's stars are soft spots. No precession, as the stars.
- Light the air scatters back into a wide glow is left out, so it dims a little too much near the horizon.
