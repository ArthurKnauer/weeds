# Realistic clouds: reference image and cauliflower detail

Agreed with the user on 2026-12-23. **Started 2026-12-24: 2.1 to 2.3 are done, the rest is open.** The index is
`docs/tasks-2026-12-23.md` (section G); the older light notes are in `docs/clouds-indirect-light-todo.md`.

Goal: large cumulus with crisp, cauliflower-like detail down to metres, and lighting we can check against a
reference instead of judging by eye.

## What we learned

**The bounced light (18cb7b0) is close to a tone curve.** The user saw it: it only lifts the dark values. Checked by
fitting the best brightness curve to each before/after pair at strength 0.5 (upper 62 % of the picture, changed pixels
only, grey levels of 255, a new curve per view, which favours the curve):

| view | mean lift | what the curve can't explain (standard deviation) |
|---|---|---|
| low sun | 16.9 | 5.3 |
| low sun, ahead | 13.5 | 3.2 |
| golden hour | 18.4 | 4.7 |
| noon | 12.0 | 2.7 |

The rest is real (more light near sunlit cloud) but soft and spread over large areas. Likely reasons: the light is averaged
over up to 1.5 km on a grid of 320 m cells and fades very slowly with depth, and it has one colour, the sun's. Reading the
grid at every march step looked the same, so more reads don't help. It stays **off by default, not tuned further** until
the reference exists.

**Where today's cloud detail comes from**
- The noise texture (`NoiseComposite.res`: Perlin noise combined with Worley, i.e. round cells) and the curl noise
  (swirls) came with the SunshineClouds3 addon (vendored 2026-12-19). One texture serves shape and detail.
- The "octave warp" (2026-12-23, `docs/visual/2026-12-23-cloud-shapes/`) is our code after an idea of Tailfin's: each
  size of noise bends the next, plus a finer layer near the camera (lumps of about 40 m). On by default. It was added
  for "finer, frayed edges" and listed in `docs/sky-todo.md`.
- So round cells are in the texture already. **Tested in step 2.1:** the soft density edge hides them, not the warp;
  the curl is already 0 by default.

**Both looks are real.** Fresh, growing cumulus has crisp, bulging tops, small fair-weather ones too; dissolving cumulus
is frayed and wispy. The user sees the wispy kind day to day and likes it. It **stays**: cauliflower is an addition that
can be switched and blended, never a replacement.

## 1. Path-traced reference (in Godot, not Blender)

The highest quality we can reach, whatever it costs: minutes per still are fine. Offline only, never in play. In Godot
because our clouds are made in the shader: same shapes, sun and camera, so it compares pixel by pixel. An export to
Blender would lose detail over tens of kilometres, and sky, haze and exposure would have to be matched by hand.

Two pictures per view, because they answer different questions:
- **A, same shapes:** the game's density exactly. Any difference to the game is the lighting.
- **B, everything at maximum:** also the shapes, with extra detail down to about 1 m. This is the target.

Finer steps alone add nothing where the noise holds no finer detail; B needs both.

- [ ] 1.1 **Offline mode** (`--cloud-reference=<path>`): the world frozen, samples added up over many frames in 32-bit
  float, the work cut into small pieces so the GPU driver doesn't time out. Saves the linear picture (EXR) and the PNG
  after the game's exposure and tone mapping.
- [ ] 1.2 **Exact path through the cloud:** free paths by delta tracking, which has no step length and so no step error.
  Where a plain march is needed, 0.5 m steps. All distance fading, reprojection, interlacing and step limits off.
- [ ] 1.3 **All the bounces:** paths run until they leave the cloud or end by Russian roulette, no fixed limit.
- [ ] 1.4 **Real light:** the droplet phase function (built, off in the game), full-length shadows between clouds, the
  sun as a disk, light from the whole sky, light bounced off the ground, haze between cloud and camera.
- [ ] 1.5 **Clean picture:** full resolution, several samples across each pixel, thousands of paths; no denoiser. Stop
  when two independent halves of the samples agree, and state the noise left.
- [ ] 1.6 **Prove it is right** (test first): a cloud that absorbs nothing under even light from all around must vanish
  into it (furnace test); a thin even layer must match Beer-Lambert; a thick one the published slab values.
- [ ] 1.7 **Shapes for B:** noise read without the 8-bit texture's steps and blur (computed directly or cubic), more
  octaves down to about 1 m, a sharp density edge. Takes the cauliflower shape from part 2 when it exists.
- [ ] 1.8 **Stills:** low sun, golden hour, noon, and one large cumulus nearby; each beside the game, at the poses of
  `docs/perf/2026-12-23-cloud-bounced-light/`. Report the render time.
- [ ] 1.9 **Take it apart:** one bounce against all, with and without skylight, ground light, droplet phase function.
  Rank the effects by how much they change the picture.

Known limits: the sky's and ground's light come from the game's own models, exposure and tone mapping are the game's.
For the shapes, photos of real clouds are the judge.

## 2. Cauliflower detail

In the density, not as post-processing: then each bump gets its own light and shadow and the outline turns lumpy too. A
pattern on the finished picture has no depth and would slide over the clouds.

- [x] 2.1 **Look at what we have** (2026-12-24, `docs/visual/2026-12-24-cloud-cauliflower-test/`): round bulges of about
  80 to 240 m are in the noise, hidden by the soft density edge. Closest to cauliflower: a much steeper edge, short steps,
  finer sun samples (today's first reaches 260 m, longer than the bulges) and the warp's third octave without its bending.
  Sharp creases and anything below about 40 m need the new texture (2.2). A steep edge is needed with either texture. It
  also makes clouds denser, with hard dark blue shadows; the light isn't tuned for it. Cost and flicker not looked at.
**The user's verdict on 2.1 (2026-12-24), from two photos** (`docs/visual/reference-photos-cumulus/`, local only): shape and
light are both wrong. Ours is one smooth body with pimples of nearly one size scattered on it. Real cumulus is recursive:
fine plumes on larger plumes on still larger ones, four or five sizes, each swelling outwards from its parent; plumes
overlap with creases between them; tops crisp, shaded middle and base soft; shaded parts light to mid grey, not navy.
Independent noise layers can't give that, nor can a bump texture pressed onto the same body, so the old 2.2 and 2.3
(texture, two sizes) are replaced:

- [x] 2.2 **One recursive cumulus:** our own script in `tools/` grows a few large plumes, smaller ones on their outer sides,
  over 4 to 5 sizes, joined with creases, on a flat soft base. Stored as a 3D volume.
- [x] 2.3 **Prototype, cost and light ignored:** our cloud renderer draws that one volume, off by default. Judged beside the
  photos: outline, number of sizes, creases. If it looks like stacked balls: simulate rising air offline instead.
  **Done in two rounds** (`docs/visual/2026-12-24-recursive-cumulus/`, `--cloud-prototype=`); the user: "this is great".
  Left: larger soft areas, wisps, lobes at the base's rim. One cloud is 446 MB; speed and flicker not looked at.
- [ ] 2.3b **Rules place the towers** (today a table of 13 in `tools/build_cumulus.py`): number, height and clustering, so
  seeds give different clouds, small fair-weather ones too.
- [ ] 2.3c **A sky of them:** a small set of volumes, turned and scaled, coarser with full detail only nearby. Not designed.
- [ ] 2.4 **Switch:** F7 choice *wispy* (today, the default, pixel-identical) / *cauliflower* / *mixed*, with strength
  and size, saved, with a command-line flag. Mixed: growing, dense clouds get cauliflower, thin and dissolving ones stay
  wispy.
- [ ] 2.5 **Creases:** darken them from the texture itself; the light rays are too coarse to see small bumps.
- [ ] 2.6 **Pictures for the user:** wispy, cauliflower and mixed, for a nearby cumulus, small clouds and a wide view.
  **The user decides** whether it is worth making fast.
- [ ] 2.7 **Make it fast:** shorter steps only near the surface and the camera (10 m today), fade with distance, no
  flicker in motion. Bench before and after. Metre-sized detail only shows on nearby clouds.

## 3. Then: the game's lighting against the reference

- [ ] 3.1 Compare the game, with and without the bounced light, and a plain brightness curve with reference A.
- [ ] 3.2 **Decide on the bounced light:** if a curve gets as close, remove the grid and use the curve. If not, improve it:
  tighter fall-off, and light from sky and ground by how open each spot is.
- [ ] 3.3 Build fast versions of only those effects that 1.9 ranks high.

## Order

Changed on 2026-12-24: the shape first (2.2, 2.3, done), as perfect light on the wrong shape tells little. Then part 1 with picture A,
of the recursive cumulus, beside the photos; 2.3b and 2.3c, 2.4 to 2.6, picture B (1.7), then 3 and 2.7.
Eye adaptation weighted to the centre and the bench at fixed headings (`docs/handoff-2026-12-23-evening.md`) wait.
