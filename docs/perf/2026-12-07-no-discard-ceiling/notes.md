# No discard for fully visible blades: the ceiling (G-T1)

**Question.** The near fade (the near density boost's thinning) is compiled into
every blade, not only the fading ones. Without MSAA it is a dither `discard`
in `grass.gdshader`'s `fragment()`. With MSAA (the project's 4x) it is the
`NEAR_FADE_COVERAGE` variant, which puts all blades in Godot's alpha pass;
`depth_prepass_alpha` gives them a prepass that discards below Godot's
opaque-prepass threshold. Either way, every blade takes the slower path,
with late Z and an alpha test. Routing the fully visible blades
(`dither_keep == 1`) to a plain opaque variant would avoid that. This measures
what that split could save.

**What changed.** A new define, `BENCH_NO_DISCARD`, and the bench step
`nodiscard` ("blade near fade"). It undefines `NEAR_FADE_COVERAGE` and
compiles the dither out, so every blade draws opaque with no fade.
Fading blades then draw solid. The game never sets the define, so the
image is unchanged. The step sits in `GrassBench.BladeTerms`.

**Setup.** AMD Radeon RX 6800 (RADV), 1600x900 window,
`--fixed-fps 60 --disable-vsync -- --windowed --background --bench=5`, default
spawn. Baseline: `--bench-quick`; step: `--bench-steps=nodiscard`, each twice.

| | run 1 | run 2 |
|---|---|---|
| baseline (4x MSAA): frame with / without grass, grass | 1.799 / 1.294, 0.505 | 1.799 / 1.294, 0.505 |
| 4x MSAA (coverage fade): with / without grass, grass | 1.800 / 1.294, 0.506 | 1.804 / 1.298, 0.506 |
| **4x MSAA: near fade step** | **0.014** (frame 1.786) | **0.015** (frame 1.790) |
| MSAA off (dither `discard`): with / without grass, grass | 1.428 / 1.151, 0.277 | 1.430 / 1.151, 0.279 |
| **MSAA off: near fade step** | **0.011** (frame 1.417) | **0.009** (frame 1.420) |

The scene's near density boost (`NearDensityMultiplier = 2`) dithers the
blades only it adds, 5–7.5 m away. The step draws those solid, so the numbers above
mix two things: the slower path every blade takes, and the fading blades
themselves. To separate them, one run per mode used a local copy of
`main.tscn` with `NearDensityMultiplier = 1` (no blade fades; reverted after):

| no fading blades | with / without grass, grass | near fade step |
|---|---|---|
| 4x MSAA | 1.743 / 1.295, 0.448 | **−0.001** (frame 1.744) |
| MSAA off | 1.413 / 1.151, 0.262 | **0.002** (frame 1.410) |

Noise: ≤ 0.004 ms between runs (≤ 0.001 within the baseline pair). No
shader errors. With the step added, the grass cost matches the baseline
(0.505 → 0.506), so the base shader still compiles and draws. The
non-zero step without MSAA shows the dither is still compiled in. No
screenshots: the game never sets the define, so its image doesn't change.

**Result.** For fully visible blades, the discard, the alpha pass and the
prepass alpha test cost nothing measurable on the RX 6800 (−0.001 /
0.002 ms). The 0.009–0.015 ms the step measures with the scene's fade
comes from the fading blades themselves. In the alpha pass they likely
lose early Z: the prepass drops their pixels below the threshold. A
discard-free draw for the other blades would save about nothing.
(The 2026-10-15 note's "~0.03 ms for the discard alone" was for older code
and no longer holds.)

**Not built.** Besides saving nothing, the split would need a second draw
class per tier and shadow mode (the default 5 tiers would need 20 classes;
the compute holds 16, `MaxClasses`), a second material for every near-fade
mode switch, and twice the indirect draws.
