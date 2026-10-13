// The travelling wind field, shared by grass, terrain and (mirrored on the
// CPU by WindField.cs, checked by a GPU parity test) the wind sound, so what
// you hear is what the grass shows. WindController.cs owns the globals.
#ifndef WIND_GDSHADERINC
#define WIND_GDSHADERINC

global uniform vec2 wind_direction;
global uniform float wind_strength;
// Distance the gust pattern has travelled (m), integrated by WindController
// and wrapped to WindField.WrapUv / wind_scale, where the field repeats.
global uniform vec2 wind_offset;
// Noise UV per metre.
global uniform float wind_scale;

uniform sampler2D wind_noise : hint_default_white, filter_linear_mipmap, repeat_enable;

vec2 wind_uv(vec2 xz) {
	return (xz - wind_offset) * wind_scale;
}

// Field bend amount at xz (in units of plant height, before lean, flutter
// and clamping); gust returns the raw gust noise. Mirrored by WindField.Amount.
float wind_amount(vec2 xz, out float gust) {
	vec2 uv = wind_uv(xz);
	gust = textureLod(wind_noise, uv, 0.0).r;
	float ripple = textureLod(wind_noise, uv * 4.3 + vec2(0.37, 0.71), 0.0).r;
	return wind_strength * (gust * gust * 1.25 + ripple * 0.2);
}

#endif
