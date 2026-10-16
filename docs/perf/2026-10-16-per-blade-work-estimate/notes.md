# Per-blade work done per vertex: what caching it could save

A measurement only; no code was changed. Godot has no per-blade stage, so
every vertex of a blade (11 near, 5 far) repeats the blade's own work in
`grass.gdshader:vertex()`. These throwaway shader variants estimate what
doing that work once per blade, cached in a texture (see the todo entry
"Per-blade work once per blade"), could save.

## Bench

`--bench=5`, RX 6800 (RADV), GPU medians, two runs each. Noise ~0.01 ms.
No shader errors. The window was fullscreen (`window/size/mode=4`, an
uncommitted local setting) in every run.

| variant | grass (ms) | vs baseline |
|---|---|---|
| baseline | 1.288, 1.296 | |
| static block computed twice (A) | 2.025, 2.032 | +0.74 |
| `grass_bend` computed twice (A) | 1.441, 1.443 | +0.15 |
| static block stubbed, 3 cache-like fetches added (B) | 1.194, 1.171 | **−0.11** |
| `grass_bend` stubbed, 1 cache-like fetch added (B) | 1.154, 1.151 | **−0.14** |

- **Static block:** randoms, world sample, dryness, canopy noise, tuft,
  grown height, width, facing, meadow palette, root colour, slope normal.
- **(A) duplicate:** a second copy fed with inputs offset by an always-zero
  uniform (so the compiler cannot merge it), its result added times that
  zero. Image-identical, but it **overstates** the cost: the tuft toggle cost
  0.135 ms in that build against 0.04 ms normally, so the doubled code costs
  more than the original (register pressure, occupancy). Don't use (A) to
  size this.
- **(B) stub:** the block is replaced by cheap stand-ins, plus the texel
  fetches a cache would cost (`world_data_field` at instance-ordered
  coordinates). The static stub keeps `world_sample` (the cache would hold
  its height too), drops tufts and uses a flat palette; the bend stub keeps
  only the lean, with no wind motion. Both change the image, the bend stub
  the geometry too (straighter blades, slightly different overdraw), so
  read the numbers as estimates, not exact savings.

## Reading

Caching the static block (tier 1) saves about **0.1 ms**. The per-frame
bend (tier 2) saves about **0.14 ms**, minus the per-frame compute pass that
replaces it, which runs once per blade instead of per vertex (estimated
0.02–0.03 ms). Together that is about 0.2 ms of the 1.29 ms grass cost
(~15 %). GPU culling, from the same compute pass, would add its own
saving on top.
