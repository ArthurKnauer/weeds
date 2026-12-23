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

// How much less than its transmittance T a cloud shows of what is in the sky behind it. The sun's and moon's disks are hundreds of
// times as bright as a dark cloud, so the few percent any dense cloud lets through showed them sharp, the moon with its
// maria; in a real one the light scattered around them drowns the disk by then. So a disk fades out between
// CLOUD_DISK_CLEAR and CLOUD_DISK_HIDDEN of the light coming through; the stars, dimmer by far, only at the last few percent.
// radii: the disks' angular radii as drawn; the edge of the faster fade is a few pixels wide.
const float CLOUD_DISK_HIDDEN = 0.08;
const float CLOUD_DISK_CLEAR = 0.6;
const float CLOUD_STARS_CLEAR = 0.08;
float cloud_disk_share(vec3 dir, vec3 body, float radius, float pixel_angle) {
	return dot(dir, body) <= 0.0 ? 0.0 : 1.0 - smoothstep(radius + pixel_angle, radius + 4.0 * pixel_angle, length(cross(dir, body)));
}
float cloud_sky_visibility(float t, vec3 dir, vec3 sun, vec3 moon, vec2 radii, float pixel_angle) {
	float on_disk = max(cloud_disk_share(dir, sun, radii.x, pixel_angle), cloud_disk_share(dir, moon, radii.y, pixel_angle));
	return mix(smoothstep(0.0, CLOUD_STARS_CLEAR, t), smoothstep(CLOUD_DISK_HIDDEN, CLOUD_DISK_CLEAR, t), on_disk);
}

#endif
