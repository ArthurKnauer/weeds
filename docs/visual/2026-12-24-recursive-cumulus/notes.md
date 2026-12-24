# One recursively grown cumulus (2026-12-24)

Steps 2.2 and 2.3 of `docs/clouds-realism-todo.md`: a look prototype. Cost and light were not worked on. RX 6800, 1600x900.

Two rounds. **Round 2 is the current state** (next section); the rest describes round 1, whose method still holds.
Round 1's scripts and volume are kept in `~/.cache/meadow-clouds/round1/`, the current volume is `~/.cache/meadow-clouds/cumulus.sdf`.

## Round 2: towers, soft areas, base

`rounds-heap-tower-other.jpg` shows round 1 above round 2. Same views, sun and settings; only the volume differs.

| fault of round 1 | what was changed | result |
|---|---|---|
| one compact loaf | 13 towers further apart, 5 leaning side turrets, low heads that join the feet | fixed: gaps, a leaning tower, low cloud around |
| evenly crisp | a "detail" value in 620 m patches, higher at tops and outer sides, low near the base. Where it is low, small plumes don't grow, the surface is smoothed and the density rises over a longer way | better: soft low down and in places higher up; the photos have larger soft areas in the middle |
| drawn-on creases, eggs | the blend varies from head to head (0.08 to 0.34 of the radius), creases are filled more than heads are smoothed, heads flatter and lumpier | better: a few thin lines are left in smooth, bright places |
| bottom block | ragged base that rises towards its rim, plumes start lower, smoothing at the base | better: soft and joined to the body; the rim still steps down in one or two lobes |
| no wisps | 9 shreds at the sides, 9 at the base's rim, thin | partly: one to three small ones show; the photos' are larger and more frayed |

- What round 1 did better: more of the finest curls in the middle of the cloud, and three separate tops in the heap view.
- Generations: 126, 717, 8337, 48329 and 99031 plumes. The volume is still 446 MB; building takes about a minute.
- Seeds: 1, 2, 3 and 7 were drawn in the game from two sides with nearly the final settings; then the main tower was made wider, and 1 and 4 were
  drawn in the game again, 2 and 3 only without it. All have towers, gaps and soft bases. Seed 1 is used: it resembles both photos.
- Plumes that would reach the side of the volume are left out, and the script warns if something still does.
- `render_cumulus.py` drew the cloud mirrored; its yaw now matches the game's. It shows shape only: soft edges look hard there.

**Still wrong, light:** the shaded side is blue instead of grey, sunlit parts are evenly white with little shading between plumes, and the base is not
dark and heavy as in the tower photo.
**Still wrong, shape:** wisps, larger soft areas in the middle, the lobes at the base's rim.

**Errors while quitting:** they came from loading our volume. It left half a gigabyte of slices to the garbage collector; probably that then ran while the
game quit, and Godot reported other resources (materials, textures) as leaked. `CloudPrototype.cs` now reuses one buffer and frees the slices. Before: 8 of 69 runs printed
them, after: 0 of 28. Without the flag: 0 of 40.

**Checks:** no shader errors. Godot unit tests: 194 passed; `test_build_cumulus`: 12 passed. No shader or addon file changed in round 2, so the picture
without the flag was not compared again.

# Round 1

## Answer

**It reads as plumes on plumes**, not as pimples on a smooth body. The offline simulation does not look necessary for the shape so far.
It is not a match for the photos yet; see "Still different". `ours-heap-tower-other.jpg` shows the same cloud from three sides.

## Method

`tools/build_cumulus.py` grows the cloud, `tools/cumulus_kernel.c` does its loops (compiled with `cc` on first use; numpy alone took minutes).
- Generation 0: ten leaning towers of different height, each a stack of large heads.
- Each later generation grows on the surface left by the earlier ones. A child sits on its parent, its size is a fraction of the
  parent's, it points outwards and a little up. Few grow on undersides, none in narrow creases or at the base.
- Each parent has its own factor for its children's sizes, and hands down how far they swell. So some heads are finely curled, some coarse.
- Heads are flattened, stretched and lumpy, and the space they stand in is bent by smooth turbulence (at most 26 m, mostly in 700 m waves).
- The union blends over a tenth of the child's radius, so creases stay.

| generation | plumes | radius, 10th to 90th percentile |
|---|---|---|
| 0 | 61 | 120 to 241 m |
| 1 | 316 | 48 to 125 m |
| 2 | 4870 | 13 to 49 m |
| 3 | 38439 | 6 to 22 m |
| 4 | 82541 | 5 to 15 m |

Five generations, but 3 and 4 overlap: about four sizes can be told apart. Nothing is added in the shader.

**Volume:** signed distance, +-24 m in 8 bits, 928 x 656 x 768 voxels of 3 m = 446 MB on disk and on the GPU. The smallest plume is 5.1 m
in radius (1.7 voxels), so the finest ones are only just resolved. Building takes about 50 s on 32 threads. The shape changes a little with the voxel size.

**In the game:** `--cloud-prototype=<file>` puts the cloud over the world's origin, base at about 1060 m. It sets 2 m steps, 24 sun samples, no
interlacing and no drift (`scripts/CloudPrototype.cs`); `--volumetric3=` still wins. Density rises over 8 m at the tops and 24 m at the
base, and is thin in the lowest 260 m.

## Commands

```
python3 tools/build_cumulus.py --voxel 3 --out <scratch>/cumulus.sdf
python3 tools/render_cumulus.py <scratch>/cumulus.sdf out.png --yaw 0 --pitch 14 --distance 6000 --fov 21     # without the game
XDG_DATA_HOME=<scratch> tools/godot_offscreen.sh --path . --fixed-fps 60 -- --windowed --background --screenshot=<png> \
  --cloud-prototype=<scratch>/cumulus.sdf --pitch=16 --fov=22 <view>
heap:  --sun=16.5,6,48 --yaw=0 --pos=0,6000
tower: --sun=12.5,6,48 --yaw=90 --pos=6000,0
other: --sun=16,6,48 --yaw=325 --pos=-3441,4915
```
`--fov` is new, for framing. The volume is not in git. The `local-` files hold the user's photos: do not commit them.

## Findings

- **Round 1 was stacked balls**, as expected. What helped, in order: child sizes and places from the parent with free creases, large
  children standing far out and small ones only a little, bent space, and a different fineness per parent.
- Too much bending (45 m) turned it into kneaded dough and streaks.
- **Extinction matters as much as shape.** At 0.12 per metre every bump is shaded like foam or plaster; at 0.05 the small bumps soften inside
  while the outline stays crisp, as in the photos. 0.025 is softer still. 0.05 was picked by eye.
- Seeds: nine were looked at during the work, six of them with the final settings (from two sides, without the game). All show the same structure;
  the large outline varies. Seed 7 was chosen because it resembles both photos.

## Still different from the photos

- **Too compact:** one closed loaf. The photos have deeper gaps between towers, side turrets and lower cloud around.
- **Too even:** crisp heads nearly everywhere. In the photos large soft areas lie between groups of crisp ones.
- Some heads still look like smooth eggs or foam, most in the heap's lower left. Thin dark lines show in some creases.
- The lowest part is a smooth block with a rounded rim: plumes stop too abruptly above it.
- No loose wisps. The shaded side is blue, not grey; that is the light, not worked on here.

**A number for the recursion?** Tried: outline length by box count, 8 to 192 m, upper outline only. Not conclusive: from 96 down to 12 m it grows by 9 % (tower
photo), -2 % (heap photo), 5 and 7 % (ours), 1 % (today's clouds and k of step 2.1, on a short piece). The two photos differ more than
the clouds do, so the verdict is by eye.

## Checks

- Without the flag: 0 pixels differ from before the change (view `tower` of step 2.1). The plain shader versions carry none of the new code. No bench run.
- No shader errors. Some runs, with the flag, printed Godot errors about leaked resources while quitting; see round 2.
- Stills only: flicker, motion and cost not looked at. A picture takes about 10 to 20 s.
