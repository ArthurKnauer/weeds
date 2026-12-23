// Meadow colour and height variation, shared by the terrain, the grass blades
// and the grass cards so distant terrain blends seamlessly into the grass.
// Requires world.gdshaderinc to be included first.
#ifndef MEADOW_GDSHADERINC
#define MEADOW_GDSHADERINC

// tools/build_ground_textures.py: four independent smooth N(0, 1) noise
// fields (hue, saturation, lightness, grass height), tiling, one feature per
// texel. Mipmapped, so fine octaves average out where they are sub-pixel.
uniform sampler2D meadow_noise : hint_default_black, filter_linear_mipmap, repeat_enable;

// Global shader parameters (project.godot, live in the F7 tuning panel).
global uniform float meadow_dryness;       // strength of the green -> gold patches (1: full)
// Living grass varies in hue between these two (degrees on the colour wheel of
// sRGB HSV): bluish green and greenish yellow.
global uniform float meadow_hue_cool;
global uniform float meadow_hue_warm;
global uniform float meadow_hue_amount;     // 0: palette hues, 1: the full cool..warm range
global uniform float meadow_saturation_amount; // standard deviation of the relative saturation
global uniform float meadow_lightness_amount;  // standard deviation of the relative lightness
// Weights of the noise octaves, by the size of one noise texel.
global uniform float meadow_octave_10cm;
global uniform float meadow_octave_1m;
global uniform float meadow_octave_10m;
global uniform float meadow_octave_100m;

// Meadow palette, authored in sRGB like the sky colours (globals, colour
// pickers in the F7 Meadow tab): the dark root, the two lush tip greens the
// tips vary between, and the dry gold of dry patches.
global uniform vec3 meadow_palette_root;
global uniform vec3 meadow_palette_lush;
global uniform vec3 meadow_palette_lush_alt;
global uniform vec3 meadow_palette_dry;

vec3 meadow_srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

// The palette as linear albedo.
#define MEADOW_ROOT meadow_srgb_to_linear(meadow_palette_root)
#define MEADOW_LUSH meadow_srgb_to_linear(meadow_palette_lush)
#define MEADOW_LUSH_ALT meadow_srgb_to_linear(meadow_palette_lush_alt)
#define MEADOW_DRY meadow_srgb_to_linear(meadow_palette_dry)

// Decodes a meadow_noise channel to its N(0, 1) value (GAUSSIAN_RANGE in the tool).
float meadow_gaussian(float encoded) {
	return (encoded - 0.5) * 8.0;
}

vec4 meadow_gaussian4(vec4 encoded) {
	return (encoded - 0.5) * 8.0;
}

// Noise at a scene position with texel_m metres per texel. Each scale reads
// the texture with its axes turned differently and offset, so the octaves are
// not aligned copies of each other.
vec2 meadow_noise_uv(vec2 scene_xz, float texel_m, int turn) {
	vec2 uv = world_tile_uv(scene_xz, texel_m * float(textureSize(meadow_noise, 0).x));
	uv = turn == 1 ? vec2(-uv.y, uv.x) : turn == 2 ? -uv : turn == 3 ? vec2(uv.y, -uv.x) : uv;
	return uv + vec2(0.37, 0.71) * float(turn);
}

vec4 meadow_noise_at(vec2 scene_xz, float texel_m, int turn) {
	return meadow_gaussian4(texture(meadow_noise, meadow_noise_uv(scene_xz, texel_m, turn)));
}

// The same from a given mip.
vec4 meadow_noise_at_lod(vec2 scene_xz, float texel_m, int turn, float lod) {
	return meadow_gaussian4(textureLod(meadow_noise, meadow_noise_uv(scene_xz, texel_m, turn), lod));
}

// Large-scale meadow variation: 0 = lush green, 1 = dry, golden grass, from
// world_dryness_noise (or the same value from world_data.gdshaderinc).
float meadow_dryness_of(float noise) {
	return smoothstep(0.42, 0.78, noise) * meadow_dryness;
}

float world_dryness(vec2 world_xz) {
	return meadow_dryness_of(world_dryness_noise(world_xz));
}

// meadow_variation from its four octaves of noise (0.1, 1, 10 and 100 m per texel).
vec3 meadow_variation_of(vec3 n_10cm, vec3 n_1m, vec3 n_10m, vec3 n_100m) {
	vec4 w = max(vec4(meadow_octave_10cm, meadow_octave_1m, meadow_octave_10m, meadow_octave_100m), vec4(0.0));
	vec3 n = n_10cm * w.x + n_1m * w.y + n_10m * w.z + n_100m * w.w;
	n /= max(length(w), 1e-4);

	// +-2 standard deviations span the cool..warm range.
	float target = mix(meadow_hue_cool, meadow_hue_warm, clamp(0.5 + 0.25 * n.x, 0.0, 1.0));
	float reference = (meadow_hue_cool + meadow_hue_warm) * 0.5;
	return vec3((target - reference) * meadow_hue_amount,
			max(1.0 + meadow_saturation_amount * n.y, 0.0),
			max(1.0 + meadow_lightness_amount * n.z, 0.0));
}

// Colour variation at a scene position: x the hue shift (degrees) of living
// grass, y the saturation factor, z the lightness factor. Sums four octaves
// of the noise (0.1, 1, 10 and 100 m per texel), normalised so the sum is
// N(0, 1) again whatever the weights.
vec3 meadow_variation(vec2 scene_xz) {
	return meadow_variation_of(meadow_noise_at(scene_xz, 0.1, 0).rgb, meadow_noise_at(scene_xz, 1.0, 1).rgb,
			meadow_noise_at(scene_xz, 10.0, 2).rgb, meadow_noise_at(scene_xz, 100.0, 3).rgb);
}

vec3 meadow_rgb_to_hsv(vec3 c) {
	vec4 k = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, k.wz), vec4(c.gb, k.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + 1e-10)), d / (q.x + 1e-10), q.x);
}

vec3 meadow_hsv_to_rgb(vec3 c) {
	vec3 p = abs(fract(c.xxx + vec3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
	return c.z * mix(vec3(1.0), clamp(p - 1.0, 0.0, 1.0), c.y);
}

// Hue of a linear colour in degrees (sRGB HSV, as colour pickers show it).
float meadow_hue(vec3 linear) {
	return meadow_rgb_to_hsv(pow(max(linear, vec3(0.0)), vec3(1.0 / 2.2))).x * 360.0;
}

// Turns a linear colour's hue by degrees (sRGB HSV). Textured plants take
// the meadow's variation this way: meadow_hue_shift(colour, variation.x).
vec3 meadow_hue_shift(vec3 linear, float degrees) {
	vec3 hsv = meadow_rgb_to_hsv(pow(max(linear, vec3(0.0)), vec3(1.0 / 2.2)));
	hsv.x = fract(hsv.x + degrees / 360.0);
	return pow(meadow_hsv_to_rgb(hsv), vec3(2.2));
}

// Sets a living-grass colour's hue to the hue its reference green would take
// under the variation: the reference (the middle of the lush palette) lands
// on reference + shift, other greens keep their offset from it.
vec3 meadow_living(vec3 linear, float shift) {
	float reference = meadow_hue(mix(MEADOW_LUSH, MEADOW_LUSH_ALT, 0.5));
	float centre = (meadow_hue_cool + meadow_hue_warm) * 0.5;
	return meadow_hue_shift(linear, (centre - reference) * meadow_hue_amount + shift);
}

// Saturation and lightness variation, for any meadow colour.
vec3 meadow_tone(vec3 col, vec3 variation) {
	float luma = dot(col, vec3(0.2126, 0.7152, 0.0722));
	return max(mix(vec3(luma), col, variation.y), vec3(0.0)) * variation.z;
}

vec3 meadow_root_color(vec3 variation) {
	return meadow_tone(meadow_living(MEADOW_ROOT, variation.x), variation);
}

// Colour of grass tips: lush green (hue varied) turning to dry gold.
vec3 meadow_tip_color(float dryness, float variation, vec3 meadow) {
	vec3 lush = meadow_living(mix(MEADOW_LUSH, MEADOW_LUSH_ALT, variation), meadow.x);
	return meadow_tone(mix(lush, MEADOW_DRY, dryness * mix(0.75, 1.0, variation)), meadow);
}

#endif
