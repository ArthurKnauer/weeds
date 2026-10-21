# Cloud detail: up-rezzing a coarse VDB cloud

Procedural cauliflower detail for the six-way cloud cards
(`docs/six-way-cloud-cards.md`): the f165 tower's VDB has 160 m voxels, so
its bake is a soft blur. Displacing its surface with alligator noise on a
20 m grid gives crisp, lobed cumulus. Worked out on 2026-10-21; images in
`docs/visual/2026-10-21-cloud-detail/`.

## Where we stand (2026-10-21)

1. **Research**: how cloud VDBs are made, and that films and games split a
   cloud into a coarse shape and detail on it ("Why this approach"). We
   build the detail stage first: it serves any coarse shape, ours later too.
2. **A fast loop** instead of working in the dark: a 1 s slice preview, a
   labelled side-by-side of settings, a 3D up-rez in 23 s (per-octave
   culling, 6.4× less work), a one-light Cycles check in 20–50 s ("Tools",
   "The loop").
3. **Experiments A–K** on slices, then in 3D: **E** wins (2 km puffs,
   5 octaves, 1200 m relief, inward cut halved, no warp) ("What the
   experiments showed").
4. **Sky ambient**: a Cycles sky-only reference showed the dark backlit look
   was the preview's (no sky), not the game's; the game's skylight now comes
   from the six maps (`docs/six-way-cloud-cards.md` → "Sky ambient",
   commit 60cb564).
5. **E is the game's tower**, with skylight 0.5
   (`docs/perf/2026-10-21-uprezzed-tower`, commit e4f6b22).
6. **Edge density**: a dense skin under the displaced surface (`--skin 4
   --skin-depth 50`, a 12.5 m mean free path at the rim, the interior
   unchanged) sharpens the rims and shades the creases; **E + skin (S2) is
   the game's tower** ("Edge density",
   `docs/perf/2026-10-21-edge-skin-tower`).
7. **Back-lit rim**: a fringe in the volume widens the silver lining but
   softens the lobes; instead **the back map comes from E**, the other maps
   and the alpha from S2 ("The back-lit rim",
   `docs/perf/2026-10-21-backlit-rim-tower`).
8. **F instead of S2**: the skin outlined every tower that stands in front
   of another; F (`--fill 1.0`) halves the outline and in the game, with
   the skylight, keeps the shadow side (`f165_cloud7_FEback`, "Edge
   density").
9. **The sky bake as skylight**: most of the outline came from the
   six-map skylight, not the cloud (`docs/six-way-cloud-cards.md` → "Dark
   edges"); the card's skylight is the Cycles sky-only render now.

Lessons: tune on slices, but check in 3D (a slice hides connections and
shows nothing of the light); judge relief in side and back light, front
light flattens it; a preview without sky light misleads about darkness;
keep heavy jobs to a quarter of the cores at `nice 19`. Crisp rims come
from a thin dense skin, not from more density overall: a denser interior
only blackens the shadow side (light no longer spreads through the cloud).
Replacing the card's textures at the same size costs nothing: check it
with screenshots, no bench.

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
| `tools/bake_cloud_cards.py` | The Cycles bake (`docs/six-way-cloud-cards.md`); `--back-weight` adds a second phase lobe |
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
4. **Density** (3D only, `cloud_detail.density`): the displaced shape ×
   the source density, at least `--fill` 0.3 (or the new puffs would be as
   thin as the source's outer layers), under a **skin**: `--skin` density,
   full through the edge ramp, falling by 1/e every `--skin-depth` metres
   below it. Depth is measured under the displaced surface, so the skin
   follows the puffs into the creases. Below the depth where the skin drops
   under the fill, the interior is the fill's. The culling settles the depth
   clipped to that range, so it stays exact with a skin (test).
   Outside the surface an optional **fringe** (`--fringe` density, fading
   linearly to nothing `--fringe-width` metres out) widens the back-lit
   rim ("The back-lit rim"); the clip range reaches out that far (test).

## Edge density

E's puffs have `--fill` 0.3 × extinction 0.02/m: a mean free path of
~170 m, where real cumulus edges have 10–30 m. A higher fill alone raises
the density everywhere; the target is a dense outer skin with the interior
left alone, hence the skin profile above. Variants on E
(`renders-edge-E-F-S1-S2-S3.jpg`, rows side and back light;
`renders-edge-zoom.jpg`, the upper lobes in side light at 2×):

| ID | settings | mean free path at the rim | interior |
|---|---|---|---|
| E | fill 0.3 | 170 m | 170 m |
| F | `--fill 1.0` | 50 m | 50 m |
| S1 | `--skin 2 --skin-depth 50` | 25 m | 170 m from ~95 m in |
| S2 | `--skin 4 --skin-depth 50` | 12.5 m | 170 m from ~130 m in |
| S3 | `--skin 2 --skin-depth 150` | 25 m | 170 m from ~300 m in |

- **Side light**: E's edges are frayed and its lobes run together; every
  denser variant has crisp silhouettes, an outline on each lobe and shaded
  creases.
- **Fill against skin**: F gets its crispness by blackening the whole
  shadow side. S1 has about the same lobe definition with a mid-grey shadow
  side: light still spreads through the 170 m interior. A deep skin (S3)
  looks like F again.
- **S2 wins**: the sharpest creases, a shadow side between S1's and F's.
- **F after all** (2026-10-21, `docs/visual/2026-10-21-fill-tower`): S2's
  skin makes the front-lit limb a crisp dark line, an outline wherever a
  tower stands in front of another (`docs/six-way-cloud-cards.md` → "Dark
  edges"). F halves those lines in the game, and the game's skylight keeps
  its shadow side as bright as S2's: the black shadow side was the
  preview's (no sky). F with E's back map is the game's tower.
- **Back light**: E's wide glowing halo becomes a thin silver lining around
  a dark body (darker than the game shows it: the preview has no sky).
- S2's 12.5 m mean free path is under the 20 m voxel: the skin is 2–3
  voxels thick and leans on the bake's cubic interpolation.
- Up-rez cost 23 → 27 s: the fine octaves run on the wider band the skin
  needs.

## The back-lit rim

S2's silver lining is a pixel or two wide at 35 km: the rim is where a
sight line crosses about one mean free path, and the skin gets there within
the 40 m edge ramp. A thin fringe outside the skin gives the light a band to
scatter in. Variants on S2, all at 64 samples
(`renders-rim-E-S2-R1-R2-R3-R2P.jpg`, rows front, side, back light;
`renders-rim-zoom.jpg`, the upper lobes at 2×):

| ID | settings | up-rez | active voxels |
|---|---|---|---|
| R1 | S2 + `--fringe 0.15 --fringe-width 100` | 33 s | 14 % |
| R2 | S2 + `--fringe 0.15 --fringe-width 200` | 43 s | 18 % |
| R3 | S2 + `--fringe 0.3 --fringe-width 150` | 39 s | 16 % |
| R2P | R2, baked with a two-lobe phase (`--anisotropy 0.8 --back-weight 0.25 --back-anisotropy -0.2`) | | |

- **Back light**: every fringe widens the rim, roughly with its optical
  depth: R1 2–3 px, R3 ~4–5 px, R2 ~6–8 px, R2P wider and brighter still
  (back-lit peak 0.45 → 1.31). The rims clip to white in the preview, so
  they read as an even outline around the dark body: a uniform halo, not
  the varied, ragged lining of a real cloud.
- **Front and side light**: the fringe is a haze over S2's crisp lobes. R1
  keeps nearly all of S2's outlines and creases; R3 softens them slightly;
  R2 and R2P are clearly soft, back towards E.
- **Two-lobe phase**: as expected an add-on, not a fix: it brightens what
  the fringe already scatters (a broader, blown-out rim) and changes
  nothing in front light; side light gets a little darker (g 0.8 forward).
- The small neighbouring fragments grow fringes too (lower right): one more
  reason to isolate the tower (Next → 1).
- Width trades against crispness on a uniform fringe: every fringe loses
  some of S2's detail, for a rim that shows in one light only.

**Combining the bakes instead** (`renders-back-combine.jpg`, back light only, previews from the
existing `.npy`s, seconds each): the game reads the back map only when the
sun is behind the cloud, so the rim can live in that map alone. E and S2
share the displaced surface (S2 only adds the skin), so their maps line up,
and E's alpha lies inside S2's: E's wide rim is its thin outer layer, which
S2 makes opaque.

- **E's back map under S2's alpha** (A): looks the same as E's back render:
  a rim varying in width, glowing thin lobes, a lobed body. **The game's
  card since 2026-10-21** (bake folder `f165_cloud7_S2Eback`).
- E's light only outside S2's silhouette adds nothing (see above); R2's
  fringe outside it is a wide, blown-out outline; a 4 px blur of S2's own
  rim light (convolution) an even, painted-on glow; a 50/50 blend a weaker
  rim on a greyer body; E's light within 12 px of S2's edge keeps S2's
  dark body but again an even outline.
- The fringe stays in the tools (off by default) for a ragged, wispy
  fringe later.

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

**Finish this tower**

1. **Isolate it** by its connected component instead of the box: drops the
   neighbouring fragments (hard blobs at the lower right) and the cut wisp
   at the left edge (also open in `docs/six-way-cloud-cards.md`).
2. **Horizontal streaks** across the side-lit tower, in the old bake too:
   find whether they come from the source VDB or the bake's resampling.
3. ~~**Edge density**~~: done, the skin ("Edge density").
4. **Thin parts**: wispy instead of billowy noise where the source is thin
   (Nubis blends them by density), if the isolated tower still has any.
5. **Bake quality**: 128+ samples (the game's card has 64), and a larger
   card if the tower is ever seen closer than 35 km.

**Judge it in the game**

6. Skylight 0.5 against other presets (morning) and the six-map vs flat
   toggle; the ground's colour (`six_way_ground` 0.2) from the terrain.
7. The tower's white against the warmer photo cards (`photo_lit_tint`),
   and the haze at 35 km.
8. ~~**The back-lit rim**~~ (done, see "The back-lit rim") was pixel thin with the skin
   (`docs/perf/2026-10-21-edge-skin-tower`): the bright rim is where a
   sight line crosses about one mean free path, and S2 goes from nothing
   to 12.5 m within the 40 m edge ramp, under a pixel at 35 km (~21 m/px).
   E's rim was wide because its outer 100–200 m was thin (hence also its
   frayed front-lit edges). Real clouds have both: a dense body and a
   ragged thin fringe that makes the silver lining. Plan:
   - **Fringe** (first): extend the profile outwards, a low density
     (0.1–0.3) fading over 100–200 m beyond the displaced surface, then the
     skin, then the interior. Front light should keep S2's shading, back
     light gets a band of several pixels. The culling's clip range must
     reach outwards too. Later made wispy (item 4) instead of a uniform halo.
   - **Two-lobe phase** in the bake (e.g. g 0.8 forward, −0.2 back, mixed
     Principled Volumes): brightens back-lit thin parts without darkening
     the front-lit view; an add-on to the fringe, it can't widen a rim
     with nothing thin to scatter in.
   - Fallbacks: the back map baked from an E-like volume (the maps' shapes
     then differ), or a rim term in the game shader from the alpha edge.
     A larger card doesn't help: the rim is thin in metres.
   - Done ("The back-lit rim"): the fringe softened the front-lit lobes;
     the back map from E (the first fallback) is the game's card.

**More clouds**

9. **More towers** from the same field (other frames and boxes): a
   `sampler2DArray` and a card list instead of the single tower slot.
10. **Coarse shapes of our own**, for cloud types the field lacks (small
    fair-weather cumulus): a bake-off of coarse stages with this detail on
    top: hand-placed spheres, recursive sphere growth (puffs sprouting
    smaller puffs upwards), a crude buoyant sim; flat cloud bases.
11. **One command** from coarse VDB to packed card (up-rez → bake → pack),
    once settings stop changing.
12. If finer detail is needed (10 m voxels: 8× the work), the noise on the
    GPU or with numba instead of numpy.
