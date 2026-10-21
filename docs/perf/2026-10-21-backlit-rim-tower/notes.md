# Relit tower: the back-lit map from E (a wide silver lining)

## What changed

The tower's card `assets/clouds/cloud7` keeps S2's maps (E + edge skin) and
alpha, but its **back** map (sun behind the cloud) is E's: in back light
E's thin outer 100–200 m scatters a wide silver lining, where S2's skin
gives a rim of a pixel or two at 35 km. The two volumes share the
displaced surface, so the maps line up, and E's alpha lies inside S2's
(no pixel with E > 0.5 where S2 < 0.5), so E's light sits under S2's
alpha. Bake folder `~/projects/assets/cloud_cards/f165_cloud7_S2Eback/`
(S2's npys, `back.npy` = E's radiance with S2's alpha). The pack's
`scale` 0.522 → 0.490 (S2's brightest back-lit rim texel is gone).
Same size and layout, no code change: screenshots only, no bench.

A fringe in the volume (thin density outside the skin) was tried first and
lost: it widens the rim but softens S2's front-lit lobes
(`docs/cloud-detail.md` → "The back-lit rim").

## Image

Pixels with a channel differing by more than 3 levels of 255 (diff of the
before/after pairs, all four views):

| view | sun on the tower | pixels | max |
|---|---|---|---|
| `default` (255°) | from behind and the side | 23 030 | 83 |
| `tower-110` | front | 1 699 | 17 |
| `tower-200` | side | 3 586 | 21 |
| `tower-290` | behind, beside the sun | 58 607 | 100 |

All changes are on the tower, except at 290°, where its new brighter outline
changes the sun shafts across the sky and grass (42 523 pixels in the lower
45 % of the frame, as in the last swaps). The small front/side changes come
from the requantised maps (new scale) and the six-map skylight, which reads
the back map for horizon light from behind.

`backlit-before-after.jpg` (crops of `default` and `tower-290`, 2×, before
left): a bright lining around every lobe in back light; the body stays lobed.

The before shots match the previous swap's after shots pixel for pixel.
