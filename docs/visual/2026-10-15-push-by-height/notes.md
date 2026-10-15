# Player push follows plant height

The player's push used to bend every plant equally. The push now scales with
the share of the plant above `push_min_height` (h0, default 0.2 m), the
part the legs and body sweep. Feet step between and over shorter blades:

    reach(h) = clamp(1 - h0 / h, 0, 1)

| plant height | 0.2 m | 0.3 m | 0.4 m | 0.6 m | 0.825 m (default canopy) | 1.5 m |
|--------------|-------|-------|-------|-------|--------------------------|-------|
| reach        | 0     | 0.33  | 0.5   | 0.67  | 0.76                     | 0.87  |

Blades use their grown height and flower cards use card height × scale.
`push_min_height` is under Wind › Walking through in the tuning panel.

## Image diff (spawn, `--screenshot`)

1147 px differ (0.08 %). They are all in the blades next to the player at
the bottom of the frame, which now part a little less (reach ≈ 0.76 for the
default canopy). Nothing else changes.

## Bench (RX 6800, `--bench=5`)

Grass 1.182 ms, budget 1.30 ms: OK. No shader errors. This is not a
performance change: there is one extra divide per plant.

## Tuned defaults

After trying it in game, the grass (`Mat_grass` in main.tscn) uses
`push_min_height = 0.4` and `push_strength = 0.6`. Flowers keep the shader
defaults (0.2, 1.0). With h0 = 0.4 the reach is 0 up to 0.4 m, 0.33 at
0.6 m, 0.52 at the default 0.825 m canopy and 0.73 at 1.5 m.
