# Tuft shape no longer fades with distance

**Bug:** between about 25 and 40 m, the grass wiggled when the player moved
forward or back, but not sideways. The tufts faded out over
`clump_fade_start` to `clump_fade_end` (25 to 40 m), by distance to the
player. Facing, outward lean and height were faded along with the colour, so
walking towards or away from a blade turned its facing by up to ~6° per metre
(25°/s walking, 50°/s sprinting). Its lean turned with the facing, so the
tip swung. Sideways steps barely change the distance to the grass ahead,
so nothing moved.

**Fix:** the tuft shape (height, facing, splay) applies at every distance.
Only the tuft colour fades over the band. Fading it is harmless while
walking, and sub-pixel tufts far away would otherwise sparkle. The lookup
(`grass_tuft`, 9 hashed cells) now runs for every blade, which costs about
+0.03 ms.

Ruled out: the canopy simulation's edge (its blend band is 24 to 30 m ahead,
and back-and-forth walking restarts cells there). A 1D model of the
simulation with the player walking back and forth showed no extra blade
motion.

## Bench

`dotnet build; godot --path . --fixed-fps 60 --disable-vsync -- --bench=5`,
RX 6800, default settings, two runs each.

| GPU median, ms   | before        | after         |
|------------------|---------------|---------------|
| grass            | 1.337 / 1.354 | 1.371 / 1.372 |
| frame with grass | 2.742 / 2.719 | 2.778 / 2.781 |

Noise between runs ~0.02 ms. The +0.03 ms is real but within the budget
(1.43 ms).

## Image diff

`before.png` / `after.png` at the default spawn: 2.9 % of pixels differ by
more than 1 %, with a mean absolute difference of 0.37/255. All of it lies in
the band from about 25 m to the horizon, where blades now face and lean by
their tufts. The near field is identical. The two look the same at a glance.
