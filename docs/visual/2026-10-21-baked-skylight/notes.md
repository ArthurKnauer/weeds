# The tower's skylight from the sky bake

The dark outline where one tower stands in front of another stayed with F
(`../2026-10-21-fill-tower`). It showed most clearly with the sun below the
horizon and with the sun behind the towers: lit almost only by the sky. So
the outline is the skylight's, not the sunlit limb's
(`../2026-10-21-dark-cloud-edges` blamed the limb).

## Cause

The six-map ambient (`six_way_sky` until now) treated the sky as six lights
along the card's axes. Light from exactly the side grazes every limb: the
side maps give each edge a bright rim, the front map a dark one, together a
light-and-dark line along every lobe. The Cycles sky-only render of the same
cloud has none: per unit alpha its edges are as bright as its body (0.53–0.59
against 0.49), where the six maps gave 0.42–0.47 at the edge and 0.85 just
inside it. The flat skylight (alpha × sky) has no lines either, and no form.

## What changed

- `tools/pack_six_way.py`: `neg`'s alpha (a copy of `pos`'s until now) holds
  the bake's sky-only render (`sky.npy`: sky radiance 1 above the horizon,
  0.2 below), linear, over the JSON's new `sky_scale`.
- `six_way_sky(neg, sky, sky_scale)` = sky × render: exact for a sky of one
  colour with the ground at 0.2 of it, which the game assumed anyway
  (`six_way_ground` 0.2, removed). The six-map function, its CPU mirror
  `SixWayCard.Sky` and their tests are gone; `SixWayCard` rejects a card
  without `sky_scale`.
- Repacked `cloud7` (F, the game's tower) and `cloud7S2`. The `pos` textures
  are unchanged.
- F7 → Sky → Relit tower: "skylight from the sky bake" (off: flat).

## Bench

`--bench=5`, RX 6800, twice each:

| | before | after |
|---|---|---|
| frame with grass | 2.402 / 2.402 ms | 2.402 / 2.391 ms |
| frame without grass (sky included) | 1.841 / 1.851 ms | 1.843 / 1.848 ms |
| grass | 0.561 / 0.551 ms | 0.559 / 0.543 ms |

Noise ~0.01 ms: no cost (one texture channel read instead of a weighted sum).
Budget OK, no shader errors.

## Images

`before` = F with the six-map skylight (`../2026-10-21-fill-tower/*-after`),
`after` = F with the sky bake. `night-200`: `--sun=21.7,6,50
--tower-bearing=200 --yaw=-200 --pitch=8`.

`overlap-crops.jpg` (2×): with the sun below the horizon, behind the towers
(290) and in front light (110), the lines along the edges are gone; towers
in front of others now part by shading (the one behind darker where the
front one takes its sky), the silver linings stay.
`*-before-after.jpg`: full frames, before left.

Image diff: changed pixels (AE) default 11 598, 110 8 364, 200 16 711,
290 20 355, night 22 643, all on the towers. Sky-band luminance 2–4 %
lower (110: 0.418 → 0.412, 290: 0.250 → 0.241, night: 0.218 → 0.208): the
six maps over-lit the creases and limbs.

Pixels > 12 % brighter than their 15 px median (light lines) fall (night
1.03 → 0.60 %, 290 2.30 → 2.02 %); those > 12 % darker rise a little (night
0.43 → 0.54 %): that count cannot tell a line from a shaded crease, and the
sky bake shades creases. Judged by eye in the crops.
