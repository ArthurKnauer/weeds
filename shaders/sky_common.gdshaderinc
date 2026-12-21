// The sky's colour gradient, shared by the sky shader and by anything lit by
// the sky analytically (the grass fuzz), so they always agree. The colours
// are global shader parameters (project settings), authored in sRGB
// (sky_zenith_color, …); the shaders read the linear copy of each that
// ShaderGlobals keeps (sky_zenith_linear, …), so no pixel converts them
// (docs/perf/2026-10-22-fuzz-linear-sky). The maths is in sky_haze.gdshaderinc,
// which the clouds' resolve shares.
// With the physical sky (sky_model 1) the same gradient takes its colours from
// the atmosphere: AtmosphereLuts.cs fits them on the CPU to the sky-view LUT
// (AtmosphereSkyLight.Gradient) and publishes atmo_sky_*; the haze keeps the
// hand-tuned ones (haze.gdshaderinc) until the aerial perspective (step 7).
#ifndef SKY_COMMON_GDSHADERINC
#define SKY_COMMON_GDSHADERINC

#include "res://shaders/sky_haze.gdshaderinc"

global uniform vec3 sky_zenith_linear;
global uniform vec3 sky_horizon_linear;
global uniform vec3 sky_sunset_linear;
global uniform float sky_horizon_falloff;
global uniform int sky_model; // 0 the hand-tuned sky, 1 Hillaire's (SceneSettings.SkyModel)
global uniform vec3 atmo_sky_zenith;
global uniform vec3 atmo_sky_horizon;
global uniform vec3 atmo_sky_sunset;
global uniform float atmo_sky_falloff;

// A uniform branch per model: the old sky's path reads only its own globals.
vec3 sky_zenith() {
	if (sky_model == 1) {
		return atmo_sky_zenith;
	}
	return sky_zenith_linear;
}

// Horizon colour in direction dir: warm only in the sun's half of the sky.
vec3 sky_horizon(vec3 dir, vec3 sun_dir) {
	if (sky_model == 1) {
		return sky_horizon_of(dir, sun_dir, atmo_sky_horizon, atmo_sky_sunset);
	}
	return sky_horizon_of(dir, sun_dir, sky_horizon_linear, sky_sunset_linear);
}

// Clear-sky gradient (no sun glow, clouds or ground) for a direction at or
// above the horizon, given that direction's horizon colour. The physical sky's
// fit (AtmosphereSkyLight.Gradient) puts its horizon 5 % up (HorizonUp), where
// the grass's fuzz looks lowest: its height runs from there (GradientUp).
vec3 sky_gradient(vec3 dir, vec3 horizon) {
	if (sky_model == 1) {
		return sky_gradient_of(vec3(dir.x, (dir.y - 0.05) * (1.0 / 0.95), dir.z), horizon, atmo_sky_zenith, atmo_sky_falloff);
	}
	return sky_gradient_of(dir, horizon, sky_zenith_linear, sky_horizon_falloff);
}

#endif
