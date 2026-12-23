// The direct light on a cloud, as pure functions in the subset Godot's shader language and GLSL share: SunshineClouds3's
// raymarch includes it (Compute/SunshineClouds3Raymarch.glsl, Meadow patch), and the parity test
// (tests/cloud_light_parity.gdshader against scripts/CloudLight.cs). Include atmosphere_maths.gdshaderinc before it.
#ifndef CLOUD_LIGHT_GDSHADERINC
#define CLOUD_LIGHT_GDSHADERINC

// Atmosphere.SunAngularRadius (0.27 degrees), as a sine.
const float CLOUD_SUN_DISK = 0.00471237;

// The share of the sun's (or moon's) light above the air that reaches a cloud `height` km up, where the light stands at
// cos(zenith) mu, per channel: the air's transmittance, times the share of the disk above the horizon seen from there (the
// planet's shadow, which climbs a cloud after sunset). As Atmosphere.SunAtGround, without its white balance.
vec3 cloud_sunlight(sampler2D transmittance, float height, float mu) {
	float r = ATMO_BOTTOM_KM + max(height, 0.0);
	float horizon = -sqrt(max(0.0, r * r - ATMO_BOTTOM_KM * ATMO_BOTTOM_KM)) / r;
	float disk = smoothstep(horizon - CLOUD_SUN_DISK, horizon + CLOUD_SUN_DISK, mu);
	return textureLod(transmittance, atmo_transmittance_uv(r, max(mu, horizon)), 0.0).rgb * disk;
}

#endif
