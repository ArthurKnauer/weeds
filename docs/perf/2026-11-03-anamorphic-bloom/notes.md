# Anamorphic bloom replaces Godot's glow

**What changed:** Godot's glow (Environment `glow_enabled`, intensity 0.5, bloom 0.04,
soft light) is off; our own bloom (`scripts/Bloom.cs`, `BloomEffect.cs`,
`shaders/bloom_*.glsl`) replaces it: a bright pass at half resolution above the
Environment's `glow_hdr_threshold` (1.2, soft knee 0.5), five halvings, then back up
with a Gaussian 2.5 times wider across than down, added before tonemapping
(intensity 0.5). New bench step `bloom` (only when named).

**Setup:** AMD Radeon RX 6800 (RADV), 1600x900 window, `--fixed-fps 60 --disable-vsync`,
`--bench=5`, golden hour, first person. Before: `--bench-quick`; after:
`--bench-steps=bloom`. No screenshots (the user asked for benches only); the bloom
changes the image by design.

| | before (Godot glow) | after (our bloom) |
|---|---|---|
| frame with grass | 1.664 / 1.664 | 1.601 / 1.601 |
| frame without grass | 1.170 / 1.170 | 1.097 / 1.097 |
| grass | 0.494 / 0.494 | 0.504 / 0.504 |
| bloom | (Godot glow ≈ 0.14, from the frames) | 0.080 / 0.079 (frame without it 1.521 / 1.522) |

Noise: ≤ 0.001 ms between runs. The frame is 0.063 ms cheaper: Godot's glow cost
about 0.14 ms (1.664 − 1.521), ours 0.08. The grass cost rises by 0.01 ms: with the
grass the bloom has more bright tips to carry (the bloom's cost differs with and
without the grass). Budget (0.55 ms) OK.
