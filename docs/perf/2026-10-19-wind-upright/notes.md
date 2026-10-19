# Wind response by uprightness (G8)

**Change.** `grass_bend_asked` (`grass_common.gdshaderinc`) now scales the
wind's sway by `mix(1, upright, wind_upright)`, with
`upright = 1 - smoothstep(0, 1.25, length(lean + push + trampled))`: a blade
already bent flat by its lean, the player's push or the trail sways less.
New uniform `wind_upright` (0–1, default 0), F7 → Wind → "Blades" → "less
sway when bent flat". Shared with the flower cards (no row for them).

**Bench** (`--fixed-fps 60 --disable-vsync -- --bench=5`, 1080p, project AA,
RX 6800 / RADV), two runs each:

| | grass | frame with grass | frame without |
|---|---|---|---|
| before | 0.640 / 0.640 ms | 2.090 / 2.092 ms | 1.450 / 1.452 ms |
| after (`wind_upright` 0) | 0.638 / 0.641 ms | 2.092 / 2.094 ms | — |

Noise ~0.003 ms; no change. Budget 0.70 ms: OK. No shader errors.

**Image diff.** `before.png` vs `after.png`: 0 pixels differ (AE 0). With
the default temporarily set to 1 (not saved): 64 724 pixels (3.1 %) differ
from `before.png`, so the term takes effect. How the motion looks is for
the user to judge with the slider.
