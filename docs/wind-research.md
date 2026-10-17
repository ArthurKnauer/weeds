# Wind and wind–grass interaction — research notes

How real wind moves over grass, how games and papers fake it, and what would
make *Endless Meadow*'s wind more realistic. Compiled 2026-10-15.

## What we had (before R1)

- **Gust field:** one seamless 512 px FastNoiseLite texture (3 octaves),
  sampled twice (gusts, and a 4.3× finer "ripple"), translated as a frozen
  pattern along a slowly wandering direction (`wind.gdshaderinc`,
  `WindController.cs`). Mirrored on the CPU for the wind sound.
  R1 replaced it on 2026-10-15 (see "R1 as built" below).
- **Blade response:** the bend is a direct function of the field at the
  blade, `strength · (gust² · 1.25 + ripple · 0.2)`, plus a per-blade sine
  flutter (`grass_bend` in `grass_common.gdshaderinc`). No state, so no
  inertia, overshoot or recovery.
- **Interaction:** the player pushes blades aside while near; they spring
  back instantly when the player moves on.

## Sources and how they were read

| # | Source | Read from | Confidence |
|---|---|---|---|
| 1 | Raupach, Finnigan & Brunet, *Coherent eddies and turbulence in vegetation canopies: the mixing-layer analogy*, 1996 | Formulas as quoted by #2 | Medium (second hand) |
| 2 | Tse et al., *Wind-driven water motions in wetlands with emergent vegetation* ([arXiv 1601.07960](https://arxiv.org/pdf/1601.07960)) | Full text | High |
| 3 | Py, de Langre & Moulia, *A frequency lock-in mechanism in the interaction between wind and crop canopies*, JFM 2006 | Abstract and the summary in #4 | Medium |
| 4 | Gosselin & de Langre, *Destabilising effects of plant flexibility in air and aquatic vegetation canopy flows*, FIV 2008 | Full text | High |
| 5 | Py, de Langre, Moulia & Hémon, *The mixing layer instability of wind over a flexible crop canopy*, C. R. Mécanique 2004 | Full text, skimmed | High |
| 6 | Habel, Kusternig & Wimmer, *Physically Guided Animation of Trees*, Eurographics 2009 ([PDF](https://www.cg.tuwien.ac.at/research/publications/2009/Habel_09_PGT/Habel_09_PGT-draft.pdf)) | Full text, section 5 | High |
| 7 | Stam, *Stochastic Dynamics: Simulating the Effects of Turbulence on Flexible Structures*, Eurographics 1997 ([PDF](https://www.dgp.toronto.edu/public_user/stam/reality/Research/pdf/eg97.pdf)) | Full text, sections 1–4 | High |
| 8 | Sousa, *Vegetation Procedural Animation and Shading in Crysis*, GPU Gems 3 ch. 16 ([web](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)) | Chapter text | High |
| 9 | Jahrmann & Wimmer, *Responsive Real-Time Grass Rendering*, I3D 2017 | Already in `grass-rendering-research.md` | High |
| 10 | Feeley, *Interactive Wind and Vegetation in God of War*, GDC 2019 ([vault](https://gdcvault.com/play/1026036/Interactive-Wind-and-Vegetation-in), [80.lv](https://80.lv/articles/santa-monica-studio-showed-how-interactive-wind-and-vegetation-were-made-for-god-of-war/)) | Article summary only (talk is video) | Low: topics known, numbers not |
| 11 | Rockenbeck, *Blowing from the West: Simulating Wind in Ghost of Tsushima*, GDC 2021 ([vault](https://gdcvault.com/play/1027124/Blowing-from-the-West-Simulating)) | Abstract and press summaries | Low |
| 12 | Unity, *Book of the Dead: wind* ([blog](https://unity.com/en/blog/industry/book-of-the-dead-quixel-wind-scene-building-and-content-optimization-tricks)) | Blog text | High (but it is about trees and pivots) |

A summarising web tool misdescribed #6 (it invented "Perlin noise, 2–4 Hz,
damping 0.3–0.5" for grass); everything below on #6 comes from the PDF
text itself.

---

## What real wind over grass looks like

### W1. The visible waves are canopy-scale eddies, not the gusts themselves
Wind over a canopy has an inflection in its speed profile at the canopy top
(slow inside, fast above). That profile is unstable like a mixing layer: it
rolls up into **Kelvin–Helmholtz eddies** (#1, #2, #4). Each eddy pushes a
patch of plants down as it sweeps by. This is *honami*: the travelling
waves on wheat, rice and grass fields (#2, #3).

- **Spacing:** successive eddies are `Λx ≈ 8 Ls` apart, where
  `Ls = U(h) / (dU/dz at h)` is the shear length at the canopy top (#1 via
  #2). For a 1–2 m reed canopy #2 found `Ls ≈ 0.58 m`, so `Λx ≈ 4.6 m`.
  Ls scales with canopy height, so short meadow grass has proportionally
  shorter waves (a metre or two for knee-high grass, by that scaling — not
  measured).
- **Speed:** the eddies travel at about **1.8 × the wind speed at the
  canopy top** (`Uadv ≈ 1.8 U(h)`, #1 via #2), i.e. faster than the air
  in the canopy.
- **Shape:** they are 2D rolls, so the wave **crests run across the wind**,
  not as round blobs.

### W2. The plants pick the rhythm: lock-in
Py et al. measured that honami occurs **at the plants' own free-vibration
frequency, independent of wind speed** (#3, quoted in #4). The eddy
frequency "locks onto" the plant frequency when the two are close, and
the plants' flexibility also shortens the most amplified wavelength (by
~25 % for alfalfa in a 3 m/s wind, #5). Consequence: stronger wind makes
the waves **bigger, not faster**. Stiffer or shorter plants wave faster.

### W3. Gusts are a separate, larger scale
On top of the canopy eddies, the atmospheric surface layer brings gusts of
tens to hundreds of metres that change the mean speed over seconds. Their
energy spectrum is broad and falls off at high frequency; #6 uses
`Pw(f) ∝ vm / (1 + f/vm)^(5/3)`. Not checked in this session (general
boundary-layer knowledge): such gusts are elongated along the wind, and
their pattern evolves as it travels rather than drifting as a frozen
picture.

### W4. A blade is a damped oscillator, not a weathervane
Each plant responds to the force like a damped harmonic oscillator (#6,
#7): it lags the gust, overshoots and swings back. Its amplitude spectrum
(#6, eq. 15) peaks at its resonance and is the wind spectrum times
`1 / ((2π(fh² − f²))² + (2π f γh)²)^½`. With little damping the
resonance shows as visible rhythmic swaying; heavily damped plants follow
the wind with a smooth lag and their motion looks like `1/f²` noise (#6).
Natural frequency falls with length (#6 gives `fh = 2.55 L^-0.59` for
leafy branches; not for grass, but the trend holds).

---

## How it is done in graphics

### G1. Scrolling noise + per-instance sine (our current model)
Crysis (#8): a per-instance wind vector from placed wind sources ("like
lights"), main bending along it with length preservation
(`normalize(newPos) * length`), plus "detail bending" from four smoothed
triangle waves (frequencies 1.975, 0.793, 0.375, 0.193) with per-vertex
phase. Ghost of Tsushima grass is reported to use scrolling 2D noise for
gusts (#11, low confidence). Cheap, stateless, but the response has no
dynamics and the field is isotropic.

### G2. Spectral synthesis: noise with the right spectrum (stateless)
Stam (#7) and Habel (#6): instead of integrating physics, **generate the
motion directly** from its expected spectrum. Habel's recipe:
1. Take 2D Gaussian white noise `G(x, y)` in the frequency domain.
2. Multiply by the radial response `Vh(r)` = wind spectrum × oscillator
   response (W3, W4).
3. Inverse FFT → a tileable **2D motion texture**.
4. Each plant samples it along its own straight line through the texture
   at `t · m⃗` (a random direction, irrational slope so it never repeats).
   Because the spectrum is radially symmetric, every line gives a 1D signal
   with exactly the wanted spectrum. Changing `|m⃗|` per plant shifts its
   resonance frequency.
5. Pre-filter: pad the spectrum ×4 so linear texture filtering is smooth;
   cover `fmax = 2 fh`.

This gives physically shaped sway, per-plant frequencies and no visible
loop, with one texture fetch per plant and no state. It does not produce
travelling waves on its own (each plant is independent).

### G3. Simulated wind field (stateful)
God of War (#10) runs a **wind fluid simulation** around the player with
placeable "motors" (character actions, explosions) and "receivers"
(vegetation reading it), so the player sees their actions in the wind.
Ghost of Tsushima (#11) drives grass, cloth and particles from one
mostly simple wind model (a vector towards the goal) plus "vorticles" for
local swirls. Unity's *Book of the Dead* (#12) drove wind strength from the
wind sound's volume. #10 and #11 details could not be checked (video only).

### G4. Per-blade physics with memory (stateful)
Jahrmann (#9): each blade's tip is a state integrated each frame
(gravity, recovery, wind), with an alignment and uprightness factor for
the wind and a "collision strength" that makes trampled grass stay down
and recover slowly. 0.55 ms for 168k blades on a 2013 laptop GPU.

---

## What fits *Endless Meadow*

Ordered by realism gained per effort. Each keeps the CPU wind field for
the sound working (it can keep sampling the driving field).

### R1. Shape the gust field like real wind (shader + noise only, cheap)
- **Two scales instead of one noise:** a large, slow *gust envelope* (W3)
  that sets the local strength, times a *honami band* (W1): crests across
  the wind, wavelength a few metres (scaling with `blade_height`), moving at
  ~1.8× the canopy wind, i.e. faster than the envelope.
- **Anisotropy:** stretch the envelope along the wind and the honami band
  across it, instead of isotropic FBM.
- **Evolution:** let the pattern change while it travels (two layers
  crossfaded, or a slice through tiling 3D noise), so gusts form and die
  instead of sliding past unchanged.
- **Lock-in (W2):** stronger wind raises the amplitude, not the wave
  frequency; derive the honami frequency from the plants' stiffness.

The wind view (key 2) shows the result directly. Affects
`wind.gdshaderinc` and `WindField.cs` together (parity test).

**R1 as built (2026-10-15).** `wind.gdshaderinc` samples the noise three
times per blade: two gust samples in the frame of the *mean* wind direction
(fixed while the direction wanders, so the pattern never swings around the
world origin), stretched 2× along the wind, the second 1.37× larger, turned
90° and moving at 0.7× the speed; their mean (contrast restored) is the
envelope. A third, slow sample (120 m tile) groups and bends honami crests:
`cos²` crests across the wind, 2.5 m apart, 0.8 Hz whatever the strength,
added as `envelope × wave × 0.6` and faded out from 30 to 60 m (sparse far
blades would alias). The far terrain sheen uses the mipmapped envelope. The
field is gustier than before: per unit strength the 5th–95th percentile is
0.08–0.84 (was 0.16–0.83), the median 0.35 (was 0.40; the motes' reference
followed). Every setting is in F7 → Wind; key 2 shows the field.

### R2. Give each blade a damped response (stateless, moderate)
Habel-style (G2): a precomputed motion texture (a `tools/` script with
NumPy FFT, like the ground textures) sampled per blade along its own line,
added on top of the field bend. It replaces the sine flutter with motion
that lags, overshoots and has a resonance per blade height (taller blades
slower, flowers stiffer). One extra fetch per blade.

**R2 as built (2026-10-16).** `tools/build_sway_texture.py` bakes
`assets/wind/blade_sway.exr`: two N(0, 1) fields (along and across the
wind) whose spectrum along x is high-passed turbulence (f^-5/3 tail) times
the response of a damped oscillator (damping 0.15) at 16 cycles per tile.
`grass_sway` reads it along a line per plant at f / 16 tiles per second:
the honami frequency for a plant `blade_height` tall, scaled by
`blade_height / height` and `1 / sqrt(wind_bend)`, ±15 % at random, and
swinging as `(height / blade_height)^sway_height_stiffness` (default 1: a
blade whose thickness grows with its length tilts in proportion to it). It
replaces the sine flutter at the same standard deviation. Unlike Habel, the
spectrum is not isotropic. A line through a 2D field sees the spectrum
projected onto it, and an isotropic resonance ring projects to slow drift
at ~35 % of the peak. Here the spectrum runs along x and is narrow across,
and plants drift 0.1–0.2 rows per column, so their motion has the wanted
spectrum and does not loop. +0.03 ms grass over the sine. The sine and its
toggle (key 4) were removed on 2026-10-17.

### R3. Simulate the canopy around the player (stateful, biggest change)
A grid around the player (e.g. 256² cells at 0.25 m = 64 m) where each
cell is a damped oscillator for the canopy's bend, driven by R1's field
and coupled to its neighbours, updated each frame in a compute shader or a
ping-pong viewport. It gives, in one mechanism:
- real inertia and overshoot of whole patches (W4);
- waves that propagate and interfere (W1) instead of a sliding picture;
- **persistent trampling**: the player's push writes into the grid and
  recovers over seconds (G4, #9's force map);
- a place to add other forces later (God of War's motors, G3).

Blades inside the grid read the bend from it, blades outside fall back to
R1. Costs: a per-frame simulation pass, a texture fetch per blade, and the
floating origin must shift the grid. The sound would keep reading R1's
field on the CPU.

**R3 as built (2026-10-15), wind only.** `CanopySim.cs` and
`canopy_sim.gdshader`: 256² cells of 0.25 m around the player, RGBA half
floats (bend xz, velocity xz) in two SubViewports that take turns, one step
per frame (clamped to 1/30 s). World cell (x, z) lives in texel
(x mod 256, z mod 256), so walking and the floating origin never move
data; cells entering the window start at their target. Each cell is a
damped spring towards R1's bend (`wind_amount_detail` × direction) with the
honami frequency as its natural frequency (W2: the plants set it; one
setting for both), a damping ratio and a coupling term `c² ∇²` to its
neighbours (see "Defaults" below for the values).
The plants read the state finished last frame, fading to R1 over the
window's outer 6 m; the flutter and the player's push stay per blade. Over
6 s at one cell the simulated bend swings as much as the target (std 0.20
vs 0.20) but changes ~30 % less from frame to frame: the spring smooths the
crests' harmonics. Off (key 3, `--canopy-sim=off`) renders as before.

## Defaults and where they come from (2026-10-15)

Our grass is 0.7 m tall (`blade_height`), the height of the alfalfa
(0.69 m) and wheat (0.68 m) that Py, de Langre & Moulia measured
([JFM 2006, table 1](https://yakari.polytechnique.fr/Django-pub/documents/py2006rp-1pp.pdf)),
so their numbers carry over well.

| setting | value | basis |
|---|---|---|
| honami frequency = the plants' sway frequency | 1.0 Hz (was 0.8) | Measured: alfalfa 1.05 Hz (0.8–1.5), wheat 2.5 Hz (2–3); cereals average 1.37 Hz ([Plant Methods 2019](https://link.springer.com/article/10.1186/s13007-019-0437-5)). Soft leafy grass is closer to alfalfa than to stiff wheat stems. Honami runs at this frequency, whatever the wind (f/f0 = 1.06 for alfalfa, 0.81 for wheat). |
| wavelength | 2.5 m (kept) | Measured 1–4 plant heights, longer in stronger wind; one wheat example 1.4 m at 2.2 Hz, travelling 3.1 m/s. 2.5 m = 3.6 heights, a breezy day. Crests travel 2.5 m/s. |
| damping ratio | 0.15 (was 0.5) | Single wheat shoots: 0.08, "high" for a structure ([Berry et al., Birmingham](https://research.birmingham.ac.uk/en/publications/determination-of-crop-dynamic-and-aerodynamic-parameters-for-lodg)). Leaves and neighbours add some in a dense canopy: 0.15 is our estimate, not a measurement. Overshoot after a quick push: 62 % (was 16 %); ringing fades within about a second. |
| spread to neighbours | 1.0 m/s (was 1.5) | Not measured. Lower keeps a wavelength's own frequency near the plants' (at 1.5 m/s the coupling detuned 2.5 m waves by 17 %). |
| gust travel speed | 7 m/s at strength 1 (kept), × sqrt(strength) since 2026-10-18 | Gusts are carried by the wind, so they travel at the wind's speed; the bend goes with the drag (about the wind speed squared), so the speed goes with the square root of the strength: 3.5 m/s at 0.25, 12 m/s at 3 (`docs/visual/2026-10-18-gust-speed`). Consistency check: honami travel at about 1.8 × the wind at the canopy top (Raupach et al. via Tse et al.), so 2.5 m/s crests mean ~1.4 m/s there; the canopy top typically sees a fifth to a third of the wind higher up, i.e. 4–7 m/s, about the gusts' 7 m/s. |

**Resonance without a seam.** At the plants' frequency a spring answers
1 / (2 × damping) = 3.3 times as strongly as to a steady push. The
simulation therefore drives the springs with the waves' *swing* scaled by
2 × damping (their mean push unchanged): near the player the honami comes
out as strong as the wind field draws it beyond the window, but as a
resonance that keeps ringing after the push. Measured over 10 s at three
cells: mean bend 0.275 / 0.391 / 0.317 simulated against 0.276 / 0.398 /
0.316 in the wind field, swing (std) 0.15 / 0.24 / 0.23 against 0.13 /
0.24 / 0.20.

Not modelled yet: the wavelength growing with the wind (it would need the
crest phase reworked, since a changing wavelength shifts crests far from
the origin).

### Also worth doing (already in `todo.md`)
Wind response by blade orientation and uprightness (#9): blades edge-on
to the wind or already flattened move less.

## Recommendation

Start with **R1**: it is the largest visual change per hour (honami is what
makes a field read as "wind" from a distance), stays stateless and cheap,
and the new wind view and tuning panel are ready to judge it. Then **R3**
if inertia and lasting footprints are wanted; it subsumes most of R2's
benefit near the player. R2 is the choice if per-blade sway quality
matters more than interaction.
