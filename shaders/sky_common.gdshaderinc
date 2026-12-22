// The sky's colour gradient for anything lit by the sky analytically (the
// grass fuzz). Its colours come from the atmosphere: AtmosphereLuts.cs fits
// them on the CPU to the sky-view LUT (AtmosphereSkyLight.Gradient) and
// publishes atmo_sky_*. The maths is in sky_haze.gdshaderinc, which the
// clouds' resolve shares.
#ifndef SKY_COMMON_GDSHADERINC
#define SKY_COMMON_GDSHADERINC

#include "res://shaders/sky_haze.gdshaderinc"

global uniform vec3 atmo_sky_zenith;
global uniform vec3 atmo_sky_horizon;
global uniform vec3 atmo_sky_sunset;
// Also declared in aerial.gdshaderinc, under the same guard.
#ifndef ATMO_SUN_DIRECTION_DECLARED
#define ATMO_SUN_DIRECTION_DECLARED
// Toward the sun, also once the moon is the light: the sky light's sunset glow (atmo_sky_sunset) faces it.
global uniform vec3 atmo_sun_direction;
#endif
global uniform float atmo_sky_falloff;

vec3 sky_zenith() {
	return atmo_sky_zenith;
}

// Horizon colour in direction dir: warm only in the sun's half of the sky.
vec3 sky_horizon(vec3 dir, vec3 sun_dir) {
	return sky_horizon_of(dir, sun_dir, atmo_sky_horizon, atmo_sky_sunset);
}

// Clear-sky gradient (no sun glow, clouds or ground) for a direction at or
// above the horizon, given that direction's horizon colour. The fit
// (AtmosphereSkyLight.Gradient) puts its horizon 5 % up (HorizonUp), where
// the grass's fuzz looks lowest: its height runs from there (GradientUp).
vec3 sky_gradient(vec3 dir, vec3 horizon) {
	return sky_gradient_of(vec3(dir.x, (dir.y - 0.05) * (1.0 / 0.95), dir.z), horizon, atmo_sky_zenith, atmo_sky_falloff);
}

#endif
