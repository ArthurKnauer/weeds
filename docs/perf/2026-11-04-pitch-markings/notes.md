# Pitch markings: white grass on the soccer lines (2026-11-04)

**What changed:** the field is a real pitch, 105 × 68 m (was 100 × 64), and
its usual markings are drawn 0.5 m wide: touch and goal lines, halfway line,
centre circle (9.15 m) and spot, goal areas (5.5 m), penalty areas (16.5 m),
penalty spots (11 m) and arcs, corner arcs (1 m). `shaders/pitch.gdshaderinc`
works out each point's distance to the nearest line in world xz; the grass
compute pass whitens the blades standing on one (`grass_blade`, once per
blade), and the terrain fragment the ground under them (edge softened over
about a pixel). `scripts/PitchMarkings.cs` sets the field's frame on both
materials once the goals place it. Not a performance change, but a shader
one: benched for the budget.

**Setup:** RX 6800 (RADV), 1600x900 window, `--fixed-fps 60 --disable-vsync
-- --windowed --background --bench=5 --bench-quick`, two runs each.

| | before | after |
|---|---|---|
| grass (incl. compute) | 0.506, 0.505 ms | 0.499, 0.497 ms |
| grass compute | 0.086 ms | 0.087 ms |
| frame without grass | 1.103, 1.104 ms | 1.116, 1.116 ms |

Noise ~0.001 ms within each pair. The compute pass costs ~0.001 ms more (the
line distance per blade); the frame without grass ~0.012 ms more, the
terrain's fragment work plus a slightly different scene (the larger field
moves the mobs and balls). The grass itself got ~0.007 ms cheaper, not from
this change: the larger field changes what stands in front of the camera.
Budget 0.55 ms: OK. No shader errors.

**Image diff:** `field-before.png` / `field-after.png` differ in 6131 pixels
(0.43 %): the white blades of the centre circle and halfway line, and the
mobs and balls placed on the larger field. `field-down-after.png` looks 30°
down at the centre circle's arc.
