# Sky, sun and clouds: research (2026-10-20)

Background for `docs/sky-todo.md`: what we have, what physically based
skies do, which Godot projects and papers to build on.

## What we have

- **Sun position** (`SolarPosition.cs`): local solar time, month and
  latitude → direction, within about a degree. `--sun=18.5,6,52`.
- **Sun colour, energy, sky colours and fog** come from a *lighting preset*
  (`Presets.cs`: golden hour, read from the scene, and Morning). They do not
  follow the sun: moving the hour to noon keeps the golden-hour colours.
  Below the horizon the sun only fades out (`SceneSettings.ApplySun`).
- **Sky** (as of the research; replaced by Hillaire's 2026-12-22) (`sky.gdshader`, `sky_common.gdshaderinc`): a hand-tuned gradient
  (zenith, horizon, sunset colours as shader globals), a Mie-like glow
  (three `pow` lobes), a 1.3° sun disk (the real sun is 0.27°), a noise
  cloud layer on a virtual plane, and photographed cloud cards
  (`CloudField.cs`, `CloudLayout.cs`, 192 max) with aerial haze, backlight
  and a silver lining.
- **The grass reads the sky analytically**: the fuzz uses `sky_gradient`
  from `sky_common.gdshaderinc`, so it always matches the sky. Any new sky
  model has to keep that single source.
- **Haze** is Godot's exponential fog with `fog_aerial_perspective = 1`,
  plus the valley height mist. Its colour comes from the preset.
- **Sun shafts** (screen-space, `SunShaftsEffect.cs`), glow, AgX tonemap
  (`tonemap_mode = 4`), no auto exposure.
- **Ambient and reflections** come from Godot's sky radiance cubemap
  (`radiance_size = 2`, 128 px).

So the gap for a dynamic time of day is colour, not position: sun colour,
sky, fog and cloud lighting must all come out of one model of the
atmosphere, driven by the sun's elevation.

## How physically based skies work

Sunlight crosses the atmosphere and is scattered by:

- **Rayleigh** (molecules, ≪ wavelength): ∝ λ⁻⁴, so blue scatters ~5× more
  than red. Blue sky, red sun at the horizon (long path removes the blue).
  Phase function `3/(16π)(1 + cos²θ)`, density falls off with a ~8 km scale
  height. Sea-level coefficients β ≈ (5.8, 13.5, 33.1)·10⁻⁶ m⁻¹ (RGB).
- **Mie** (aerosols, ≈ wavelength): nearly grey, strongly forward
  (Henyey-Greenstein / Cornette-Shanks, g ≈ 0.8), ~1.2 km scale height.
  The white glow around the sun and the hazy horizon. Its amount is the
  "turbidity" knob.
- **Ozone absorption** (a layer around 25 km): absorbs orange-red. Without
  it, twilight skies come out yellow-grey instead of the deep blue of the
  blue hour. Often forgotten, cheap to add.
- **Multiple scattering**: single scattering alone gives too dark a sky at
  twilight and too saturated a horizon. Hillaire 2020 adds it with a small
  isotropic LUT; Bruneton precomputes several orders.

The integral along each view ray (in-scattered light, attenuated by the
transmittance to the eye and to the sun) is too expensive per pixel per
frame, so every real-time method precomputes parts into lookup tables
(LUTs) or fits an analytic model.

### The models, in order of age

| model | kind | twilight / night | aerial perspective | notes |
|---|---|---|---|---|
| Nishita 1993 | ray-march per pixel | yes, single scattering | by hand | 16×8 samples per pixel; what most Godot "Nishita" shaders do |
| Preetham 1999 | analytic fit | no (sun above horizon only), poor at low sun | formula | Godot's `PhysicalSkyMaterial` |
| Hosek-Wilkie 2012 | analytic fit to path-traced data | no | no | better than Preetham, still daylight only |
| Bruneton 2008 / 2017 | 4D precomputed LUTs, multi-order | yes | yes, by LUT | exact; heavy precompute, recompute when parameters change |
| Hillaire 2020 (UE4/5) | small LUTs, re-built per frame | yes | yes, froxel volume | the industry standard now |
| Prague 2021/22 | fitted spectral data | to −4.2° sun | transmittance | reference quality; 100 MB+ data set, offline use |

**Recommendation: Hillaire 2020.** Physically based, handles sunrise,
sunset and twilight, gives aerial perspective for the ground and the sun's
colour from the same data, and is cheap in compute shaders, which we
already run (`GrassGpuField.cs`, `HzbEffect.cs`). Its LUTs:

| LUT | size | rebuilt | cost (voithos, RTX 4090) |
|---|---|---|---|
| Transmittance | 256 × 64 | when the atmosphere changes | 0.007 ms |
| Multiple scattering | 32 × 32 | when the atmosphere changes | 0.17 ms |
| Sky view (latitude/longitude around the camera) | 192 × 108 | per frame | 0.008 ms |
| Aerial perspective (froxels) | 32 × 32 × 32 | per frame | small |

The sky shader then reads the sky-view LUT (a texture fetch) instead of
our gradient, and adds the sun disk attenuated by the transmittance LUT.

## A realistic sun

- **Colour and strength from transmittance**: the sun's light at the
  ground is the solar irradiance times the transmittance along the sun ray.
  That one number replaces the presets' `SunColor` / `SunEnergy` and goes
  white at noon, orange then red at sunset by itself. It can be computed
  on the CPU too (a short numerical integral in C#), which is testable
  (unit tests, with a CPU/GPU parity test like the existing ones) and
  avoids a readback.
- **Disk**: 0.27° radius (ours is 1.3°, artistic). **Limb darkening**:
  the disk is darker and redder at its rim (Neckel & Labs 1994 polynomial
  per wavelength, or the simple `1 − u(1 − √(1 − r²))`, u ≈ 0.6). Seen at
  1080p the disk is ~10 pixels across, so the rim shows in close-up only;
  through glow and bloom it shapes the halo.
- **Twilight**: after sunset the sun's light is gone but the sky still
  lights the meadow (civil twilight, sun to −6°). The ground light must
  come from the sky radiance then, which Godot's sky cubemap does for
  free. The **Earth's shadow and the Belt of Venus** (a dark blue band
  low in the east under a pink band) come out of the LUTs when the planet
  shadow is included in the sky-view integration.
- **Dynamic range**: sun ~100 klux at noon, sky ~10–20 klux, civil
  twilight ~3–400 lux. Fixed exposure can't cover a whole day. Options:
  Godot's auto exposure (`CameraAttributes`, adapts per frame by
  luminance), or an exposure curve over sun elevation (deterministic,
  which the bench and the screenshot diff need). Godot's physical light
  units (`rendering/lights_and_shadows/use_physical_light_units`) make the
  numbers real lux, but every light, emission and preset in the project
  would have to be retuned. Recommended: stay in relative units, scale the
  sun and sky to the model's ratio, and add an exposure curve.

## Clouds

| approach | look | cost | fits us? |
|---|---|---|---|
| Photo cards (now) | photographic, good far away | low | no 3D shape, lighting faked per card |
| 2D noise layer (now) | flat | very low | thin cirrus / alto layers only |
| Ray-marched volume, 2.5D (Schneider 2015/2017, Nubis) | real cumulus with sun-side lighting, silver lining, dark bases | 0.5–2 ms with temporal reprojection | the standard; costly next to our 1.2 ms grass |
| Voxel / SDF (Nubis³ 2023) | sculpted, fly-through | high | for flying games |

Key ideas from the volumetric papers, in case we build one:

- **Shape**: a 2D weather map (coverage, type) times a height gradient per
  cloud type, eroded by a low-res Perlin-Worley 3D texture and a
  high-frequency Worley detail texture (Schneider 2015).
- **Lighting**: Beer's law along a few steps toward the sun,
  "powder" darkening at edges facing the sun (Schneider 2015), a two-lobe
  HG phase (forward + back), and multiple-scattering octaves (Wrenninge
  2013: sum of attenuated copies with reduced extinction and phase
  anisotropy). Jendersie & d'Eon 2023 give a better phase function for
  clouds and fog (HG + Draine blend fitted to Mie, analytic).
- **Cost control**: render at quarter resolution and reproject, with 1/16
  of the pixels marched each frame (Schneider 2015); Godot's sky shader has
  `AT_QUARTER_RES_PASS` / `AT_HALF_RES_PASS` for exactly this, though
  without reprojection. A compositor effect (as SunshineClouds2 does) can
  reproject.
- **Cloud shadows on the ground**: a 2D shadow map from the weather map
  along the sun direction. Godot has no light cookie on
  `DirectionalLight3D`, which plugins wait for, but we don't need one: the
  terrain, grass and flowers are our own shaders, so a global
  `cloud_shadow` texture multiplied into the sun term is enough. Moving
  cloud shadows across the meadow are probably the biggest visual win of
  the whole sky topic for the least cost, and they also work with the
  photo clouds (a 2D coverage map that matches the cards roughly).

### Atmosphere and clouds: how independent?

Mostly independent. The atmosphere *produces* light (sun colour, sky
ambient, haze) and the clouds *consume* it, so choosing Hillaire doesn't
rule out any cloud option. Read in SunshineClouds2 `a73a80b` (2026-09-05):

- **Sun light: no work needed.** It reads colour × energy from the
  `DirectionalLight3D`s it tracks (`SunshineCloudsDriver.gd` L256–L261).
  If the atmosphere sets the sun light, the clouds follow.
- **Ambient: we feed it.** It is a fixed colour (`cloud_ambient_color` ×
  `cloud_ambient_tint`), not taken from the sky. We would set it each frame
  from the atmosphere's sky light (one LUT value, or the fitted zenith
  colour).
- **Haze: an overlap to switch off.** It has its own small Rayleigh/Mie
  march (`sampleAllAtmospherics`, a 40 km atmosphere) and applies it to the
  clouds and, by default, to the ground (`fog_effect_ground = 1`). With
  Hillaire's aerial perspective that would haze the ground twice. Set
  `fog_effect_ground` to 0 and give the clouds' haze our colour
  (`atmosphere_color`, or `use_environment_fog` with the fog colour the
  atmosphere sets). Hillaire's aerial perspective at the clouds' real
  distance would mean editing its shader.
- **Floating origin:** it has `origin_offset`, which `WorldOrigin` can
  drive.

Neither atmosphere choice changes these, which depend on the cloud choice:

- **Clouds drawn in a compositor effect are missing from the sky
  cubemap**, so an overcast sky doesn't darken the ambient light or the
  reflections. Clouds drawn in the sky shader (the photo cards, a
  ray-march in the sky shader) are in the cubemap.
- **Pass order:** SunshineClouds2 runs at `PRE_TRANSPARENT`. The grass
  and flower cards draw later, in the alpha pass, so its ground haze
  would miss them (another reason to switch that off). Our post effects
  (sun shafts, motion blur) run at `POST_TRANSPARENT`, after it, so the
  shafts see its clouds.
- **Cloud shadows** on the meadow need the clouds' density as a 2D map.
  SunshineClouds2 has none; our own clouds or the photo layer can supply
  one.

Doing the atmosphere first keeps the cloud question open. Clouds we write
ourselves could read the atmosphere's LUTs directly; adopted clouds get
the light through parameters set every frame.

## Photo fidelity with procedural clouds (2026-10-20)

The photo cards look real because they are real: measured light, real
shapes at every scale. Volumetric clouds are dynamic (parallax, drift,
lighting by the sun's position, shadows) but fall short in three places:
multiple-scattering light (inner glow, dark edges, bright bases), detail at
the right scales, and temporal noise. Note the comparison so far is against
SunshineClouds2's untuned defaults (heavy overcast, fixed grey ambient).

Ways to get both, cheapest first:

1. **Split by distance.** Volumetric overhead and to the middle distance,
   where parallax, drift and shadows show; photo cards in the far bands
   (`CloudField.DefaultBands`, 10–200 km), where photos are at their best
   and nothing moves visibly anyway. Flight simulators and open-world games
   combine a volumetric layer with distant impostors the same way. The work
   is the seam: matching colour, haze and coverage where one hands over to
   the other.
2. **Better volumetric light and data.** Most of the "CG look" is light,
   not shape: a multiple-scattering approximation (Wrenninge octaves,
   Hillaire 2016), sky ambient from the atmosphere instead of a fixed grey,
   the Jendersie & d'Eon phase function. Shapes from simulation data instead
   of noise (Nubis³ voxel clouds from fluid sims; the CVPR 2025 paper below
   publishes 1000 simulated cumulus density fields).
3. **Relightable baked cards (6-way lighting).** Path-trace simulated clouds
   offline (Blender Cycles, Mitsuba) from six light directions and store the
   result in card textures; at run time the card blends the six by the sun
   direction. Standard for smoke (Unity's VFX Graph "six-way lighting",
   also used for clouds). Photographic fidelity where the bake is good, a
   sun that can move, but no parallax or morphing inside a card. Our photo
   cards can't be relit: their light is baked into the photo. Links:
   [Unity blog](https://unity.com/blog/engine-platform/realistic-smoke-with-6-way-lighting-in-vfx-graph)
   (the workflow from Houdini or EmberGen to the engine),
   [Unity manual](https://docs.unity3d.com/Packages/com.unity.visualeffectgraph@17.6/manual/six-way-lighting.html)
   (texture layout and shading),
   [O3DE six-point lighting tutorial](https://www.docs.o3de.org/docs/learning-guide/tutorials/rendering/six-point-lighting-tutorial/)
   (another engine's shader, readable),
   [Real-time Neural Six-way Lightmaps](https://arxiv.org/abs/2604.03748)
   (Li et al. 2026: lightmaps predicted per frame from a ray-marched
   guide, so they follow the camera; no code found).
4. **Neural radiance for the volumetric light.** Radiance-predicting
   networks replace the multiple-scattering march: Deep Scattering
   (Kallweit et al. 2017, offline), MRPNN (Hu et al. SIGGRAPH 2023, real
   time), MRBNN (SIGGRAPH 2026, 4–5× faster, open renderer
   [PeterZs/MRBNN](https://github.com/PeterZs/MRBNN)). Path-traced quality
   of the light, but CUDA on NVIDIA and a non-commercial license: nothing
   for an RX 6800 in Godot now; one to watch.
5. **Generative models.**
   - *Sky images*: SkyGAN (Mirbauer et al., CGF 2024) generates HDR cloudy
     sky domes from a clear-sky model plus a GAN trained on HDR fisheye
     photos; Deep Dynamic Cloud Lighting (Satilmis et al., C&G 2025)
     predicts how such a sky changes over time. Offline image generators,
     for sky domes and image-based lighting.
   - *Diffusion as a per-frame filter* (StreamDiffusion img2img, generative
     rendering from G-buffers): StreamDiffusion reaches ~90 fps at
     512 × 512 on a whole RTX 4090; independent frames flicker, and the
     temporally stable variants are far slower (StreamV2V 20 fps on an A100,
     FrameDiffuser 0.3 fps, AlayaRenderer-Flash 31 fps on an H200). Not on
     an RX 6800 next to the game.
   - *Diffusion asynchronously, for the sky only*: the sky changes slowly,
     so a model would not need to run every frame. Render the volumetric
     clouds into a low-resolution sky panorama, img2img it toward photo
     clouds (conditioned on the volumetric's coverage and depth so the
     shapes stay put), and crossfade to the result every few seconds. The
     hard parts: consecutive generations must agree (clouds must drift,
     not morph or jump), the output is LDR while the sky needs HDR around
     the sun, the result must stay lit by our sun and haze, and it shares
     the GPU with the game. Training data: HDR sky photos are available
     (the Laval HDR sky database, SkyGAN's data), but there are no pairs of
     volumetric renders and matching photos, so it would be an unpaired
     translation or a ControlNet-style conditioning. A research project,
     not a feature. Cheap to test the look first: SD-Turbo img2img in
     Python on volumetric screenshots, offline.
   - *Generated 3D density* (Light Transport-aware Diffusion Posterior
     Sampling, CVPR 2025, trained on simulated cumulus): density fields
     for a volumetric renderer, generated offline. Feeds option 2.

Recommendation: 1 now (it keeps the best of what we have), 2 as the
volumetric's own improvement, 3 if relightable photo-quality cards are
wanted. Neural and generative routes: an offline look test first, no
engine work until it convinces.

Sources: [Deep Scattering](https://jannovak.info/publications/DeepScattering/index.html),
[MRPNN](https://sites.cs.ucsb.edu/~lingqi/publications/paper_mrpnn.pdf),
[SkyGAN](https://onlinelibrary.wiley.com/doi/10.1111/cgf.14990),
[Deep Dynamic Cloud Lighting](https://arxiv.org/abs/2304.09317),
[StreamDiffusion](https://openaccess.thecvf.com/content/ICCV2025/papers/Kodaira_StreamDiffusion_A_Pipeline-level_Solution_for_Real-Time_Interactive_Generation_ICCV_2025_paper.pdf),
[StreamV2V](https://arxiv.org/pdf/2405.15757),
[FrameDiffuser](https://arxiv.org/pdf/2512.16670),
[RGBX-Next](https://arxiv.org/pdf/2608.13929),
[Light Transport-aware Diffusion Posterior Sampling](https://arxiv.org/abs/2501.05226),
[Unity six-way lighting](https://unity.com/blog/engine-platform/realistic-smoke-with-6-way-lighting-in-vfx-graph).

## Godot projects

All MIT unless noted. None is a drop-in for us: our sky is coupled to the
grass (`sky_common`), the presets and the floating origin. They are
reference code to read, as we did for the grass.

- [voithos/godot-precomputed-atmosphere](https://github.com/voithos/godot-precomputed-atmosphere)
  (33 ★, Godot 4.4.1): **the closest match.** Hillaire 2020 with compute
  shaders for the LUTs, a sky shader reading them (so the radiance
  cubemap and ambient follow), and a compositor effect for aerial
  perspective and height fog on geometry. Read first.
- [CryDot42/XoDot PR #18](https://github.com/CryDot42/XoDot/pull/18)
  (merged 2026-09-30): a Godot *fork* with Hillaire 2020 built into the
  renderer (`AtmosphereSkyMaterial`, LUTs in `AtmosphereRD`, an aerial
  perspective volume in Forward+, light tinted by transmittance,
  ray-marched clouds). Moving to a fork is not an option, but its renderer
  code is a reference for doing the aerial perspective inside the scene
  pass instead of as a post effect.
- [Bonkahe/SunshineClouds2](https://github.com/Bonkahe/SunshineClouds2)
  (617 ★, Godot 4.4+, active): volumetric clouds as a compositor effect
  with compute ray marching, lower resolution plus upscaling, procedural or
  painted clouds, MSAA support. No ground shadows yet (waits for cookies).
  The best candidate if we want volumetric clouds without writing them;
  first bench it on the RX 6800 against the grass budget.
- [TokisanGames/Sky3D](https://github.com/TokisanGames/Sky3D) (916 ★,
  Godot 4.3+, GDScript): full day/night cycle (sun, moon with phases,
  stars, fog, clouds changing with the time). Not physically based in the
  Hillaire sense; worth reading for the *time-of-day plumbing*: what it
  drives from the sun's elevation (fog, ambient, cloud colours, moon light)
  and the night sky. By the Terrain3D authors.
- [MMqd/godot-nishita-sky-with-volumetric-clouds](https://github.com/MMqd/godot-nishita-sky-with-volumetric-clouds)
  (Godot 4.0): Nishita ray-marched per pixel plus ray-marched clouds,
  moon phases and eclipses, Milky Way. Self-described as "performance
  heavy". A readable reference for moon and night.
- [llama-nl/top-sky](https://github.com/llama-nl/top-sky) (new, one
  commit): Nishita-style per-pixel integration with ozone, sun limb
  darkening, moon phase terminator, stars with twinkle. Small and
  readable; untested.
- [rlsl0422/godot-simple-sky](https://github.com/rlsl0422/godot-simple-sky)
  (Godot 4.7+): volumetric clouds + scattering + ocean; 26 ms on an MX450,
  little traction. Skip.
- Godot's own `PhysicalSkyMaterial`: Preetham. No twilight, so not for a
  day cycle; the quick A/B against ours if we want one.
- [Zylann/godot_atmosphere_shader](https://github.com/Zylann/godot_atmosphere_shader):
  planet atmospheres seen from space; not our case.

Paid or closed itch assets (GameIdea's volumetric sky, Almios' day/night
sky) were not looked into.

### Outside Godot: Nightscape (read 2026-11-18)

[WeebLabs/Nightscape](https://github.com/WeebLabs/Nightscape) (MIT,
[live demo](https://weeblabs.github.io/Nightscape/)): a night flight just
above a moonlit cloud deck, one WebGL 2 / Three.js page (`index.html`,
~4400 lines), meant to run for hours as a live wallpaper. Most of its work
went into clouds that never shimmer, boil or pop. Read at its first public
commit; line numbers below are `index.html`'s.

**What makes it cheap: a frozen world.** The moon never moves, the clouds
never drift, and the world is a 320 × 320 unit tile repeated forever (every
noise has whole cycles per tile). So almost everything is baked once at
load, on the GPU, in chunks across frames:

- **Cloud shape** as a signed-distance-like field (deck, cumulus,
  cumulonimbus in smooth unions) in a 256 × 96 × 256 3D texture that wraps
  with the tile. At render time: one bake read plus one live octave of fine
  billowing (`shapeSD`, ~L640). The README puts the gain at ~5.5× on the
  cloud pass against building the field per sample.
- **Optical depth towards the moon** (a ~300 unit march per voxel, so tall
  clouds cast long soft shadows), **optical depth straight up** (ambient
  occlusion in basins and under cloud bodies), and how much light from below
  gets through (the town glow on the deck's underside), in the same texture.

**How it differs from SunshineClouds2** (our Volumetric mode,
`docs/volumetric-clouds.md`):

| | SunshineClouds2 | Nightscape |
|---|---|---|
| Shape per sample | 4–5 noise reads plus curl noise, rebuilt every frame | one baked read plus one detail octave |
| Empty space | fixed steps, a random offset per pixel and frame | skips by the baked distance, cut to a fifth (near anvils the field changes up to 6.7× faster than true distance) |
| Sunlight | a second march towards each light at **every** cloud sample: its main cost | two crisp local samples towards the moon, then the baked optical depth beyond; from 55 to 80 units out it blends to the bake alone (`lightAt`, ~L1040) |
| Ambient | a fixed colour | a height gradient times occlusion from the baked upward optical depth |
| Scattering | one Henyey-Greenstein lobe, powder | per octave a two-lobe HG mix, three multiple-scattering octaves, powder that fades when backlit |
| Stability | noisy per frame, accumulated over frames | samples on world-fixed planes; a still camera gives identical frames |

**Techniques worth taking:**

1. **Baked light volume: local crisp samples plus a coarse bake beyond.**
   This is the light volume of the old hybrid cloud lighting plan (removed
   2026-12-21; see git history), working: sharp
   edges from two short samples at the point, the long shadow from a
   low-res volume, and a distance blend to bake-only. The reference to read
   when that plan starts.
2. **Multiple-scattering octaves**, about ten lines (~L1188):
   `e = ph0·exp(−od·σ) + 0.34·ph1·exp(−od·σ·0.40) + 0.14·ph2·exp(−od·σ·0.17)`,
   each `ph` a 70/30 mix of a forward and a back HG lobe, the forward one
   weaker each octave (g 0.80, 0.42, 0.20). Our notes put most of
   SunshineClouds2's gap to the photo clouds on the light (multiple
   scattering, ambient): a small patch to its `sampleLighting` result in our
   vendored copy is a cheap test.
3. **Sky occlusion from an upward optical depth** instead of a fixed
   ambient colour: SunshineClouds2's fixed one gave grey-blue shadow sides
   at golden hour.
4. **World-anchored sample planes** (~L1079–L1209), for clouds the camera
   moves through or close past: samples sit on planes of constant world z,
   spacing 0.06 units doubling at 5, 10, 20, … units out; over the far half
   of each band every other plane fades out; near a surface the step drops
   to a twice-as-fine set of planes; the density ramp at edges widens with
   distance; the far limit fades over its last 45 units. Its history shows
   why each piece is there (README, "Development history" 5–10 and 16).
   Our clouds are mostly far off and seen from the ground, so SunshineClouds2's
   jitter plus accumulation is probably enough; keep this for later.
5. **Temporal accumulation and adaptive resolution** as usual (depth
   reprojection, 3 × 3 neighbourhood clamp; 26–80 % resolution from frame
   times). Nothing new for us.

**What doesn't carry over:**

- The bakes rely on the static moon and clouds. Our sky plan has a moving
  sun (`docs/sky-todo.md`, "Time of day") and drifting clouds, so a light
  volume must be rebaked as they change: incrementally, a few slices a
  frame, since the sun moves slowly. Nightscape never pays that.
- Its view is from just above a near deck that fills the screen; ours looks
  up at distant clouds, where cards (photo, six-way) suit better than a
  full march.
- WebGL fragment shaders in one file: ideas to port, not code to vendor.

## Papers and talks

Atmosphere:

- Hillaire, *A Scalable and Production Ready Sky and Atmosphere Rendering
  Technique*, EGSR 2020. Reference code:
  [sebh/UnrealEngineSkyAtmosphere](https://github.com/sebh/UnrealEngineSkyAtmosphere).
  **The one to follow.**
- Bruneton & Neyret, *Precomputed Atmospheric Scattering*, EGSR 2008;
  Bruneton's 2017 rewrite with documented code:
  [ebruneton/precomputed_atmospheric_scattering](https://github.com/ebruneton/precomputed_atmospheric_scattering)
  (also the source of Hillaire's parameterisations and the ozone layer).
- Hillaire, *Physically Based Sky, Atmosphere and Cloud Rendering in
  Frostbite*, SIGGRAPH 2016 course: atmosphere and clouds together, units,
  exposure.
- Nishita et al., *Display of the Earth Taking into Account Atmospheric
  Scattering*, SIGGRAPH 1993: the base of the per-pixel shaders.
- Preetham et al. 1999, Hošek & Wilkie 2012: analytic models, daylight only.
- Wilkie et al. 2021, Vévoda et al. 2022, *Prague Sky Model*:
  [PetrVevoda/pragueskymodel](https://github.com/PetrVevoda/pragueskymodel);
  a ground truth to compare our LUTs against (also in the `colour` Python
  library), not for real time.

Clouds:

- Schneider, *The Real-Time Volumetric Cloudscapes of Horizon Zero Dawn*,
  SIGGRAPH 2015 Advances; *Nubis: Authoring Real-Time Volumetric
  Cloudscapes with the Decima Engine*, 2017;
  [Nubis Evolved](https://www.guerrilla-games.com/read/nubis-evolved) 2022;
  [Nubis Cubed](https://www.guerrilla-games.com/read/nubis-cubed) 2023
  (voxel clouds).
- Högfeldt, *Convincing Cloud Rendering*, Chalmers MSc 2016 (Frostbite):
  a detailed, implementable write-up of the 2015 approach.
- Wrenninge et al., *Oz: The Great and Volumetric*, SIGGRAPH 2013 talk:
  the multiple-scattering octaves approximation.
- Jendersie & d'Eon, [*An Approximate Mie Scattering Function for Fog and
  Cloud Rendering*](https://research.nvidia.com/labs/rtr/approximate-mie),
  SIGGRAPH 2023 talk.
- Bouthors et al., *Interactive Multiple Anisotropic Scattering in
  Clouds*, I3D 2008: the physics behind glories, dark edges and silver
  linings.

Night:

- Jensen et al., *A Physically-Based Night Sky Model*, SIGGRAPH 2001: moon,
  stars, airglow, the Purkinje shift (night scenes look blue).

## Godot specifics to keep in mind

- A sky shader that changes every frame (time of day, moving clouds)
  re-renders the radiance cubemap. `Sky.process_mode` decides how: the
  incremental mode spreads it over frames, real-time limits the radiance
  size to 256. Measure it; today the clouds already animate, so part of
  that cost is already paid.
- Sky shaders can render in half and quarter resolution passes
  (`AT_HALF_RES_PASS`, `AT_QUARTER_RES_PASS`), sampled with `HALF_RES_COLOR`.
- Sky shaders read up to four directional lights (`LIGHT0_*`), already used
  for the split sun (`CanopyShadow`).
- Godot's fog `fog_aerial_perspective` blends toward the sky's radiance
  cubemap, not a proper per-pixel in-scattering; a known complaint is that
  it doesn't blend into the sky seamlessly. Hillaire's aerial perspective
  volume is the fix, as a compositor effect (voithos) or sampled in our
  own terrain and grass shaders (we own all the large surfaces).
- No light cookies on directional lights: cloud shadows go into our own
  shaders (see above).
