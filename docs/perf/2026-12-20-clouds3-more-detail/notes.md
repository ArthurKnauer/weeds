# SunshineClouds3: presets with more detail than the default

The cheap default (`interlace=8,raymarch_resolution=4`) was rejected by the user as too soft; the
default is back to `interlace=2,raymarch_resolution=2` (`OurDefaults`). These presets go the other
way, for the user to choose from. No default picked yet.

| preset | `--volumetric3=` | frame w/o grass (ms) | over 1-old |
|---|---|---|---|
| 1-old (default) | `interlace=2,raymarch_resolution=2` | 3.334 | 0 |
| 2-halfres-detail | 1-old + `detail_fade_start=4,detail_fade_end=16,cloud_step_size=5` | 6.073 | +2.74 |
| 3-fullres | `interlace=2,raymarch_resolution=1` | 11.198 | +7.86 |
| 4-fullres-nointerlace | `interlace=1,raymarch_resolution=1` | 13.579 / 13.602 | +10.26 |
| 5-max | 4 + `detail_fade_start=0,detail_fade_end=0` (no distance fade), `step_footprints=0`, `cloud_step_size=5,max_steps=1200` | 33.621 | +30.3 |

Setup: RX 6800, Godot 4.8, `--bench=5 --bench-quick --clouds=volumetric3`, GPU medians; one run
each, two for 4 (noise 0.02 ms). 1-old matches the earlier runs (3.334-3.354), so the GPU was idle.
Clear sky (`--clouds=none`): 1.097 (earlier run). Exit code 1 on 2-5: the grass reads over budget
when the clouds are this heavy (the grass cost is a difference of two loaded frames); no shader errors.

Images: `evening-<preset>.png` (default spawn), `dusk-<preset>.png` (`--sun=19.75,6,52`),
`<view>-crop-<preset>.png/.jpg` (400x220 px of the left cloud, 2x nearest-neighbour).

Diff against 1-old (`magick compare -metric AE`, pixels of 1.44 M):

| preset | evening | dusk |
|---|---|---|
| 2-halfres-detail | 12773 | 11837 |
| 3-fullres | 5893 | 4480 |
| 4-fullres-nointerlace | 5900 | 4482 |
| 5-max | 13568 | 14370 |

Judgement: in still frames the full resolution adds little (the accumulation already converges a
still image at half res: 3 and 4 are almost identical, ~0.4 % pixels differ). What adds visible
detail is the noise and step settings: finer steps and a later detail fade (2, 5) give wispier,
more broken edges. Full res should matter more in motion, which these stills don't show.
