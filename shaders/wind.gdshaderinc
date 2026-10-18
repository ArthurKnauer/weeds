// The travelling wind field, shared by grass, terrain and (mirrored on the
// CPU by WindField.cs, checked by a GPU parity test) the wind sound, so what
// you hear is what the grass shows. WindController.cs owns the globals; the
// background is in docs/wind-research.md.
//
// Two scales, as over a real meadow:
// - Gusts: two samples of one noise texture, stretched along the mean wind
//   and travelling at different speeds, so gusts form and fade as they pass
//   instead of sliding by as a frozen picture.
// - Honami: the waves canopy-top eddies drive through the grass. Crests run
//   across the wind, a few metres apart, at a frequency set by the plants
//   (it does not rise with the wind, only their height does), in groups
//   where a slow noise allows, riding on the gusts.
#ifndef WIND_GDSHADERINC
#define WIND_GDSHADERINC

// Where the wind blows now (wanders around wind_axis); plants bend this way.
global uniform vec2 wind_direction;
global uniform float wind_strength;
// The mean wind direction (unit): the field's frame. Fixed while the
// direction wanders, so the pattern never swings around the world origin.
global uniform vec2 wind_axis;
// Gust noise UV per metre across the wind.
global uniform float wind_scale;
// Travelled UV offsets of the two gust samples (xy, zw), wrapped to one tile.
global uniform vec4 wind_gust_offsets;
// Honami: x crest phase (cycles, wrapped), y crests per metre, zw travelled
// UV offset of the wave-group noise.
global uniform vec4 wind_waves;
// x gust length along / across the wind, y wave strength, z wave-group noise
// UV per metre, w distance (m) where waves have faded out (they would alias
// on the sparse far blades).
global uniform vec4 wind_shape;
// Gust sheen: x the bend where it saturates (WindController.SheenSaturation),
// y and z the field's mean wind_sheen_lightness at the current strength,
// without and with the waves (WindField.MeanSheen).
global uniform vec3 wind_sheen_shape;

uniform sampler2D wind_noise : hint_default_white, filter_linear_mipmap, repeat_enable;

// wind_direction as a unit vector (the nudge keeps a calm, zero direction finite).
vec2 wind_dir() {
	return normalize(wind_direction + vec2(1e-5, 0.0));
}

// The second gust sample is larger and turned 90 degrees, so it does not
// line up with the first. Mirrored by WindField.LayerBScale.
const float WIND_LAYER_B_SCALE = 1.37;
// Bend amount per squared gust (before the waves). Mirrored by WindField.
const float WIND_GUST_GAIN = 1.25;

// A position in the wind frame: x along the mean wind, y across it.
vec2 wind_frame(vec2 xz) {
	return vec2(dot(xz, wind_axis), dot(xz, vec2(-wind_axis.y, wind_axis.x)));
}

vec2 wind_uv_a(vec2 f) {
	return vec2(f.x / wind_shape.x, f.y) * wind_scale - wind_gust_offsets.xy;
}

vec2 wind_uv_b(vec2 f) {
	return vec2(f.y, -f.x / wind_shape.x) * (wind_scale * WIND_LAYER_B_SCALE) - wind_gust_offsets.zw;
}

vec2 wind_group_uv(vec2 f) {
	return f * wind_shape.z - wind_waves.zw;
}

// Gust strength from the two samples: their mean, with the contrast the
// averaging took away given back.
float wind_envelope(float a, float b) {
	return clamp(0.5 + (a + b - 1.0) * 0.7071, 0.0, 1.0);
}

// Share of the waves where the wave-group noise is group.
float wind_wave_group(float group) {
	return smoothstep(0.3, 0.7, group);
}

// Mean of the crest profile (0.5 + 0.5 cos)^2 over a cycle: the steady part
// of a wave's push, before wind_wave_group.
const float WIND_WAVE_MEAN = 0.375;

// Honami crest profile in [0, 1] at frame position f, where the wave-group
// noise is group: sweeps narrower than the lulls between them, crests bent
// and broken up by the groups.
float wind_wave(vec2 f, float group) {
	float phase = f.x * wind_waves.y - wind_waves.x + (group - 0.5) * 0.5;
	float crest = 0.5 + 0.5 * cos(TAU * fract(phase));
	return crest * crest * wind_wave_group(group);
}

// Share of the waves kept at this distance (m) from the viewer.
float wind_wave_detail(float dist) {
	return 1.0 - smoothstep(wind_shape.w * 0.5, wind_shape.w, dist);
}

// Bend amount per unit wind strength from the gust envelope and the wave.
float wind_field(float envelope, float wave) {
	return envelope * envelope * WIND_GUST_GAIN + envelope * wave * wind_shape.y;
}

// Field bend amount at xz (in units of plant height, before lean, flutter
// and clamping), with detail the share of the waves kept (wind_wave_detail).
// gust returns the equivalent gust, sqrt(amount / strength / gain), for
// sheen and shine. Mirrored by WindField.Amount.
float wind_amount_detail(vec2 xz, float detail, out float gust) {
	vec2 f = wind_frame(xz);
	float a = textureLod(wind_noise, wind_uv_a(f), 0.0).r;
	float b = textureLod(wind_noise, wind_uv_b(f), 0.0).r;
	float group = textureLod(wind_noise, wind_group_uv(f), 0.0).r;
	float field = wind_field(wind_envelope(a, b), wind_wave(f, group) * detail);
	gust = sqrt(field / WIND_GUST_GAIN);
	return wind_strength * field;
}

float wind_amount(vec2 xz, out float gust) {
	return wind_amount_detail(xz, 1.0, gust);
}

// How much of their lighter sides plants bent by bend (strength x gust^2)
// show: 0 upright, 1 lying flat. Saturates: once the plants lie flat, more
// wind shows no more. Mirrored by WindField.SheenLightness.
float wind_sheen_lightness(float bend) {
	return 1.0 - exp(-bend / max(wind_sheen_shape.x, 1e-3));
}

// Gust sheen from gust^2 (wind_amount's gust squared) where the waves are
// kept by detail: the lightness around the field's mean, in [-1, 1]. Gusts
// lighten and lulls darken, but the wind leaves the average brightness
// alone. Light air bends nothing and a gale flattens everything, so the
// contrast peaks in between (around strength = saturation / 0.3).
float wind_sheen_term(float gust2, float detail) {
	return wind_sheen_lightness(wind_strength * gust2) - mix(wind_sheen_shape.y, wind_sheen_shape.z, detail);
}

// Gust envelope with mipmapped (texture, not textureLod) samples, for the
// far terrain, which needs filtering. Fragment stage only.
float wind_envelope_filtered(vec2 xz) {
	vec2 f = wind_frame(xz);
	return wind_envelope(texture(wind_noise, wind_uv_a(f)).r, texture(wind_noise, wind_uv_b(f)).r);
}

#endif
