# Bent plants keep their length

`grass_bent_point` (`grass_common.gdshaderinc`) let bent stems grow: arc
length 1.027 × the height at bend 0.5, 1.144 at 1.0, 1.254 at the 1.25
clamp (`docs/todo.md`, G4). It now multiplies the height by
`grass_bent_length_inv`, so every plant keeps its length whatever the bend.
The length depends only on `|bend|`, so a quadratic in `dot(bend, bend)`
stands in for the exact 1 / length: `1 − s (0.1104 + 0.0140 s)`, within
0.48 % over 0–1.25 (fitted against a 4000-step integration; 3-point
Gauss–Legendre over `grass_bent_tangent` is within 0.01 % but costs 3
square roots). The curve's shape and the normals don't change (the tangent
is per unit height). Blades, flower stems and the shadow passes all go
through `grass_bent_point`. The canopy depth (`v_depth`) and the cull bounds
still use the unbent height: the bounds stay conservative.

Always on. A toggle (`keep_length`, key L) was used to compare and then
removed.

Pushed-flat and trampled blades lose up to 20 % of their reach, so
`push_strength` or the trample depth may want retuning by eye.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800. The old code drifted
between sessions (0.665–0.676 ms), so the comparison that counts is the
interleaved one, old and new alternating.

| | grass (ms) |
|---|---|
| old code | 0.672 / 0.665 (interleaved), 0.673 / 0.673 |
| exact (Gauss–Legendre), always on | 0.680 / 0.682 / 0.685 / 0.681 |
| exact behind the uniform toggle, on (earlier session; old code 0.676 then) | 0.677 / 0.678 |
| approximation, always on (committed) | 0.678 / 0.671 (interleaved), 0.680 / 0.675 |
| approximation's arithmetic with the bend scaled to ~0 (no shortening) | 0.674 / 0.675 (old 0.672 / 0.668) |

The exact version cost about +0.010 ms once unconditional, the
approximation about +0.006 ms. Of that, the arithmetic measures +0.002 to
+0.007 ms, about the noise between runs; the rest presumably comes from the
changed image (shorter blades). No shader errors. Budget (0.70 ms): OK.

## Image diff

- `spawn-before.png` (old code) against the toggle switched off: identical
  except the HUD hint (which then listed key L) and one pixel 1 level off in
  green, from the extra branch in the compiled shader. The old code
  reproduces its own screenshot exactly.
- `spawn-before.png` against `spawn-exact.png`: 50.9 k pixels (2.5 %)
  differ, all in the grass, as intended. Strongly bent blades are shorter,
  most visibly the curled tips and the blades leaning right
  (`length-sheet.jpg`, before above, after below).
- `spawn-exact.png` against `spawn-approx.png`: 5.1 k pixels (0.25 %), blade
  edges moved by under a pixel. Against `spawn-before.png`, 52.1 k (2.5 %).
