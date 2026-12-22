# Physical moon and stars (sky-todo 1b item 4), 2026-12-22

Before: the hand-tuned night. The moon was always full and opposite the sun, 1.6° wide (six times too
big), a directional light of energy 0.3 (1/6 of the sun's). The stars came from a hash, one per cell of a
220² grid on each cube face: random places, brightness `2.5·2^(−7u)`, two tints, twinkling, faded in by `sky_night`.
After: everything in the sun's units, with physical ratios.

## Stars: Yale Bright Star Catalogue

- **Source:** Yale Bright Star Catalogue, 5th revised edition (Hoffleit & Warren 1991; NASA ADC / CDS
  catalogue V/50). Downloaded as `bsc5.dat` from http://tdc-www.harvard.edu/catalogs/bsc5.html (the CDS FTP
  copy returned 404).
- **Licence:** no licence is stated. It is a NASA-ADC-distributed scientific catalogue, freely
  redistributed and generally treated as public-domain data. Credit Hoffleit & Warren. If a clearer licence
  is ever needed, HYG (CC BY-SA 4.0) is the fallback.
- **In the repo:** `assets/stars/bsc5.txt`, 9096 stars: RA and Dec in degrees (J2000), V and B−V (0.60 for
  the 310 without B−V). The 14 entries without a position (novae and removed objects) are dropped.
  Conversion (bytes of the BSC5 format):
  `ra=(RAh[75:77]+RAm[77:79]/60+RAs[79:83]/3600)·15`, `dec=±(DEd[84:86]+DEm[86:88]/60+DEs[88:90]/3600)` (sign at [83]),
  `V=[102:107]`, `B−V=[109:114]`.
- **Bake** (`scripts/StarCatalogue.cs`, at start-up, about 6 MB of VRAM): the stars go into the cells of a cube
  in equatorial coordinates, 6 × 256² cells (about 0.35° each). Each texel holds the star's irradiance over
  the sun's, `10^(−0.4(V+26.74))`, times its colour (rgb), plus its place in the cell (8 bits per axis). Of the
  stars, 319 (3.5 %) share a cell with another. They are close doubles under about 0.35°, mostly faint
  companions, and they are merged into the brighter star's place with their light kept (a unit test checks
  this to 0.1 %).
- **Colour:** B−V → temperature (Ballesteros 2012) → black body → CIE 1931 (Wyman–Sloan–Shirley fit) →
  linear sRGB, divided by the sun's (B−V 0.65 is white), luminance 1.
- **Rendering** (`sky.gdshader` `stars()`): the pixel's direction is rotated into the equatorial frame
  (`star_basis`, `SkyEphemeris.EquatorialToScene`: latitude, plus a sidereal time from the sun's RA and the
  hour). The shader looks up the pixel's cell and the 3 toward its nearest corner. Each star is a Gaussian,
  σ = 0.6 px, whose integral is the star's irradiance, so its light does not depend on the resolution. The
  project's bloom spreads the brightest. Multiplied by the transmittance LUT along the ray (stars dim and
  redden toward the horizon) and by `atmo_solar_irradiance`, which carries the pre-exposure. There is no hand
  fade: by day the stars are skipped only where even Sirius would be under 1/1000 of the sky (they would not
  show anyway). There is no twinkle.
- **Night glow:** airglow, zodiacal light and the unresolved stars, 21.6 V mag/arcsec² →
  1.9·10⁻⁹ × the sun's irradiance per steradian. It is added to the sky and to the radiance cubemap, so a
  moonless night is not pure black.

## Moon

- **Place** (`SkyEphemeris.MoonDirection`): on the ecliptic, at the sun's longitude + 360° · age / 29.53 d,
  through the same equatorial → scene rotation as the stars. `-- --moon=<age days>` sets the age (0 is new,
  14.77 is full, the default). The ±5° inclination, parallax and eccentricity are left out.
- **Brightness:** Allen's phase curve `V = −12.73 + 0.026|i| + 4·10⁻⁹ i⁴`. The full moon is **1/401 800 of the
  sun** (2.49·10⁻⁶: 0.25 lux against 100 klux); the quarter is 0.091 of full; the new moon is 0. The colour is
  the sun's × the regolith's B−V 0.92 tint (`MoonTint`, slightly red).
- **Light:** `SceneSettings.PhysicalMoon`. This is the sun-light model (`Atmosphere.SunLight`: K·W·T through
  the transmittance) along the moon's direction × the phase ratio. The directional light is whichever of the
  sun and the moon is brighter. They cross where both are faint, so there is no hand switch height any more.
- **Sky:** a second sky-view LUT (`atmo_skyview_moon`) is lit by the moon (the same pass, with the moon's
  parameter block) and added to the sky, the radiance cubemap (Godot's ambient) and the far ground's light
  (`atmo_ground_sun` includes the moonlight).
- **Disk:** the mean radius is 0.259° (about 8 px across at 1600 × 900). It uses the LRO photo normalised to its
  mean and Lommel–Seeliger shading (`2 cos i / (cos i + cos e)`: a flat full moon, a soft terminator). It is
  divided by the law's disk mean (`moon_disk_scale`), so the disk's light follows the phase curve. Its physical
  radiance is irradiance / Ω = 15 580 × irradiance. For the eye's local adaptation it rolls off toward
  `moon_disk_max` = 8 (`x/(1+x/8)`, before the photo's detail): at night the full moon would otherwise be
  ~10⁵ × the meadow. By day and in twilight it is under the roll-off, so it is physical against the sky. It is
  dimmed and reddened by the transmittance LUT (see moonrise).

## Pre-exposure (the eye's adaptation)

The full moon is 1/400 000 of the sun, too dark for half-float buffers if it is left to the tonemap's
exposure. Instead `AtmosphereLuts.PreExposure` scales every source alike: the sun and moon lights, the LUT
build's solar irradiance (and so the sky, the sky light read back, the clouds' ambient), the sun and moon
disks, the stars and the night glow. Ratios stay physical. `DayExposure.PreExposureTable` (log-linear over
the sun's elevation): 1 from −3° up (**day images unchanged, pixel for pixel**: the default golden-hour shot
matches exactly), 60 at −6°, 10³ at −9°, 8·10³ at −12°, 6·10⁴ from −15°. The night value was chosen so that the
full moon lights the meadow as the old hand-tuned moon did. `DayExposure.Table` (the tonemap exposure) is
unchanged.

**Exposure at night:** the moonlit meadow under a full moon at 27° reads as before (linear mean of the
meadow band 0.00175 against 0.00169). Under a new moon the meadow is near black (5·10⁻⁵, lit only by the
night glow, ~1/400 of the full moon), as it is in reality. Purkinje shift (scotopic blue) is not done: the
moonlight renders the sun's colour, slightly reddened (physically right; to the eye it would look bluer).
That is left as an option.

## The red-brown moonlit cloud cut-outs: cause and fix

The "cut-outs" were the **gaps between the clouds**, showing the sky behind. Measured in
`night-fullmoon-before`, a gap was linear (0, 0, 0) with stars, next to a moonlit cloud at
(0.023, 0.042, 0.104). The clouds were lit by the fake moon at 1/6 of the sun, but the sky had no moonlight
at all: it was only the sun's twilight sky view. At twilight's exposure 5 that sky is a dark red-brown near
the horizon, hence red-brown holes in bright clouds. Fixed by the moon's own sky view: the gap is now
moonlit blue (0.016, 0.037, 0.073) beside a cloud at (0.104, 0.081, 0.057), about 2.4 × brighter by
luminance, as moonlit (or sunlit) cumulus against its sky. A related latent fault was fixed too: the
clouds' sun tint (`CloudSunTint`, the transmittance ratio cloud height / ground, up to ×4) was taken along
the sun even when the moon was the light. It now follows the light (`AtmosphereLuts.LightDirection`).

## Screenshots (1600 × 900, `--fixed-fps 60`, `--background`)

| pose | flags | changed pixels (>1 %) |
|---|---|---|
| night-fullmoon | `--sun=19,0,52 --yaw=-86.5 --pitch=18` (full moon 27° up, ahead) | 3.5 % (sky gaps, clouds' colour) |
| night-newmoon | same `--moon=0 --clouds=off` (before: the old full moon, no flag) | 2.4 % (stars, the meadow goes dark) |
| twilight | `--sun=16.5,0,52 --yaw=121 --pitch=5` (sun −5.3°) | 9.7 % |
| moonrise | `--sun=16.5,0,52 --yaw=-58.6 --pitch=3 --clouds=off` (full moon at +5.2°, red at the horizon) | 9.7 % |
| star-closeup | 480 × 270 crop at (560, 60) of night-newmoon, 1:1 | |
| default (golden hour, day) | none | **0 pixels** |

Committed: `*-before-after.jpg` (before left, after right). The PNGs stay local.

## Cost (RX 6800, `--bench=5 --bench-quick` at the night-fullmoon pose, two runs each)

| | before | after |
|---|---|---|
| frame with grass | 1.500 / 1.499 ms | 1.510 / 1.512 ms |
| frame without grass | 0.993 / 0.992 ms | 1.008 / 1.008 ms |
| grass | 0.506 / 0.506 ms (budget 0.52: OK) | 0.502 / 0.505 ms (OK) |
| sky view + sky light compute | 0.027 ms | 0.035 ms (+ the moon's sky view) |

The night sky costs **~0.015 ms** a frame: 0.008 ms for the moon's sky view, the rest for the sky shader's
star lookups and moon disk. The noise is ~0.002 ms. There were no shader errors.

## Not done / limits

- The aerial-perspective froxels and the 8 × 1 sky light read back (the clouds' ambient, grass sky colours)
  are lit by the sun only, so moonlit haze and the moonlit sky's light on the clouds are missing. Godot's
  ambient (the cubemap) does include the moon's sky.
- No Milky Way, earthshine, twinkle or precession (J2000 positions). A star within ~2 px of a cube face's
  edge loses the far side of its Gaussian.
- `docs/hillaire-sky-plan.md` still describes the old night in its history sections. This file is the
  current description.
