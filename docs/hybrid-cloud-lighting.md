# Hybrid cloud lighting: cards lit from a low-res volume

A plan, written 2026-10-22, not started. The relit towers
(`docs/six-way-cloud-cards.md`) keep their cards for the silhouette and the
fine detail, but take their sunlight, or at least their shadows, from a
coarse 3D density volume of the same cloud.

## Why

The cards are rendered offline from VDBs: a 160 m cumulonimbus field,
up-rezzed and displaced with alligator noise (`docs/cloud-detail.md`). Two
simplifications in how the game lights them showed up on 2026-10-22, with
the shading views "cloud light" and "cloud shadow depth" (key P,
`ShadingView`):

1. **The six-way blend puts light where there is none.** The card is six
   fixed images, each lit straight along one axis; the shader mixes them by
   the squared components of the sun direction (`six_way_light_axes`,
   `shaders/six_way.gdshaderinc`). That is exact only for a sun along an
   axis. With the sun behind the tower and 12° up, 5 % of the mix is the
   "sun straight overhead" image, whose upper puffs facing the viewer are
   fully lit. Where the back image is dark (the thick core), that 5 % shows
   as light on the front of a backlit cloud, which a real cloud would keep
   in its own shadow. Share of the top image by sun height: 3 % at 10°,
   12 % at 20°, 25 % at 30°.
2. **A tower's shadow on another is a flat outline.** For the shadow, each
   occluder is a flat card turned towards the sun (`CardShadow`,
   `six_way_sun_through` in `shaders/sky.gdshader`). A point is shaded only
   where the sun ray crosses that card's opaque part:
   - Rays from a front cloud pass **beside** the occluder's outline (the sun
     peeking out next to it) and keep their full backlight, a silver lining
     where a cloud several km deep would block it.
   - The card's plane cuts other towers in a straight line, so the shadow
     has to fade in towards the sun. That fade was half the occluder's
     width (2–11 km) and left towers a few km behind another nearly lit; it
     is 500 m now (`CloudField.TowerShadowFadeIn`,
     `docs/visual/2026-10-22-tower-shadow-fade-in`), but it stays a guess
     about depth the card does not have.

Both come from the same gap: the card has no third dimension. A coarse
volume of the cloud supplies it.

## The pieces

1. **A density volume per cloud.** The tower's box in the VDB, as a 3D
   texture. The towers in the game are copies of one cloud (cloud7), so one
   texture serves all; each placement brings its own scale and mirroring.
   - At the source's 160 m: the cloud7 box is about 10.9 × 9.6 × 10.9 km,
     68 × 60 × 68 voxels, about 0.3 MB as R8.
   - Better: **downsample the up-rezzed volume** the card was baked from
     (F, `docs/cloud-detail.md`) to 80 m (about 136 × 120 × 136, 2.2 MB
     R8). The silhouette and the large lobes then match the card's, which
     the raw 160 m field does not (the displacement moves the surface by up
     to 1200 m).
2. **A depth map for the card.** Per card pixel, the depth along the bake's
   view direction at which the ray reaches about half opacity: where the
   visible light comes from. The baker writes it next to the lightmaps
   (one more channel or a small extra texture). Card pixel plus depth is a
   3D point in the volume: each flat pixel knows where it is in the cloud.
3. **The light that reaches a point** (sun transmittance): the density
   summed along a short march from the point towards the sun. Per pixel in
   the sky shader, or precomputed per tower into a 3D "light reaching this
   voxel" texture whenever the sun moves (a compute pass at about 68³ to
   136³, cheap next to the grass passes). With the precomputed texture the
   pixel reads one value.

The card always faces the viewer, so the volume turns with it, as the
six-way lighting already does: the card's bake direction maps to the
direction from the eye to the tower. Walking around a tower shows the same
side, as today; fine at 15–90 km.

## Two ways to use it

### A. Volume shadows between towers, six-way maps kept

The ray from a tower pixel goes through the **volumes** of the towers that
may shade it, not their flat outlines. `CardShadow.Occluders` still lists
which towers to test (it would test the occluder's box instead of its
card).

- Fixes problem 2: no gaps beside the occluder, real depth along the ray,
  no fade-in to tune (`TowerShadowFadeIn` goes).
- The six-way look stays as baked, silver lining and all.
- Does **not** fix problem 1. The six-way maps already hold the tower's
  self-shadowing, so the tower's own volume must stay out of its own shadow
  term, or that self-shadowing counts twice.
- Needs the pixel's 3D point (the depth map) and the occluders' volumes;
  no precomputed light texture.

### B. The card lit at runtime from the volume

The sun term is computed instead of blended:

```
sun light = sun × transmittance to the point × phase(view, sun) + multi-scatter approximation
sky light = sky × how open the point is upwards (from the volume, or the baked sky render)
```

- Fixes problem 1: a sun behind the cloud leaves its front dark, whatever
  its height.
- Forward scattering in the phase function gives the silver lining itself.
- The card keeps the alpha and the fine detail. Its baked shading can stay
  as a **detail layer**, brightening and darkening at small scale around
  the volume's coarse light.
- The hard part is the look. Light taken at one depth with single
  scattering tends to look like a lit surface; the soft, glowing body of a
  thick cloud is mostly multiple scattering, which the Cycles bake has for
  free. It needs tuning against the bake, which becomes the reference:
  render the same sun angles both ways (the six bake directions are exact
  references) and compare.
- Then the six-way maps are no longer the lighting, and the tower's own
  volume shades it too, so A's shadows extend to self-shadowing for free.

## Risks

- **Coarse light on fine detail.** The alligator noise and the skin add
  rims and creases the volume does not have; a rim would get the light of
  the voxel it sits in, too dark or too bright. Mitigations: the volume
  from the up-rezzed cloud (above); the light taken slightly inside the
  cloud (the depth map's half-opacity depth, not the surface); the card's
  own baked shading as a modulation.
- **One depth per pixel.** Thin parts and the rim get their light from
  inside the cloud behind them. Fine for shadows (A); for B it may need two
  depths (entry and half opacity) to let thin edges glow.
- **Sky shader limits.** The sky shader already holds 256 clouds' arrays;
  3D textures in a sky shader work in Godot, but the radiance cubemap
  renders the sky shader too, so every added cost is paid there as well
  (check what the cubemap's update mode costs).
- **Bake and game must agree** on the volume's placement in card space: the
  bake renders along -Z from the box, the game maps that to the eye
  direction. A parity test as for `six_way_shadow_hit` (CPU against GPU).

## Cost (to measure)

- **A**: per tower pixel and occluding tower, a march of a few 3D texture
  reads (8–16 steps through a 10 km box at 80 m voxels with a coarse step),
  instead of today's one 2D read per occluder.
- **B**: one 3D read per tower pixel with the precomputed light volume, plus
  the compute pass when the sun moves (per cloud type, not per placement,
  when the light volume ignores other towers; per placement or a shared
  pass when it includes them).
- Both: the bench measures the grass; the clouds' cost shows in
  `--perf-dump` ("relit towers"), as in `docs/visual/2026-10-21-tower-shadows`.
  Extend the bench to toggle the volume, per the perf rule in `CLAUDE.md`.

## Plan

Start with A; B builds on the same volume, depth map and loading.

1. **Bake tool** (`tools/bake_cloud_cards.py`, `tools/pack_six_way.py`):
   export the tower's density volume (downsampled from the up-rezzed VDB)
   and the card's half-opacity depth map. Python tests as for
   `test_pack_six_way.py`: the volume's extent matches the card's, the depth
   map is inside the box.
2. **Load** the volume as a 3D texture next to `six_way_pos`/`six_way_neg`
   (`SixWayCard`, the JSON names it). The card pixel's 3D point from the
   depth map: a CPU mirror in `SixWayCard` and a GPU parity test.
3. **Volume shadows** (A) in `six_way_sun_through`, behind a toggle like
   `TowerShadowCulling` (a sky variant), so the flat shadows stay to compare
   with. `CardShadow.MayShadow` tests the occluder's box.
4. **Judge** in the scene and the shading views ("cloud light", "cloud
   shadow depth"; the latter would show the depth of the volume hit), at
   the 2026-10-22 setup (`--sun=17.2,6,52 --tower-count=9
   --tower-shadow-softness=0`) and the default view. Bench it.
5. If A holds: **B** as a third lighting mode, compared with the six-way
   look against Cycles renders of the same sun angles.

## Prior work (searched 2026-10-22)

No published work found does exactly this: six-way cards that keep their
baked look but take their shadows, or their sunlight, from a coarse volume of
the same cloud. Each piece has been done, and the closest work splits a
cloud the same way: coarse data for the light, fine data for the shape.

**Closest in spirit**

- **Neural six-way lightmaps** ([arXiv 2604.03748](https://www.alphaxiv.org/abs/2604.03748), 2026).
  Smoke billboards with six-way lightmaps. At runtime the smoke is
  ray-marched coarsely from the camera into a "guiding map", and a neural
  network turns it into the six lightmaps. As here, a cheap volume pass
  informs a sprite's lighting, and the result fits existing six-way
  pipelines. Unlike here, it needs a trained network and targets dynamic
  smoke. The abstract page gives no timings.
- **Harris & Lastra, "Real-Time Cloud Rendering"** (2001,
  [Eurographics](https://diglib.eg.org/handle/10.2312/8851); Harris's 2003
  [thesis](https://techreports.cs.unc.edu/papers/03-040.pdf),
  [GDC 2002 notes](https://aurora.cs.uaf.edu/~olawlor/academic/thesis/ref/RTCloudsForGames_HarrisGDC2002.pdf)).
  Particle clouds: multiple forward scattering precomputed, single
  anisotropic scattering at runtime, drawn as impostors re-rendered when the
  view angle changes enough. A volume lighting flat cards, but the other way
  round: the volume is the source, the sprite only a cache.
- **Bouthors et al., "Interactive multiple anisotropic scattering in clouds"**
  (I3D 2008, [INRIA](https://evasion.inrialpes.fr/Publications/2008/BNMBC08)).
  A cloud surface mesh plus a hypertexture for silhouette detail; the light
  is computed from where it enters the lit surface, without ray marching.
  The same split as here: coarse shape for the light, fine detail only for
  the look.
- **Nubis³, Guerrilla** (SIGGRAPH 2023,
  [talk](https://www.guerrilla-games.com/read/nubis-cubed),
  [slides](https://advances.realtimerendering.com/s2023/Nubis%20Cubed%20(Advances%202023).pdf)).
  Voxel clouds from fluid simulation, up-rezzed with detail at runtime; ray
  marching sped up with compressed signed distance fields; dedicated
  approximations for dark edges and inner glow. Our pipeline does the same
  up-rez offline (`docs/cloud-detail.md`). The reference for B's look and
  its difficulties. Their earlier Horizon Zero Dawn work tried voxel clouds
  and dropped them as too slow on PS4
  ([80.lv](https://80.lv/articles/creating-clouds-in-horizon-zero-dawn)).
- **Yusov, "High-Performance Rendering of Realistic Cumulus Clouds Using
  Pre-computed Lighting"** (HPG 2014,
  [Eurographics](https://diglib.eg.org/handle/10.2312/hpg.20141101.127-136)).
  A cloud built from many rotated and scaled copies of one reference
  particle, whose scattering is precomputed into lookup tables; no ray
  marching at runtime. Like the towers here: copies of one cloud with
  precomputed light.
- **Nightscape** ([WeebLabs/Nightscape](https://github.com/WeebLabs/Nightscape),
  MIT, WebGL, found 2026-11-18). A ray-marched cloud deck whose light at a
  point is two crisp local samples towards the moon plus a baked optical
  depth beyond them, read from a 256 × 96 × 256 volume, blending to the bake
  alone with distance. Piece 3's precomputed light volume, working in real
  time; it bakes once, as its moon never moves. Notes:
  `docs/sky-research.md` → "Outside Godot: Nightscape".

**For A: volume shadows on other objects**

- **Deep shadow maps** (Lokovic & Veach, Pixar 2000,
  [Stanford](http://www-graphics.stanford.edu/papers/deepshadows/)) store
  the transmittance at every depth, not one depth, so volumes such as fog or
  clouds cast shadows. Shook builds them from a 3D texture on the GPU, for
  self-shadowing and shadows on other objects
  ([PDF](https://userpages.cs.umbc.edu/olano/class/635-11-2/shadam1.pdf)).
  Games use the cheaper **opacity shadow maps** (transmittance in depth
  slices). Lokovic & Veach note that a 3D texture of precomputed shadow
  density "has been used with some success for clouds": A's precomputed
  light volume.

**The six-way technique itself**

- Unity's VFX Graph six-way lighting, with the same two-texture packing as
  ours: internal shadowing and rim light from behind; its documented limit
  is fixed sequences and views. Shadows from other objects, the part wanted
  here, are not covered
  ([blog](https://unity.com/blog/engine-platform/realistic-smoke-with-6-way-lighting-in-vfx-graph),
  [docs](https://docs.unity3d.com/Packages/com.unity.visualeffectgraph@17.0/manual/six-way-lighting.html)).

**Less relevant:** Sea of Thieves renders opaque cloud geometry with
per-vertex lighting, blurred at quarter resolution
([SIGGRAPH 2018](https://history.siggraph.org/wp-content/uploads/2022/09/2018-Talks-Ang_The-Technical-Art-of-Sea-of-Thieves.pdf)).
Billboard clouds (Décoret 2003,
[paper](https://graphics.cs.yale.edu/sites/default/files/bc03_0.pdf)) are a
mesh simplification; the name is a coincidence.

**For the plan:**

- **A is new only as a combination.** Volume shadows on other objects are
  standard (deep or opacity shadow maps, a precomputed 3D shadow texture);
  using them on baked six-way cards is the new part, so the risk is low.
- **B is the less-trodden path.** The closest work either ray-marches the
  volume fully (Nubis) or learns the six maps (the neural paper). Lighting
  the card directly from a coarse volume plus one depth per pixel is less
  proven, and the multi-scatter look is where Nubis and Bouthors spent most
  of their effort, as in "Risks".

## Open questions

- 80 m or 160 m volume: does the downsampled up-rez match the card's
  silhouette well enough that rims are not lit from empty voxels?
- Depth map from the alpha bake (accumulated along the ray) or from a
  separate depth render in Blender?
- B's multi-scatter: an octave sum (Wrenninge, as in Frostbite and many
  games' clouds) or the bake's own light as a base that the volume only
  shadows?
