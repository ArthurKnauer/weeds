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

// Draine's phase function (2003): Henyey-Greenstein at alpha 0. 1 + g^2 - 2 g u as (1 - g)^2 + 2 g (1 - u), which keeps
// its digits at the forward peak.
float cloud_draine_phase(float cos_theta, float g, float alpha) {
	float denom = (1.0 - g) * (1.0 - g) + 2.0 * g * max(1.0 - cos_theta, 0.0);
	return (1.0 - g * g) * (1.0 + alpha * cos_theta * cos_theta)
			/ (4.0 * ATMO_PI * denom * sqrt(denom) * (1.0 + alpha * (1.0 + 2.0 * g * g) / 3.0));
}

// The phase function of cloud droplets: Jendersie and d'Eon, "An Approximate Mie Scattering Function for Fog and Cloud
// Rendering", SIGGRAPH 2023 Talks (https://doi.org/10.1145/3587421.3595409), equation 3. droplet: x = g_HG, y = g_D,
// z = alpha, w = w_D for the droplets' diameter (CloudLight.DropletFit). Integrates to 1 over the sphere.
float cloud_droplet_phase(float cos_theta, vec4 droplet) {
	return mix(cloud_draine_phase(cos_theta, droplet.x, 0.0), cloud_draine_phase(cos_theta, droplet.y, droplet.z), droplet.w);
}

// The glow of a cloud with the light behind it, after FableFlight's cloud_glow: lobe, its share of light scattered a few
// times (weight * phase), silver, that of the silver lining, both peaking toward the light; even: lobe's weight spread
// evenly over the sphere; tau: the cloud's optical depth toward the light. Its slow term, 1 / (1 + 0.3 tau), is what gets
// through a thick cloud, and that is scattered so often that it comes from everywhere: so with tau it loses its peak, and
// past CLOUD_DIFFUSE_DEPTH the peaks go ever faster, or the sun and moon show as a round glow through any cloud.
// Only the peak: where the lobe is under even the slow term stays.
const float CLOUD_DIFFUSE_DEPTH = 12.0;
float cloud_backlit_glow(float lobe, float silver, float even, float tau) {
	float depth = tau / CLOUD_DIFFUSE_DEPTH;
	float peak = tau * (1.0 + depth * depth);
	float forward = exp(-0.3 * peak);
	return mix(min(lobe, even), lobe, forward) / (1.0 + 0.3 * tau) + lobe * forward + silver * exp(-0.35 * peak);
}

#endif
