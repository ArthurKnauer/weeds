// The sky's colour gradient, shared by the sky shader and by anything lit by
// the sky analytically (the grass fuzz), so they always agree. The colours
// are global shader parameters (project settings), authored in sRGB
// (sky_zenith_color, …); the shaders read the linear copy of each that
// ShaderGlobals keeps (sky_zenith_linear, …), so no pixel converts them
// (docs/perf/2026-10-22-fuzz-linear-sky).
#ifndef SKY_COMMON_GDSHADERINC
#define SKY_COMMON_GDSHADERINC

global uniform vec3 sky_zenith_linear;
global uniform vec3 sky_horizon_linear;
global uniform vec3 sky_sunset_linear;
global uniform float sky_horizon_falloff;

vec3 sky_zenith() {
	return sky_zenith_linear;
}

// Horizon colour in direction dir: warm only in the sun's half of the sky.
vec3 sky_horizon(vec3 dir, vec3 sun_dir) {
	float sun_side = pow(max(dot(normalize(dir.xz + vec2(1e-4)), normalize(sun_dir.xz + vec2(1e-4))), 0.0), 2.0);
	return mix(sky_horizon_linear, sky_sunset_linear, sun_side * 0.85);
}

// Clear-sky gradient (no sun glow, clouds or ground) for a direction at or
// above the horizon, given that direction's horizon colour.
vec3 sky_gradient(vec3 dir, vec3 horizon) {
	return mix(horizon, sky_zenith(), pow(clamp(dir.y, 0.0, 1.0), sky_horizon_falloff));
}

#endif
