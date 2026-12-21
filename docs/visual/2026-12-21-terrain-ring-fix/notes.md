# Far terrain ring: wound backwards, culled

Since 1a5fed4 the coarse 24 m ring around the 3 m grid (Terrain.CreateRingMesh)
was wound against PlaneMesh's triangles, so Godot culled it as back faces:
beyond the grid there was no ground, only the dark void with the sky's haze
and slits of light. Fix: indices `a, b, c, b, d, c` (same diagonal as before).
Unit test "Far ring faces up like the terrain grid..." checks winding and
diagonal against the grid; it failed before the fix and passes after.

Poses: `--height=40 --pitch=-8` and `--height=150 --pitch=-15` (new flag:
start flying M m above the ground). Images differ only where the ring now draws.

Grass budget (--bench=5 --bench-quick, after): grass 0.461 ms (budget 0.53),
frame with grass 1.553 ms. The ring now costs real draw time that the haze
commit's numbers (taken with the ring culled) did not include.
