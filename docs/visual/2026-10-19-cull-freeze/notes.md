# Frozen culling view (H)

H freezes the GPU-driven grass's culling: the view, the camera and the
distance centre (`player_position`) are kept, chunk streaming stops, and the
blades are tinted by draw class. Fly away to see what the frozen view drew.

- yellow: near, casts shadows; cyan: near; blue: far (fewer segments);
  magenta: far, casts shadows. The default scene's grass casts no shadows
  (`ShadowCastingDistance = 0`), so yellow and magenta show only with
  shadows turned on.
- red: behind the terrain, with `--occlusion-probe` (count mode). With
  `=cull` those blades are gone instead.

The tint replaces the blades' root and tip colours in pass 3, so the blade
shader is unchanged. The frozen view's planes shift with the floating origin.

`spawn-frozen.jpg`: frozen at the spawn, seen from 80 m up and 60 m back:
the view's wedge, the cyan near band and the blue far blades.
`crest-frozen-probe.jpg`: frozen looking up at a crest (`--pos=-1590,96
--yaw=308 --occlusion-probe`): red beyond the crest, the 45 % the probe counts.
(Both were taken with a temporary camera hack, not committed.)

With H off: bench grass 0.684 / 0.654 ms after, 0.684 / 0.682 before
(compute 0.073 both); the spawn screenshot differs only in the help line,
which now lists H.
