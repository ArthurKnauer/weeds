# Torch on T (2026-12-23)

T lights a flickering, flame-coloured omni light 1 m above the player's eyes (`scripts/Torch.cs`, `--torch`); Ctrl+T now stops sun, moon
and stars, Shift+T is still the full freeze. F7, Image, "Torch": brightness, reach, colour, flicker, height, shadows.

- **Flicker:** smooth sines, 0.62 to 1.17 of the brightness, the same every run, on the scaled time, so Shift+T stops it.
- **Exposure:** its brightness is on the screen's scale. At the night's pre-exposure a real torch would be a white-out. By day it falls to
  an eighth, as the camera closes.
- **Night blue:** by its absolute luminance torchlit grass would count as starlit and turn blue. The Purkinje pass works out from the
  depth how much of a pixel's light is the torch's and leaves that alone; sky and distance keep their blue.
- **The clouds' addon** lights only what it is given, so it does not get the torch.
- **Out:** 0 px differ from the build without it (day and night, above the key hint).

| GPU ms, night, 1600x900, clouds on, two runs | |
|---|---|
| frame without it | 4.362, 4.366 |
| torch | +0.131, +0.131 |
| torch with shadows | +0.423, +0.415 |

**Outdated, see `../2026-12-23-torch-shadows/`** (on by default; the blades did not cast here). No shadows by default: they cost three times as much again and hardly show in the grass (`shadows-off-on.jpg`); F7 has them.
Without them it also lights the soil between the blades.

The grass at this hour costs 0.55 ms with the torch out, over the 0.52 budget made for golden hour: known (task C1), not from this.
The Purkinje pass measured 0.039 to 0.044 ms with its depth read, 0.034 on 2026-12-22 (another build and pose).
