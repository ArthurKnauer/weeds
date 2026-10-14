# Weaker valley fog, fog and AgX controls in F7

**Problem:** the scene looked low in contrast, more so in morning light. There
is no colour grading beyond AgX and a small adjustment (contrast 1.1,
saturation 1.15). Turning things off one at a time in morning light showed
the cause: the fog. The darkest 1 % of the grass sat at 28 % brightness
with fog and 6.5 % without. Ambient light, glow, tonemapper and adjustment
each moved it by a few points at most.

The culprit is the height fog (`fog_height` −4 m, `fog_height_density` 0.02),
which thickens below −4 m. The spawn lies in a valley at −11.6 m, and about
23 % of the world lies below −4 m, so valleys were veiled even a few metres
from the camera. Morning's fog is denser and a brighter, cooler white, so it
lifted the blacks most.

**Change:**
- `fog_height_density` is 0.005 in both presets (was 0.02): a light valley
  mist instead of a veil. Morning height fog (`morning-height-fog-…png`: 0.02,
  0.01, 0.005, 0 from top left):

  | height fog | darkest 1 % of the grass | median | spread (std) |
  |---|---|---|---|
  | 0.02 (before) | 0.278 | 0.445 | 0.101 |
  | 0.01 | 0.197 | 0.409 | 0.122 |
  | **0.005** | **0.142** | **0.389** | **0.135** |
  | 0 | 0.083 | 0.373 | 0.149 |

  Golden hour: 0.238 → 0.112, median 0.351 → 0.257, spread 0.075 → 0.091. The
  far haze is unchanged (fog density as before).
- **Fog height per preset:** each lighting preset now carries its fog height and
  height density as well as colour and density (`LightingPreset.EnvironmentProperties`,
  the one list `SceneSettings` applies and the tuning panel resets to).
- **F7 → Sky:**
  - **Fog:** on/off, colour, density, height-fog level and thickening, sun
    scatter, sky colour in fog, and depth fog (a clear near field with
    begin/end distances) as a toggle.
  - **Tonemap (AgX) and adjustment:** exposure, AgX contrast, AgX white, and
    the adjustment's contrast and saturation.
  - All rows reset, copy and save like the others. Fog colour, density and
    height reset to the current lighting preset.

**Images:** `before.png` / `after.png` (golden hour) and the morning pair,
default spawn. The grass is clearer, with deeper greens and darker gaps.
Golden hour loses some of its warm haze; raise the height-fog thickening or
the density in F7 to bring it back.
