# Dark band past the far ring's edge

Cause: below the horizon the sky shader blended to the dark `ground_color`
(`smoothstep(0, -0.06, up)`). From 150 m the ring's 2.4 km edge sits ~3.6 deg
below the horizon, so the strip between it and the horizon showed that dark
ground, while the fully hazed terrain is haze_of()'s colour (horizon + glow).

Fix (shaders/sky.gdshader): the visible sky keeps the hazed horizon colour
below the horizon; the ground blend stays only in the radiance cubemap pass
(`AT_CUBEMAP_PASS`), so ambient and reflections still see the meadow.
(Applying it to the cubemap too brightened the grass's ambient: 0.9 % of the
spawn pixels changed; rejected.)

Image diff (AE, fuzz 1 %): fly150 0.50 % of pixels (the band only),
fly40 4 px, spawn 0 (identical).
Poses: `--height=150 --pitch=-15`, `--height=40 --pitch=-8`, spawn.
