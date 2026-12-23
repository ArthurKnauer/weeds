# Licences of what the project uses

A record of what is third-party in the repo and under which terms, made 2026-12-23. **It is not legal advice.**
The project is not for sale for now; this keeps the facts for the day it is.

Every statement comes from a file in the repo (named in "Documented in") or from the source's own page (marked
"page", checked 2026-12-23). Where the repo holds no record: "not documented". Those are listed in
"To clear before selling" at the end.

Commercial use: **yes** (the licence allows it), **unclear**, **no**.

## Engine, packages, tools

| Item | Where | Author / source | Licence | Credit | Commercial | Documented in |
|---|---|---|---|---|---|---|
| Godot Engine 4.8 (.NET) | not in the repo; `project.godot`, `export_presets.cfg`, `GrassField.csproj` (`Godot.NET.Sdk/4.8.0`) | Godot Engine contributors, https://godotengine.org | MIT (page: github.com/godotengine/godot, LICENSE.txt) | The licence text and Godot's third-party notices go with a shipped build (Godot's own requirement; not recorded in the repo) | yes | not documented in the repo |
| Godot.NET.Sdk 4.8.0, GodotSharp (NuGet, the project's only package; `dotnet list package` shows GodotSharpEditor as auto-referenced) | `GrassField.csproj` | Godot Engine contributors | MIT (same repo) | as above | yes | not documented |
| .NET 10 (`net10.0`) | `GrassField.csproj` | Microsoft | not documented; not checked | | not checked | not documented |
| Python build tools (numpy, pillow, opencv-python, OpenEXR; `tools/`) | `tools/*.py` | various | not documented; they run on the developer's machine and none is shipped | | not checked | not documented |

## Addons

| Item | Where | Author / source | Licence | Credit | Commercial | Documented in |
|---|---|---|---|---|---|---|
| SunshineClouds3 0.3 (vendored, with our "Meadow patch" changes) | `addons/SunshineClouds3/` | David House, https://github.com/Bonkahe/SunshineClouds3 (commit `6d2d09a`, 2026-11-13) | MIT, (c) 2025 David House | The copyright and licence text must stay with the copies | yes | `addons/SunshineClouds3/VENDOR.md`, `addons/SunshineClouds3/LICENSE.txt` |
| Precomputed Atmospheric Scattering, inside SunshineClouds3: `AtmosphereDefinitions.glslinc` and `AtmosphereFunctions.glslinc` are his `definitions.glsl` and `functions.glsl` (code unchanged, comments condensed); `AtmosphereHeader.glslinc` is glue for his model.cc | `addons/SunshineClouds3/Compute/atmosphere/` | Eric Bruneton, (c) 2017 | BSD 3-clause (text begins "Redistributions of source code must retain...") | Copyright notice and disclaimer in source and in binary distributions; no endorsement | yes (BSD 3-clause) | `addons/SunshineClouds3/Compute/atmosphere/LICENSE.txt`, header of `AtmosphereHeader.glslinc` |
| Tuning panel | `addons/tuning_panel/` | the project's own (README: "written on 4.7"; no third-party source named) | not applicable; own work | none | yes | `addons/tuning_panel/README.md` (says nothing on licence or author; assumed own, not documented) |

## Assets

| Item | Where | Author / source | Licence | Credit | Commercial | Documented in |
|---|---|---|---|---|---|---|
| Milky Way map `milky_way.png` (1024x512, baked from NASA's "Deep Star Maps 2020" `hiptyc_2020_4k.exr` and `milkyway_2020_4k.exr`) by `tools/build_milky_way.py` | `assets/milky_way/` | NASA Goddard Scientific Visualization Studio, Ernie Wright, https://svs.gsfc.nasa.gov/4851. Its faint stars come from ESA Gaia DR2 (ESA/Gaia/DPAC); also Hipparcos-2, Tycho-2, UCAC3 | A NASA work: NASA's media guidelines say images and texture maps "generally are not subject to copyright in the United States", NASA to be acknowledged, no implied endorsement. **Open:** ESA offers the Gaia data under CC BY-NC 3.0 IGO; the repo's notes say none of that data is here, only NASA's published picture of it, blurred. Whether the NC term reaches a map drawn from the data is not settled in the repo | "NASA/Goddard Space Flight Center Scientific Visualization Studio"; star data credit as in the README | **unclear** (NASA side yes; Gaia NC question open) | `assets/milky_way/README.md`, `docs/visual/2026-12-22-milky-way/notes.md` |
| The brightness scale of that map, fitted to the Pioneer 10/11 photometer maps (Gordon et al. 1998, ApJ 498, 522) | numbers in `tools/build_milky_way.py`, `scripts/MilkyWay.cs` | Gordon et al. | three fitted numbers, none of their pixels in the repo; their page reserves all rights (notes) | cite the paper | yes for the numbers (facts); not checked further | `assets/milky_way/README.md`, same notes |
| Moon texture `moon.png` (128x128 crop of the LRO Wide Angle Camera nearside mosaic) | `assets/moon/` | NASA / GSFC / Arizona State University, "Moon nearside LRO.jpg" on Wikimedia Commons | public domain as a NASA work (README) | NASA/GSFC/ASU (courtesy) | yes | `assets/moon/README.md` |
| Yale Bright Star Catalogue, 5th ed. as `bsc5.txt` (9096 stars, converted) | `assets/stars/bsc5.txt` | Hoffleit & Warren 1991, NASA ADC / CDS V/50, downloaded from http://tdc-www.harvard.edu/catalogs/bsc5.html | no licence stated; "freely redistributed and generally treated as public-domain data" (our notes; the file's header says "Public scientific data, no licence restrictions"). Fallback named: HYG (CC BY-SA 4.0) | Hoffleit & Warren | unclear (no stated licence; scientific data) | `assets/stars/bsc5.txt` (header), `docs/visual/2026-12-22-moon-stars/notes.md` |
| Tansy flower cards: `tansy_strips.png` (albedo + alpha), `tansy_normal.png`, `tansy_material.png`, `tansy_strips.json`, cut by `tools/build_plant_cards.py` from a photographed plant texture set | `assets/tansy_cards/` | The tool's docstring says the input is a "Textures.com 'Weeds' style" set (`~/Documents/assets/Tansy`, outside the repo). The seller and licence of the set are not recorded | not documented | not documented | **unclear** | not documented (only the tool's docstring names the kind of source) |
| Ground textures `meadow_noise.png`, `ground_detail.png`, `ground_detail_normal.png` | `assets/ground/` | generated by `tools/build_ground_textures.py` (own procedural noise) | not applicable; own work | none | yes | script docstring |
| Blade sway texture `blade_sway.exr` | `assets/wind/` | generated by `tools/build_sway_texture.py` (own work; method after Habel 2009, see below) | not applicable; own work | none | yes | script docstring |
| Noise textures of the clouds `CurlNoise.tga`/`.res`, `curl_noise_packed.png`, `NoiseComposite.res` | `addons/SunshineClouds3/Compute/NoiseTextures/` | part of SunshineClouds3 | MIT, as the addon | as the addon | yes | `addons/SunshineClouds3/VENDOR.md` (the addon as a whole) |
| Screenshots in `docs/images/*.jpg` | `docs/images/` | the project's own renders | not applicable | none | yes | `CLAUDE.md` |

No fonts, sounds, music, 3D models or HDRIs are tracked in git (`git ls-files` finds none). The photo-cloud textures once used ("Resource Boy - Cloud Textures" sits in `~/Documents/assets`, outside the repo) are not tracked; `docs/handoff-2026-12-21-clouds3-only.md` says the tests still use "photo cards" of an older mode, but no cloud photograph is in `git ls-files`.

## Ideas, formulas and code read elsewhere

"Idea" means reimplemented in our own code from a paper or from reading a source; no code copied.
"Copied" means source text taken over.

| Item | Where in the repo | Source | Licence | Kind | Documented in |
|---|---|---|---|---|---|
| Sky-view / aerial-perspective / multiple-scattering LUT method of the physical sky; defaults of the air (Rayleigh, Mie, ozone) | `shaders/sky.gdshader`, `shaders/atmosphere_maths.gdshaderinc`, `shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc`, `scripts/Atmosphere.cs`, `scripts/AtmosphereLuts.cs` | Sebastien Hillaire, "A Scalable and Production Ready Sky and Atmosphere Rendering Technique", EGSR 2020; the reference code https://github.com/sebh/UnrealEngineSkyAtmosphere (NewMultiScattCS, default air constants), (c) 2020 Epic Games, MIT (page) | MIT (reference code); the paper's method is free to implement | formulas and constants after sebh's code, in our GLSL/C#; source comments cite "sebh". Whether text was copied line for line is not recorded | `docs/hillaire-sky-plan.md`, comments in the files |
| Transmittance LUT mapping (u from shortest to longest ray) | `shaders/atmosphere_maths.gdshaderinc`, `scripts/Atmosphere.cs`, `SunshineClouds3.gd` | Bruneton's model, via sebh | BSD 3-clause (Bruneton), MIT (sebh) | idea/mapping reimplemented; the verbatim code is the addon's `AtmosphereFunctions.glslinc` above | comments |
| Bruneton constants in `SunshineClouds3.gd` (wavelengths, ozone cross section, solar irradiance table "from Bruneton's demo.cc") | `addons/SunshineClouds3/SunshineClouds3.gd` | Eric Bruneton, demo.cc | BSD 3-clause | numbers copied; covered by his notice in `Compute/atmosphere/LICENSE.txt` if that file is kept with the addon | comments in the file |
| Cloud droplet phase function (equation 3) | `shaders/cloud_light.gdshaderinc`, `scripts/CloudLight.cs` | Jendersie and d'Eon, "An Approximate Mie Scattering Function for Fog and Cloud Rendering", SIGGRAPH 2023 Talks, https://doi.org/10.1145/3587421.3595409 | a paper; a published formula; the repo records no code licence for the paper | idea (formula) | source comments, `addons/SunshineClouds3/VENDOR.md` ("Droplet phase") |
| Draine phase function (2003), Henyey-Greenstein, Cornette-Shanks | `shaders/cloud_light.gdshaderinc`, `SunshineClouds3.gd`, `shaders/atmosphere_maths.gdshaderinc` | published formulas | textbook | idea (formula) | source comments |
| Cloud lighting and motion techniques: three scattering orders, adaptive step, sturdy history (Catmull-Rom), light grid, paraboloid curvature, analytic flow, undulating base, octave warp, motion-adaptive interlace | `addons/SunshineClouds3/` ("Meadow patch" marks), `scripts/TurnInterlace.cs`, `scripts/VolumetricClouds3.cs` | Tailfin, https://github.com/felixpy/tailfin (read 2026-12-19/21) | MIT (our notes `docs/sky-todo.md`; page) | ideas: "Port its ideas, not its code" (`docs/sky-todo.md`); source files named in comments (`cloud-raymarch-shader.ts`, `cloud-resolve-shader.ts`, `cloud-motion.ts`) | `addons/SunshineClouds3/VENDOR.md`, `docs/clouds3-tailfin-comparison.md`, `docs/sky-todo.md` |
| Bounced light in the clouds: sunlight gathered from neighbours in a coarse grid, read once per pixel | `addons/SunshineClouds3/Compute/SunshineClouds3BouncedLight.glsl`, `SunshineClouds3Raymarch.glsl` | Tailfin, https://github.com/felixpy/tailfin (`cloud-volume.ts`, `cloud-scattering.ts`, at `c9e70a3`), whose grid and scattering draw on Cloud Lab, https://github.com/lovisdotio/cloud-lab | MIT, (c) 2026 Felix Yang; MIT, (c) 2026 Lovis Odin | idea; our own code (other sampling pattern, falloff and scale) | `addons/SunshineClouds3/VENDOR.md`, `docs/tailfin-update-2026-12-23.md` |
| Backlit cloud glow (`cloud_glow`) | SunshineClouds3 raymarch | FableFlight, https://github.com/FableFlightTeam/FableFlight (`src/shaders/clouds.wgsl`) | MIT (our notes, `docs/sky-todo.md`; not checked on the page) | idea | `addons/SunshineClouds3/VENDOR.md`, `docs/sky-todo.md` |
| Blade sway as a texture along a line, a damped oscillator | `assets/wind/blade_sway.exr`, `shaders/grass_common.gdshaderinc` (`grass_sway`) | Habel 2009 (named in `tools/build_sway_texture.py`) | a paper | idea | `tools/build_sway_texture.py`, `docs/wind-research.md` |
| Grass techniques: Ghost of Tsushima-style blades, other Godot grass projects | `shaders/`, `scripts/` | 2Retr0/GodotGrass (MIT), Hexaquo grass rendering series (tutorial text; its code CC BY-SA), read 2026-10-17 | as stated in `docs/reference-projects.md` | ideas only; no code copied is recorded | `docs/reference-projects.md`, `docs/todo.md` |
| Night sky brightness (zodiacal/airglow numbers), Purkinje shift, star colours | `scripts/MilkyWay.cs`, `scripts/PurkinjeShift.cs`, `scripts/StarCatalogue.cs` | published measurements (Gordon et al. 1998 and others named in `docs/visual/2026-12-22-*`) | facts | idea / numbers | `docs/visual/2026-12-22-milky-way/notes.md`, `docs/sky-research.md` |

Not used, per `docs/sky-research.md`: a sky renderer under a non-commercial licence (the page says it is CUDA on NVIDIA); and a Milky Way map summed from the Gaia archive itself (CC BY-NC 3.0 IGO).

Not searched file by file: the many other shader comments that name a paper. Those formulas are ideas, not copied code, as far as the comments say.

## To clear before selling

1. **NASA "Deep Star Maps 2020" / ESA Gaia DR2** (`assets/milky_way/milky_way.png`). NASA's side is open to commercial use with acknowledgement; ESA licenses the Gaia *data* CC BY-NC. NASA's images are drawn from that data. Decide whether the baked map is covered by NASA's terms or by Gaia's NC term; if in doubt, ask NASA SVS or ESA, or drop the map (the sky keeps the bright-star catalogue). Not settled in the repo.
2. **Tansy cards** (`assets/tansy_cards/`): the seller and licence of the photographed set are not recorded; if it is a Textures.com download, its licence on commercial games must be read and filed here. Not documented. A placeholder (user, 2026-12-23): replace it before a release, or clear it.
3. **Yale BSC5** (`assets/stars/bsc5.txt`): no licence stated by the source; treated as public scientific data. Fallback named in the notes: HYG (CC BY-SA 4.0).
4. **Tuning panel** (`addons/tuning_panel/`): the README has no author or licence line; add one (own work, presumably).
5. **Godot and .NET notices**: shipped builds need Godot's licence and third-party notices; .NET and the Python tools' licences are not recorded.
6. **Notices in a shipped build**: the MIT (SunshineClouds3) and BSD (Bruneton) texts, and NASA's credit, need to reach the player (credits screen); the game has none (not found in the repo).
7. **Papers and open-source projects**: the repo records "ideas, not code" for Tailfin, FableFlight and the papers; the sky shaders after sebh's code are not stated as a rewrite or a copy. If any of it was copied line for line, MIT (c) 2020 Epic Games would need its notice.
