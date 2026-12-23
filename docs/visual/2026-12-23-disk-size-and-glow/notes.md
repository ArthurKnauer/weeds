# Sun and moon three times their size, and Godot's glow (2026-12-23)

Both defaults are the user's choice.

## Disks: 3x
`sun_disk_size` and `moon_disk_size` 1 -> 3, brightness stays 1. `moon-1x-3x-3x-dimmed.jpg`: moon at 1x, 3x, and 3x at brightness 0.2 (the
user's setting). At 1 the full moon is a white disk in a wide glow. At 0.2 its dark plains begin to show, faintly, and the glow shrinks; it
is still close to white.

Seen on the way: at 3x the sun shows as a faint pale disk through thick cloud (golden hour, just above the horizon). It was there before,
smaller; the clouds let up to 2 % through where the march stops, and the disk is far brighter than that.

## Glow: Godot's on top of our bloom
`glow_enabled` on. F7, Image: "Our bloom" (new rows) and "Godot's glow". The threshold is shared.

| GPU ms (1600x900, clouds on, two runs) | |
|---|---|
| our bloom | 0.081, 0.078 |
| Godot's glow | 0.118, 0.116 |
| both | about 0.20 |

Grass 0.491 / 0.490 ms, within budget.

**Could ours alone do it?** Mostly. `glow-ours-pair-ours-tuned.jpg` (moon, low sun): ours as it was (intensity 0.5, spread 2.5), the pair, ours
alone at **intensity 0.7, spread 1.5** (12 settings tried). Mean difference to the pair, 0 to 255:

| | moon | low sun behind clouds |
|---|---|---|
| ours as it was | 0.17 | 0.68 |
| ours, 0.7 / 1.5 | 0.19 | about 0.52 |

- Around clouds it comes close. Still missing: the pair's tight, bright, round ring right around the moon and small highlights. Ours puts
  its light into a wider halo, so more intensity widens it instead (from 1.1 on it is clearly further off).
- Godot's glow comes after the night's blue shift, so its ring round the moon is warm; ours is shifted with the rest.
- To match it fully, ours would need a weight for its small sizes; not built.

Ours alone costs 0.08 ms instead of 0.20. Defaults stay as asked (both on) until the user chooses.
