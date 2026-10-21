# Cloud detail: up-rezzing a coarse VDB cloud

Procedural cauliflower detail for the six-way cloud cards
(`docs/six-way-cloud-cards.md`): the f165 tower's VDB has 160 m voxels, so
its bake is a soft blur. Displacing its surface with alligator noise on a
20 m grid gives crisp, lobed cumulus. Worked out on 2026-10-21; images in
`docs/visual/2026-10-21-cloud-detail/`.

## Why this approach

Cloud VDBs are made in one of two ways: procedural modelling (Houdini:
spheres → fog VDB → billowy and wispy noise displacement) or a buoyant
fluid sim (the Cumulonimbus field is one). Almost every method, in films
and games, splits the work in two: a **coarse shape** (spheres, a sim, a
parcel model) and **detail amplification** (noise on the surface):

| | coarse shape | detail |
|---|---|---|
| Houdini cloud tools | spheres | billowy / wispy noise displacement |
| Cumulo (*The A-Team*, Rhythm & Hues) | modelled shapes | layered pyroclastic displacement |
| Goswami & Neyret 2017 | air-parcel physics | procedural noise |
| Nubis³ (Guerrilla, SIGGRAPH 2023) | sims / models in Houdini | value erosion of a distance profile by alligator noise |

So the detail stage is built first and shared: it works on the existing
sim tower now and on procedurally grown coarse shapes later (sphere growth,
a bake-off of coarse stages, see "Next").

Sources: [SideFX cloud modelling](https://www.sidefx.com/docs/houdini/model/cloud.html),
[Cumulo](https://jtessen.people.clemson.edu/reports/papers_files/ateamclouds.pdf),
[Nubis Cubed slides](https://advances.realtimerendering.com/s2023/Nubis%20Cubed%20(Advances%202023).pdf),
[alligator noise (HDK example)](https://www.sidefx.com/docs/hdk/alligator_2alligator_8_c-example.html),
[Goswami & Neyret](https://diglib.eg.org/handle/10.2312/vriphys20171078).

## Tools

| file | does |
|---|---|
| `tools/cloud_noise.py` | Alligator noise (reimplemented from SideFX's description, CC BY-SA 4.0), octaves, domain warp |
| `tools/cloud_detail.py` | The detail itself, shared by the two below: source distance field, displacement, per-octave culling |
| `tools/cloud_slice.py` | **Quick look, ~1 s**: one vertical slice in the card plane, four panels (source density, distance, noise, result with the source outline in translucent red; cyan = floating free) |
| `tools/cloud_slice_compare.sh` | Several settings side by side, each tile with a big ID and its options |
| `tools/cloud_uprez.py` | The 3D grid, written as a VDB for `tools/bake_cloud_cards.py` |
| `tools/cloud_card_png.py` | Bake `.npy` lights over a blue sky, labelled, side by side |
| `tools/test_cloud_detail.py` | Noise range, octave sum, culling = uniform evaluation |

## The loop

Iterate on slices (1 s), then check the winner in 3D (about 1–1.5 min):

```
V=~/projects/assets/Cumulonimbus_Field_1/f165/Cumulonimbus_Field_1.f165.eighth.vdb
B=32300,0,5600,42400,8900,16500    # f165_cloud7, the relit tower
E="--cell 2000 --octaves 5 --relief 1200 --gain 0.55 --down-relief 1 --inward 0.5 --warp 0"

# slices: compare settings (a few seconds with the 200 m slab, in parallel)
tools/cloud_slice_compare.sh $V $B cmp.png "E|$E" "X|$E --relief 900"

# 3D: up-rez (23 s), one or more lights (20-50 s), compare with the old card
nice -n 19 python3 tools/cloud_uprez.py --vdb $V --box $B --out E.vdb --voxel 20 $E
nice -n 19 blender -b --factory-startup --python tools/bake_cloud_cards.py -- \
  --vdb E.vdb --box $B --out bake_E --res 512 --samples 64 --lights front,right,back --oversample 1
python3 tools/cloud_card_png.py --out look.png \
  "orig right=$HOME/projects/assets/cloud_cards/f165_cloud7/right.npy" "E right=bake_E/right.npy"
```

`--oversample 1` matters: the up-rezzed grid already has 20 m voxels, and
the bake's default 2 would resample a billion-voxel dense grid. Judge
relief with side (`right`) and back light; front light flattens it.

## How the detail works

1. **Distance field**: the source density in the box, upsampled ×2
   (cubic), thresholded at `--surface` 0.05, exact distance transform
   inside and out, then **blurred by `--smooth` 160 m**: without the blur
   the 160 m voxels show as staircases in every later step
   (`slices-distance-smoothing.jpg`: 0, 160, 320 m).
2. **Noise**: alligator octaves, each `^--roundness` (0.5: cones → domes).
   Alligator = strongest minus second-strongest feature falloff, which
   carves sharp creases between round puffs; plain Worley lacks those.
3. **Displacement in metres** (pyroclastic, as Cumulo; the same maths as
   Nubis's value erosion but easier to tune): distance + `relief` ×
   (noise − mean). The mean is taken over fixed random points in the box,
   so a slice and the 3D grid agree. Inward shifts are scaled by
   `--inward`; `--down-relief` scales the relief on faces pointing down.
   The surface softness is `--edge` 40 m.
4. **Density** (3D only): the displaced shape × the source density, at
   least `--fill` 0.3, or the new puffs would be as thin as the source's
   outer layers.

## What the experiments showed

Slices (`slices-*.jpg`), settings by ID:

- **Puff size sets the character.** Cells of 1 km and less (C, D) only
  fringe the outline; 2 km cells with 5 octaves and 1200 m relief (A) give
  kilometre lobes with lobes on them, the first cauliflower look.
- **Deep creases cut thin necks**: A split the tower into 4–5 pieces.
  **`--inward 0.5`** (E: puffs still grow out fully, the cut inward is
  halved) keeps it connected and keeps A's look. **E is the best setting
  so far.**
- **A slice can lie about connectivity**: a puff touching the cloud just in
  front of or behind the plane looks detached. The 3D slab check (`--slab`,
  cyan) showed most of C's small "floating" lobes are attached.
- **`--ride`** (small octaves only on large puffs, a Cumulo idea as I read
  it) made long straight cracks and more splits (F, G, H): removed.
- **Domain warp** bends the straight crease lines alligator cells make, but
  0.6 cells rounds off the big lobes (J, K) and even 0.3 (I) smears lobes
  into streaks in 3D. At card size E shows no straight seams, so **warp
  stays 0**; keep the option for closer views.
- **Less relief facing down** (B, D with 0.3) made the cloud hug the source
  outline, mostly because this tower's faces point sideways. Left at 1 for
  now; revisit for cumulus with a flat base.

Renders (`renders-orig-E-I.jpg`, rows front, right, back light):

- E and I have crisp edges and distinct lobes in side light; the original is
  a blur. Back light gives a thin bright rim (silver lining) instead of the
  original's wide glow.
- The lobe faces are smooth: the smallest octave (125 m) is ~3 px on a
  512 px card. Judge in the game at 35 km.
- Horizontal streaks across the side-lit tower are in the original bake too:
  from the source or the bake's resampling, not the noise. Not yet looked at.
- The small hard blobs beside the tower are neighbouring clouds and the
  box's cut, not detail: isolate the tower first (see "Next").

## Cost

- Slice: ~1 s (0.6 s of it reading the VDB and the distance transform);
  with the 200 m slab ~15 s each, run in parallel by the compare script.
- Up-rez of the 10 × 9 × 11 km box at 20 m (505 × 445 × 545): **23 s** for
  E, 35 s with warp, 8 workers at `nice 19`. Only 11 % of the voxels end
  up non-empty.
- **Per-octave culling**: a point is dropped once the octaves left can no
  longer move the surface across it (the noise after octave k lies between
  the sum so far and that plus the remaining weights; the result increases
  with the noise). Octaves run at 37 %, 22 %, 11 %, 6 %, 3 % of the voxels:
  6.4× less than all octaves everywhere, same result (test; the 80 m grids
  match to half-float rounding).
- **Don't use all cores**: 32 workers made the desktop struggle;
  `cloud_uprez.py` defaults to a quarter of the cores, run it with
  `nice -n 19`.
- One Cycles light at 512 px, 64 samples: 20–50 s.

## Next

1. **Isolate the tower** by its connected component (also open in
   `docs/six-way-cloud-cards.md`), before the next experiment.
2. ~~Full six-light bake of E into the game~~: the tower since 2026-10-21
   (`docs/perf/2026-10-21-uprezzed-tower`); source data and commands in
   `~/projects/assets/cloud_cards/f165_cloud7_E/`.
3. Wispy noise where the cloud is thin (Nubis blends wispy and billowy by
   density), if the isolated tower still has thin parts.
4. The horizontal streaks.
5. Coarse shapes of our own (a simple cumulus from recursive spheres), with
   this detail stage on top; compare against the f165 result.
