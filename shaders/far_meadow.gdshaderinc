// The far meadow's colour: the average colour of a grass canopy seen from afar,
// for the terrain's far ground (terrain.gdshader) and the ground plane the sky
// draws past the far ring (sky.gdshader), so the two meet without a step.
// Include after meadow.gdshaderinc and world.gdshaderinc.
#ifndef FAR_MEADOW_GDSHADERINC
#define FAR_MEADOW_GDSHADERINC

// The terrain material's far_brightness (x) and far_saturation (y), mirrored
// by Terrain.cs for the sky (the material's values are the source).
global uniform vec2 far_meadow_tone;

// Mean of meadow_dryness_of(world_dryness_noise) over a large area, per unit
// meadow_dryness (Monte Carlo over the value noise): the dryness a pixel
// covering many patches averages to.
const float FAR_MEADOW_MEAN_DRYNESS = 0.31;
// The far canopy's ROUGHNESS and SPECULAR.
const float FAR_MEADOW_ROUGHNESS = 0.85;
const float FAR_MEADOW_SPECULAR = 0.15;

// The far canopy's albedo before the wind sheen and relief: meadow the colour
// variation (meadow_variation), dryness, clump (world_clump) and mottle (0..1,
// 0.5 its mean), tone = (brightness, saturation).
vec3 far_meadow_albedo(vec3 meadow, float dryness, float clump, float mottle, vec2 tone) {
	vec3 tip = meadow_tip_color(dryness, clump, meadow);
	vec3 root = meadow_root_color(meadow);
	vec3 col = mix(root, tip, mix(0.35, 0.6, mottle));
	float luma = dot(col, vec3(0.2126, 0.7152, 0.0722));
	return max(mix(vec3(luma), col, tone.y), vec3(0.0)) * tone.x;
}

// The mottle the terrain draws at world_xz (0..1).
float far_meadow_mottle(vec2 world_xz) {
	return world_value_noise(world_xz * 0.35) * 0.6 + world_value_noise(world_xz * 1.7) * 0.4;
}

// One octave of meadow_variation, averaged over footprint_m metres.
vec3 far_meadow_octave(vec2 scene_xz, float texel_m, int turn, float footprint_m) {
	return meadow_noise_at_lod(scene_xz, texel_m, turn, log2(max(footprint_m / texel_m, 1.0))).rgb;
}

// The far albedo at scene_xz seen by a pixel footprint_m metres long: the
// noises fade to their means as the pixel covers many of their cells.
vec3 far_meadow_albedo_filtered(vec2 scene_xz, float footprint_m) {
	vec2 world_xz = scene_xz + world_origin;
	float fine = smoothstep(1.0, 6.0, footprint_m);
	float dryness = mix(world_dryness(world_xz), FAR_MEADOW_MEAN_DRYNESS * meadow_dryness, smoothstep(8.0, 60.0, footprint_m));
	float clump = mix(world_clump(world_xz), 0.5, fine);
	float mottle = mix(far_meadow_mottle(world_xz), 0.5, fine);
	// The 0.1 m octave is far finer than any pixel out there.
	vec3 variation = meadow_variation_of(vec3(0.0), far_meadow_octave(scene_xz, 1.0, 1, footprint_m),
			far_meadow_octave(scene_xz, 10.0, 2, footprint_m), far_meadow_octave(scene_xz, 100.0, 3, footprint_m));
	return far_meadow_albedo(variation, dryness, clump, mottle, far_meadow_tone);
}

#endif
