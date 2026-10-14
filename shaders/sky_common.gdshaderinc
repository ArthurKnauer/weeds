// The sky's colour gradient, shared by the sky shader and by anything lit by
// the sky analytically (the grass fuzz), so they always agree. The colours
// are global shader parameters (project settings), authored in sRGB.
#ifndef SKY_COMMON_GDSHADERINC
#define SKY_COMMON_GDSHADERINC

global uniform vec3 sky_zenith_color;
global uniform vec3 sky_horizon_color;
global uniform vec3 sky_sunset_color;
global uniform float sky_horizon_falloff;

vec3 sky_srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

vec3 sky_zenith() {
	return sky_srgb_to_linear(sky_zenith_color);
}

// Horizon colour in direction dir: warm only in the sun's half of the sky.
vec3 sky_horizon(vec3 dir, vec3 sun_dir) {
	float sun_side = pow(max(dot(normalize(dir.xz + vec2(1e-4)), normalize(sun_dir.xz + vec2(1e-4))), 0.0), 2.0);
	return mix(sky_srgb_to_linear(sky_horizon_color), sky_srgb_to_linear(sky_sunset_color), sun_side * 0.85);
}

// Clear-sky gradient (no sun glow, clouds or ground) for a direction at or
// above the horizon, given that direction's horizon colour.
vec3 sky_gradient(vec3 dir, vec3 horizon) {
	return mix(horizon, sky_zenith(), pow(clamp(dir.y, 0.0, 1.0), sky_horizon_falloff));
}

#endif
