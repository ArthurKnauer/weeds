# Spooky Soccer

Skeletons against zombies on a soccer pitch in an endless, wind-swept meadow at golden hour.
Godot 4.7 (.NET), Forward+ renderer. The only external assets are photographed
clouds and tansy, preprocessed into `assets/clouds/` and `assets/tansy_cards/` (see below),
and the mob models in `assets/mobs/` (credits in `assets/mobs/LICENSE.md`).

## Run
Open the folder in Godot 4.7 .NET and press F5, or:

    Godot_v4.7.2-stable_mono_linux.x86_64 --path .

## Share a macOS build

Install the matching Godot 4.7.2 .NET export templates, then on macOS run:

    mkdir -p builds/macos
    touch builds/.gdignore
    /Applications/Godot_mono.app/Contents/MacOS/Godot --headless --path . --export-release macOS "builds/macos/Spooky Soccer.app"

The `macOS` preset exports a release build for both Apple Silicon and Intel,
bundles the .NET runtime, and uses Apple's native `codesign` tool with the
ad-hoc identity `-`. Export on macOS to generate valid signing entitlements;
no Apple developer certificate or notarization credentials are needed.
ASTC texture imports are enabled for Apple Silicon. Tests and unused cloud
addon examples are excluded. Zip the app before transferring it to preserve
its bundle and executable permissions. `builds/` is local and gitignored.

After extracting, move the app to Applications and open it. An unnotarized
test build may require **System Settings → Privacy & Security → Open Anyway**;
see [Apple's instructions](https://support.apple.com/en-us/102445).
Public downloads that avoid this warning need Developer ID signing and Apple
notarization. Choosing Distribution alone does not perform either step.

## Controls
The soccer game starts with **Keyboard assist**: **WASD** moves and faces your
player, **J** passes to the highlighted team-mate or calls for the ball when you
don't have it, **K** shoots (hold to move the target, release to kick), **L** slides and **Space** jumps/heads. The camera automatically
looks at the ball without possession and at the attacking goal when you control it,
even while standing still. WASD stays relative to the view: W runs toward what you see.
There are no manual camera keys in this preset. Turns ease slowly, capped at 65°/s.
When you are between the ball and attacking goal and the ball is in the opponents'
half, the camera eases back and turns toward goal while keeping the ball in view.
J prioritizes safe team-mates in your current movement or aim direction, then attacking
progress and alignment. If every route is blocked,
it keeps the ball. A target outside the view gets a gold arrow at the screen edge.
Assisted passes use a flat ground trajectory, arriving at about 18 m/s, and include
nearby options from 2 m away. They choose their power and lead, recheck their trajectory on input and
launch immediately without waiting for a turn or foot animation. Off the ball, J raises your right
arm for four seconds: a team-mate with possession tries a fast ground pass, checking
opponents along the lane and at its arrival. Intended receivers cushion a
pass at their feet into a dribble. Holding K always shows a white target moving in a
figure eight across the attacking goal, at any distance and even without possession.
The loop extends slightly beyond the posts and crossbar, so release timing can send
a shot wide or high. Releasing K locks the target; power and loft are chosen
automatically. Each release adds bounded angular error, default ±2.5° horizontally
and vertically (about ±2.29 m from halfway, proportionally less close to goal); tune it with
F7 → Mobs → Soccer → Kicks and decisions → your shot error. Off-screen targets get an
edge indicator. The goal marker covers the full possible landing area from this
error, projected onto the goal plane, and grows with range. All aim overlays are
50% transparent, with no text labels or plus cross. While you carry
the ball into the attacking half, forwards seek open diagonal runs ahead and to the
side, with enough running speed to overtake you and offer a pass near goal.
A soft white omni light follows the human player, lighting only ground and vegetation.
The third-person camera follows smoothly in world space, staying at least 1.5 times
your figure's height above its feet, including when following an airborne ball. Mouse movement is ignored in this preset.

**Esc → Keyboard controls + automatic camera** switches back to the mouse controls
below; it is on by default and the choice is saved. The same toggle is also in
**cogwheel → Match**. Menus can be operated with arrows/Tab and Enter/Space.

You join a random team at launch as its left central midfielder. **Esc → Match →
Your team** selects Skeletons or Zombies. With Keyboard assist off, WASD/arrows move, mouse aims, **tap LMB to
pass** (shorter than 0.15 s: to the best team-mate within 35° of where you look, led
to where it runs, low or lobbed over opponents in the way as the NPCs pass; with
nobody there, the weakest kick that way; F7 → Mobs → Soccer → Kicks and decisions),
**hold LMB to charge and release to kick**, **RMB slides** and **Space jumps**; **B** shows what touches the ball (debug view: bodies, kick and take-the-ball zones, header and tackle spheres, the dribble's spring, the goalies' hands) (a jump into a ball in the air heads it: toward the goal when near it, else to a free team-mate). Look down for a low drive or up
for a lob. The third-person body shares the NPCs' collisions, stats and kick
animation, but kicks exactly where you aim (no random aim or strength error), runs 1.5 times as fast (F7 → Mobs → Soccer → Running to the spot), is never stunned, slides twice as fast (F7 → Mobs → Soccer →
Slide tackles) and can walk off the pitch. There are still 11 players per team,
including you.

The pitch is level, with 20–30 cm grass. A ball wholly over a line for 0.3 s is
out; the last touch awards a kick-in, corner or goal kick. The ball rolls on, and
anyone may still kick or slide into it, while everyone takes up their places;
after 2 s the ball and its taker vanish in a puff of smoke and appear on the
spot, the taker behind the ball facing in (you too, when the restart is yours:
then use A to aim left and D to aim right, circling the ball at 150°/s). Only the human taking the
restart enters stationary aiming controls; other players keep their movement,
slide and jump. A/D move the taker around the delivered ball, always facing
through it; W/S raise/lower the launch angle (0–50°, initially 12°). J passes in
that direction (to a team-mate in the aiming cone, or straight ahead), and holding
K charges a kick up to 30 m/s on release. Normal movement and slide return for the
taker after the kick/pass. The delivered ball stays
pinned without collisions until then. The game-start ball has normal collisions. An outward restart, or one that fails to enter the
field within 2 s, gives the opponent a fresh restart at the same spot. A ball coming gently at a player's front is caught (it settles at the feet, into a dribble) rather than stunning it. A low ball in front of you sticks to your feet on an invisible spring while you dribble; a kick, a tackle or anyone else touching it ends that. At a kick-in, corner or goal kick the opponents keep 9.15 m from the ball. A goalie can jump with its hands reaching the crossbar, with its original jump trigger and timing. A goalie catches a ball reaching its hands in its area when it is slow enough (sure below 8 m/s, less often up to 16 m/s, never faster: hard shots beat it; F7 → Mobs → Soccer → Goalies), holds it 1.5 s while its team moves up (nobody can take it meanwhile; stunned, it drops it), then punts it long upfield. Sliding into a skeleton or zombie stuns it; a kick's foot stuns only opponents. Goals count from the front; the ghost carries the scored ball
to the centre spot while both teams line up for the conceding team's kick-off, and play goes on the moment it sets the ball down. Death, twice your size, walks outside the pitch. A black card above each goal shows the score of the team defending it.

The restart guide starts at the ball's actual centre and shows its initial launch
velocity direction; no automatic height or range compensation is added to manual K kicks.

Dribbling counts as the player's latest touch when awarding an out-of-play
restart. A scored ball glows while continuing to fly, fall and bounce normally;
physics pauses only when the ghost picks it up.

The old meadow controls remain available with `-- --spectator`:

WASD move · Shift sprint · RMB dash (hold: a fast flight where you look, up to 1 s; the next waits as long as the dash lasted) · Space jump (platformer style: hold for the full 3.3 m, tap for a hop; it still jumps just after a ledge; steer freely in the air; jump again in the air to fly, jump while flying to drop) · Ctrl or C crouch (hold) · LMB attack (stuns the skeletons and zombies just in front of you for 2 s; at most one per 0.4 s) · F fly mode (look to climb, Ctrl or C down, Shift fast) · V third / first person (third by default: you are Death, floating, scythe in hand) · T stop time (the world freezes, you still move) · H freeze the grass culling (fly away to see what the view drew, blades tinted by draw class) · Mouse look · wind strength in the menu or F7 → Wind ·
F3 stats · F4 perf panel · F5 measure GPU cost per feature ·
1 grass on/off (compare the bare ground with it) · 2 wind view (grass off, the wind field painted on the ground: the bend the grass feels, 2 again the gust pattern without the strength, 2 again off) · 3 wind simulation near you on/off · 4 blades turn into the wind on/off · P shading debug views (albedo, normals, roughness, specular, AO, diffuse / specular light, light through plants, emission, tufts, tuft stiffness, sway frequency, bend; Shift+P back, Ctrl+P to the scene) · F7 live tuning (tabs by subject: Blades, Colour, Light, Ground, Wind, Flowers, Rocks, Mobs (All kinds, a page per kind, and Soccer for the teams' play), Motes, Sky, Fog, Image, each distance next to what it controls; collapsible sections, per-setting reset, Esc closes it; Copy puts changed values on the clipboard) · F11 fullscreen · F12 screenshot

Esc opens the pause menu (it also opens when the window loses focus):
Match (team and soccer controls), World (lighting golden hour / morning, wind), Graphics (fullscreen, motion blur, and
antialiasing: MSAA, FXAA / SMAA, render scale for supersampling, roughness limiter),
Sound & controls, and Debug (overlays, grass on/off, distance markers, variable-rate shading,
and a button for every F-key tool). World, Graphics and Sound & controls settings are kept in `user://settings.cfg`, tuned values in `user://tuning.cfg`.

Tests (need a display; exit code 0 on success):

    Godot_v4.7.2-stable_mono_linux.x86_64 --path . res://tests/run_tests.tscn -- --spectator     # unit + GPU parity tests
    Godot_v4.7.2-stable_mono_linux.x86_64 --path . res://tests/smoke_test.tscn -- --spectator    # end-to-end: plays the main scene
    python3 -m unittest discover tools                                             # asset tools

The smoke test drives the real scene through input actions: walking, sprinting, jumping,
flying, footsteps, walking across a floating-origin shift, teleports up to 250 km away
(bounded chunk counts, chunks placed around the player), detail and lighting presets, the menu
through its widgets, the tuning panel, motes, motion blur and the wind audio. It prints
frame-time percentiles while moving.

Unit tests are methods marked `[Test("readable name")]` in `tests/TestRunner.<Area>.cs`
(sync or `Task`, no arguments); the runner finds them and runs them file by file, in
declaration order. The tests compile only in the Debug configuration the editor uses, not
in exports (`ExportDebug`, `ExportRelease`); give an export preset the exclude filter
`tests/*` so the test scenes and shaders stay out of the pack too.

Debug args, after `--` (all read in `scripts/CommandLine.cs`, whose doc comment lists them too):

- `--team=skeleton|zombie`: choose the human team for this launch.
- `--test-map`: only you (a skeleton) and the ball on the pitch, no other players; also `scenes/test_map.tscn` (F6 in the editor).
- `--spectator`: use the legacy Death/free camera instead of a team slot (grass benches do this automatically).
- `--pos=-48,-14 --yaw=150 --pitch=-10`: start pose in world metres and degrees.
- `--spectator --fly=75`: start flying 75 m above the ground (with `--pitch=-89`: the whole pitch from above).
- `--goalie-hold`: a goalie stands 3 m ahead of you holding the ball for good, to look at its arms.
- `--ghost-near`: the ghost hangs 6 m in front of the camera, facing you, to look at it; `--ghost-near=fetch` tilted along a dive, as it flies to get a ball.
- `--celebrate`: two skeletons (jumping jacks) and two zombies (heads hung) stand 5 m ahead of you, frozen mid-celebration after a goal, to look at the poses.
- `--lighting=Morning`: start with a preset (`golden-hour` finds "Golden hour").
- `--clouds=photo|volumetric|none`: which clouds the sky shows (F7 → Sky → Clouds).
- `--tower-bearing=DEG`: compass bearing of the relit cloud tower, a six-way card (0 north, 90 east; F7 → Sky → Relit tower).
- `--tower-skylight=X`, `--tower-card=res://….json`: the tower's skylight multiplier, another six-way card for it.
- `--msaa=off|2x|4x|8x`, `--screen-aa=off|fxaa|smaa`, `--render-scale=1.5`: start with this antialiasing.
- `--vrs=off|2x1|1x2|2x2|turning`: variable-rate shading mode.
- `--motion-blur=off`: start without the motion blur. `--blur-probe=YAW,PITCH[,FORWARD]`: the blur sees a camera turned by these degrees (and moved forward this many metres) every frame, for screenshots and the bench.
- `--menu`, `--tune`, `--perf`: start with the pause menu, the tuning panel or the perf panel open; `--tune=wind` opens the tuning panel on that tab, `--tune=skeleton` (or `zombie`, `mummy`) on that page of the Mobs tab (`--tune=mobs`: All kinds).
- `--distances`: start with the grass distance markers shown.
- `--shading-view=normal` (or `albedo`, `plant-normal`, `roughness`, `specular`, `ao`, `diffuse-light`, `specular-light`, `transmission`, `emission`): start in a shading debug view (key P).
- `--screenshot=out.png`: captures a frame after 4 s and quits; `--screenshot-delay=10` after 10 s.
- `--banner="Measuring grass performance"`: bold text at the top saying why the window is open; `--banner-seconds=60` adds a countdown to when it closes. Hidden in `--screenshot` captures.
- `--windowed`: stays in a 1600x900 window instead of going to exclusive fullscreen.
- `--background`: starts minimised, never takes focus, muted, the mouse never captured; for test, bench and screenshot runs that should stay out of the way (`scripts/BackgroundRun.cs`).
- `--no-focus-pause`: the pause menu does not open when the window loses focus (automated runs never do).
- `--perf-dump`: runs the per-feature GPU breakdown, prints the panel and quits.
- `--bench=5`: the grass bench (see CLAUDE.md), prints the GPU medians and quits; exit code 1 over budget.
  Pass the engine flag `--fixed-fps 60` too; seconds count at that rate.
- `--wind-view`: starts in the wind view (key 2); `--wind-view=pattern` in its gust-pattern mode.
- `--canopy-sim=off|on`: the wind simulation near the player (key 3).
- `--no-boulders`: leaves the boulders out, e.g. to compare the bench or the grass culling with and without them.
- `--no-mobs`: leaves the wandering mobs out. `--mob-count=N`: this many mobs instead of 50 (e.g. 5000 to profile their step; F7 → Mobs).
- `--mob-kind=skeleton|zombie|mummy`: spawns only that kind instead of the mix (F7 → Mobs → All kinds → Spawn mix). `--mob-near`: the first fill lies within 5–30 m, to see the mobs up close.
- `--wind-wav=out.wav`: records 15 s of the wind sound (plus its driving levels in out.wav.csv) and quits.
- `--only=movement,menu`: smoke test only, the steps to run.

Screenshot, bench, perf dump, wind recording and Movie Maker (`--write-movie`) runs are automated:
they neither load nor save the player's settings and ignore player input.

## Layout
| Path | Purpose |
| --- | --- |
| `shaders/world.gdshaderinc`, `scripts/WorldNoise.cs` | Shared noise and terrain height (the C# file mirrors it on the CPU), in world coordinates; `world_tile_uv` for tiling textures that stay exact far from the start |
| `scripts/PitchSurface.cs` | Shared level pitch/apron and smooth join into the meadow for CPU ground, physics and baked rendering |
| `scripts/SoccerHuman.cs`, `PlayerSoccer.cs`, `SoccerGame.cs` | Human team slot, shared soccer movement/kicks/slides, third-person camera and team selection |
| `scripts/SoccerRestart.cs`, `PumpkinsSoccer.cs` | Last-touch restart awards, the out-of-play delay and restart grace, the ball and taker's teleport to the spot (`Puff.cs`: the smoke), and the ghost's return of the scored ball |
| `scripts/DeathWalker.cs` | Grounded Death NPC patrolling outside the field |
| `scripts/WorldData.cs`, `shaders/world_data.gdshaderinc` | Terrain heights, slope, dryness and clumps baked around the player for the plants (and the terrain's node heights), which fetch them instead of evaluating the noise; roots follow the terrain mesh's triangles |
| `shaders/meadow.gdshaderinc` | Meadow palette (root, two lush greens, dry gold: sRGB globals with colour pickers in the F7 Colour tab) and its variation: hue between bluish green and greenish yellow, saturation and lightness from four noise octaves (0.1, 1, 10, 100 m per texel; globals in the F7 panel), dryness, grass height noise texture |
| `tools/build_ground_textures.py` | Bakes `assets/ground/`: the meadow noise (four tiling Gaussian fields) and the ground detail seen between the grass (soil, moss, thatch masks + normal map) |
| `scripts/WorldOrigin.cs`, `scripts/FloatingOrigin.cs` | Floating origin: scene = world - offset; shifts by whole 256 m steps once the player is 1 km out |
| `scripts/ProcessOrder.cs` | Per-frame update order (`ProcessPriority`): player, floating origin, wind, canopy simulation, then everything else, motion blur last |
| `scripts/NodeRefs.cs` | Node references checked once in `_Ready`: non-nullable exports are required (clear error, node disabled), nullable ones optional |
| `shaders/grass.gdshader`, `scripts/GrassBladeMesh.cs` | Blade shape and shading; the one blade mesh every instance shares |
| `shaders/grass_common.gdshaderinc` | LOD thinning, scatter, wind, player interaction, bending and shadow fade shared by the grass and the flowers |
| `shaders/grass_cards.gdshader` | Alpha-tested cards for the flowers (size range, optional normal/translucency/roughness maps, patch mask, distance fade) |
| `shaders/grass_shading.gdshaderinc` | Plant lighting shared by blades and cards: field normal, roughness, rim, translucency, specular fade, root fade (dark roots lift toward the tip colour with distance; plants only) |
| `shaders/grass_canopy.gdshaderinc` | What the far ground shares with the plants: sky fuzz, root occlusion, the Gaussian height noise (`height_spread`, `height_noise_size`, `dry_growth`) and canopy height, distance filter; global shader parameters (project.godot, F7 global rows), one value for grass, flowers and ground (the flowers keep their own `dry_growth`) |
| `shaders/terrain.gdshader` | Displaced ground: detail texture up close, coloured with the meadow palette, blending into a "grass carpet" colour with distance |
| `shaders/sky_common.gdshaderinc` | Sky colour gradient (global shader parameters), shared by the sky and the grass fuzz |
| `shaders/wind.gdshaderinc` | The wind field (`wind_amount`): gusts stretched along the wind that form and fade as they travel, plus honami waves (crests across the wind at the plants' own frequency, faded with distance); shared by grass, terrain and motes. Background: `docs/wind-research.md` |
| `scripts/WindController.cs` | Global wind shader parameters: direction, strength (set by the menu and F7), gust speed, size, stretch and evolution, honami waves; integrates the gust offsets and the wave phase into a `WindState` |
| `shaders/canopy_sim.gdshader`, `canopy_sim.gdshaderinc` | The canopy simulation near the player: a 256² grid of damped springs (0.25 m cells, 64 m) driven by the wind field and coupled to their neighbours, in wrapping world-cell texels; the plants read it within the window, the wind field beyond |
| `scripts/CanopySim.cs` | Runs the canopy simulation: two half-float SubViewports take turns stepping it, the window follows the player; key 3 toggles it |
| `tools/build_sway_texture.py`, `scripts/BladeSway.cs` | Bakes `assets/wind/blade_sway.exr`, a motion texture each plant reads along its own line (`grass_sway`), so it sways like a damped spring at its own resonance (the honami frequency, higher for shorter or stiffer plants; shorter ones also swing less, F7 `sway_height_stiffness`) |
| `scripts/WindField.cs` | CPU mirror of `wind_amount` (GPU parity test), so the CPU knows every gust; `WindState`, the frame's field parameters as the shaders get them |
| `scripts/WindSynth.cs` | Procedural wind sound: rumble, whoosh (pitch follows gusts), stereo grass rustle |
| `scripts/WindAudio.cs` | Drives the synth from the gusts at the ears and in the grass around the listener |
| `scripts/RoughnessLimiter.cs` | Live access to Godot's screen-space roughness limiter (specular anti-aliasing; Esc menu → Graphics, F7 → Light) |
| `scripts/TuningLayout.cs` | Where every tuning setting lives: tabs by topic, sections, readable labels; grass and ground settings that must match sit side by side |
| `scripts/TuningPanel.cs` | F7 overlay built from `TuningLayout` (flowers and motes listed whole by shader group; grass or terrain uniforms missing from the layout land on an "Other" tab), each row resettable to its scene / project default; Copy puts the changed values on the clipboard; changed values are kept in `user://tuning.cfg` |
| `scripts/TuningPanel.NodeSettings.cs` | The node and project settings the panel tunes besides the shader uniforms (grass fields, wind, canopy shadow and simulation, boulders, mobs, motes, roughness limiter) |
| `scripts/TuningRows.cs` | The panel's row widgets: slider with a typed-number readout, colour, check box, dropdown, each with a reset button; one label column fitted to the longest label |
| `scripts/SunGlobals.cs` | Publishes the sun direction as a global shader parameter |
| `scripts/CanopyShadow.cs` | Soft sun shadows of the grass canopy: splits the sun in two, one light shadowed by a lifted shadow-only copy of the terrain; owns the sun's energy and colour (lighting presets set them through it) and the canopy's fade-out distance |
| `shaders/sky.gdshader` | Gradient sky, sun disk/glow, optional procedural layer, re-lit photo clouds |
| `scripts/Clouds.cs` | Picks the cloud system (photo, volumetric SunshineClouds2, none), F7 → Sky, `--clouds`. Findings: `docs/volumetric-clouds.md`; sky plans: `docs/sky-todo.md`, `docs/sky-research.md` |
| `scripts/CloudLayout.cs` | Physical cloud placement: distance, base altitude, Earth curvature, wrapping drift |
| `scripts/CloudField.cs` | Scatters photo clouds and streams their cards to the sky shader each frame |
| `tools/build_clouds.py` | Turns the cloud photo pack into `assets/clouds/` (texture array + metadata) |
| `tools/cloud_slice.py`, `tools/cloud_uprez.py` | Procedural cauliflower detail for coarse VDB clouds: a 1 s slice preview and the 3D up-rez for the six-way bake (`docs/cloud-detail.md`) |
| `scripts/GrassField.cs` | Chunk streaming + shared LOD MultiMeshes, for blades or cards |
| `scripts/GrassLod.cs`, `scripts/GrassInstances.cs` | The density curve and LOD plan; the shared low-discrepancy instance buffer |
| `scripts/GrassDistances.cs` | Every distance that changes how a grass field renders (LOD switches, thinning, widening, shading filter, shadows, fade), derived live from the field and its material |
| `scripts/GrassDistanceMarkers.cs` | Overlay (Esc menu → Debug, or the F7 panel header): a labelled vertical line at each of those distances, fanned out ahead of the view |
| `scripts/GrassCardMesh.cs` | Star card clumps (the flowers) built from the strip atlas |
| `tools/card_atlas.py` | Shared cropping, colour bleeding and atlas packing for the card tools |
| `tools/build_plant_cards.py` | Turns a photographed plant texture set into card strips + normal and material maps (`assets/tansy_cards/`) |
| `scripts/Terrain.cs` | Grid mesh that follows the player (snapped, so no vertex swimming) |
| `scripts/PlayerJump.cs` | The platformer jump: arc from height and rise time, faster fall, cut on release, apex float, coyote time, jump buffer |
| `scripts/PlayerController.cs` | Kinematic controller grounded on any `IGround`, seen in third person (Death, `PlayerAvatar` driven by `DeathRig`) or first person; its gait drives head bob and footsteps |
| `scripts/DeathRig.cs` | Death, the player's third-person body (`assets/player/death.glb`, exported from `death.blend` by `tools/export_death.py`): floats and bobs, leans into its motion, squashes on jump, landing and crouch; the hood and robe chains jiggle after the head and torso; the scythe swings with the attack's slash |
| `scripts/FootstepSynth.cs`, `scripts/FootstepAudio.cs` | Synthesised footsteps in grass (thud, swish, crackle), played on each footfall |
| `scripts/SettingsMenu.cs`, `scripts/PlayerSettings.cs` | Esc pause menu (World, Sound & controls, Debug tabs); its settings are kept in `user://settings.cfg` |
| `scripts/UiTheme.cs` | The UI look shared by the pause menu, tuning and perf panels (palette, font sizes, panel styles, spacing) as `Theme`s; sizes are at the 1600x900 base, scaled with the window (`canvas_items` stretch) |
| `scripts/MotionBlur.cs`, `scripts/MotionBlurEffect.cs`, `shaders/motion_blur*.glsl` | Camera motion blur: a compositor effect after the transparent pass reprojects depth with last frame's camera and smears along the motion (everything, including the alpha-pass grass and flowers); off while the camera is still |
| `scripts/ShadingRate.cs` | Variable-rate shading of the 3D view; by default 2x2 only while the camera turns fast (Esc menu → Debug, `--vrs`) |
| `scripts/SceneSettings.cs`, `scripts/Presets.cs` | Lighting presets (golden hour is the scene as authored) |
| `scripts/Antialiasing.cs` | MSAA, FXAA / SMAA and render scale of the 3D view (Esc menu → Graphics, `--msaa`, `--screen-aa`, `--render-scale`) |
| `scripts/ShaderGlobals.cs` | Global shader parameters with their current values (Godot cannot read them back at runtime) |
| `scripts/MaterialValues.cs` | A material's shader parameters as it renders (set value, shader default, or the global of that name); approximate comparison (tuning panel) |
| `scripts/IGround.cs` | Walkable-surface interface; `Terrain` implements it via `WorldNoise` |
| `shaders/motes.gdshader` | Drifting motes (GPU particles around the player) carried by the gust field |
| `scripts/Hud.cs`, `scripts/InputActions.cs` | Overlay (controls hint, F3 stats); input bindings (an autoload) |
| `scripts/AppCommands.cs` | App and debug commands by key: grass on/off, wind view, wind simulation, fullscreen, screenshots, the `--screenshot` run; the shared fullscreen check |
| `scripts/ShadingView.cs`, `shaders/debug_view.gdshaderinc` | Shading debug views (P, Shift+P back, Ctrl+P to the scene): plants, ground and the fade ball (`shaders/fade_ball.gdshader`) swap to a shader variant that shows one part of their shading (albedo, normals, roughness, specular, AO, diffuse / specular light, light through plants, emission, tufts by colour, each blade's stiffness, sway frequency and bend in grey), on a black background with a linear tonemap; the scene view keeps the unchanged shaders |
| `scripts/CommandLine.cs` | Reads every command-line flag (the debug args above), the engine's `--fixed-fps` and what counts as an automated run |
| `scripts/MouseCapture.cs` | Owns the mouse mode: free while the menu or tuning panel is open, else captured for mouse look |
| `scripts/PerfPanel.cs` | F4 per-frame ms breakdown (CPU sections, physics, render, GPU passes, per-feature GPU cost), managed allocations per frame and GCs |
| `scripts/GrassBench.cs` | `--bench`: grass GPU cost against its budget per GPU (`GrassBudgetMs`) |
| `scripts/FrameProfiler.cs` | `using var _ = FrameProfiler.Measure("Name");` CPU section timing |
| `scripts/GpuCostProbe.cs`, `scripts/GpuCostFeatures.cs` | Per-feature GPU cost by switching features off one at a time; scene features to switch |
| `tests/` | In-engine tests, incl. GPU/CPU height parity, and the end-to-end smoke test |

## Photo clouds
Source: the *Resource Boy – Cloud Textures* pack (kept outside the project; check its
licence before redistributing). The sprites store the photo's luminance in alpha, so
`tools/build_clouds.py` splits each one into opacity (R) and opacity × brightness (G);
the sky shader re-lights them with the scene's sun and sky colours. To rebuild after
changing the curated list in the script (needs numpy, opencv-python, pillow):

    python3 tools/build_clouds.py "/path/to/Resource Boy - Cloud Textures" --preview /tmp/clouds.jpg
    python3 -m unittest discover tools

Cloud counts, distances, altitudes and widths live in `CloudField.DefaultBands`; the
shader limit `MAX_CLOUDS` must match `CloudField.MaxClouds` (a test checks it).

## Floating origin
Scene coordinates are kept small so the camera and vertices stay steady however far you
go: once the player is more than 1024 m from the scene origin, `FloatingOrigin` shifts the
world by whole 256 m steps. Everything sampled in world space (terrain, meadow noise, wind,
flower patches, cloud placement) adds `WorldOrigin.Offset`, in shaders the `world_origin`
global; nodes that hold scene positions move themselves on `WorldOrigin.Shifted`. Grass
chunks are keyed by world cell and each instance's randoms come from integers (chunk cell,
field seed, instance index), so nothing re-rolls when the origin moves. GPU particles can't
be moved, so the motes restart (pre-warmed) on a shift. The offset is exact as a shader
float up to about 16,700 km from the start.

Each frame the player moves first, then `FloatingOrigin` shifts if needed, so the nodes
that follow the player (terrain, world data, grass, clouds, audio) see this frame's
post-shift position whatever their place in the tree (`scripts/ProcessOrder.cs`).

## Flowers
`Flowers` in `main.tscn` is a second `GrassField` of star cards showing tansy, from the
Textures.com *Weeds Tansy02* set (kept outside the project; check its licence before
redistributing), with its normal, translucency and roughness maps. They share the grass's
height and colour noise, wind and lighting, keep their own colours (palette off) and `dry_growth`, and grow
in drifts (`patch_cover`, `patch_scale`). Each plant is `scale_min`..`scale_max` (0.7..2) times
`CardHeight` (the grass's `blade_height`); they fade out between `fade_start` and `fade_end`
without the alpha boost (`alpha_mip_boost`), so far flower heads melt away instead of
twinkling. To rebuild the atlas:

    python3 tools/build_plant_cards.py ~/Documents/assets/Tansy --name tansy

Soccer diagnostics: run `res://tests/soccer_match.tscn` with
`-- --soccer-match=75 --windowed --background --no-focus-pause --spectator --fly=60 --pitch=-89`
for a real physics match that logs goals, passes (and how many were completed), possession changes, slides, headers and goalie catches;
`--mob-seed=N` plays another match, `--soccer-report=SECONDS` sets how often it prints.
Add `--soccer-match-shot=/absolute/path.png` to capture the final view.
Unit tests accept `-- --test-filter=Soccer` to select matching names/files.

NPC field players now slide tackle opposing dribblers. Tune the burst, recovery,
cooldown, stun immunity and attempt probability in **F7 -> Mobs -> Soccer ->
Slide tackles**. Player RMB uses the same slide tackle.
