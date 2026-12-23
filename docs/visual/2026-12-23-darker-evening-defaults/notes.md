# Darker evening and night by default (2026-12-23)

The user's choice after playing: sunset brightness 1 -> 0.6, night brightness 1 -> 0.25, night blue 1 -> 0.6. The scales are
unchanged, so the first two now sit at the low end of their sliders. For the old look: `--sunset-brightness=1 --night-brightness=1
--night-blue=1`; pictures and benches at a low sun or by night from before this compare only with those flags.

Mean brightness (0 to 1, sRGB grey), 1600x900:

| | sky | ground |
|---|---|---|
| sunset, 20.25 h | 0.420 -> 0.306 | 0.098 -> 0.052 |
| night, 23 h June, full moon | 0.209 -> 0.051 | 0.038 -> 0.003 |

- The evening still only darkens (new unit test on the scene's defaults: rises x1.000 at most, steepest step x0.906 per 1.8 minutes).
- The moonlit meadow is close to black now.
- The golden hour the game starts at (18.5 h) is pixel-identical.
