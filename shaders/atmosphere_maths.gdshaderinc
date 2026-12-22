// The physical sky's shared maths (docs/hillaire-sky-plan.md; Hillaire 2020, sebh's
// UnrealEngineSkyAtmosphere): the air's density profiles, the phase functions, ray/sphere
// intersection and the LUT mappings. Plain GLSL valid in Godot's shading language too: no
// Godot built-ins, no uniforms. The LUT compute (shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc,
// through GdShaderGlsl) and sky.gdshader include it; scripts/Atmosphere.cs is the C# copy
// (parity unit tests in tests/TestRunner.Atmosphere.cs).
// Lengths in km, coefficients in km⁻¹. Positions are relative to the planet's centre, y up.

#ifndef ATMOSPHERE_MATHS_GDSHADERINC
#define ATMOSPHERE_MATHS_GDSHADERINC

const float ATMO_PI = 3.14159265358979;
// Atmosphere.PlanetRadiusKm and TopRadiusKm.
const float ATMO_BOTTOM_KM = 6360.0;
const float ATMO_TOP_KM = 6460.0;
const vec2 ATMO_TRANSMITTANCE_SIZE = vec2(256.0, 64.0);
const float ATMO_MULTISCATTER_SIZE = 32.0;
const vec2 ATMO_SKYVIEW_SIZE = vec2(192.0, 108.0);

// The air (Atmosphere.cs AtmosphereParams).
struct AtmoAir {
	vec3 rayleigh_scattering;
	float rayleigh_height;
	float mie_scattering;
	float mie_extinction;
	float mie_height;
	float mie_g;
	vec3 ozone_absorption;
	float ozone_center;
	float ozone_half_width;
	float ground_albedo;
	vec3 mie_absorption; // extra Mie absorption per channel (smoke), km⁻¹ at the ground
};

// Nearest t >= 0 where the ray o + t·d meets the sphere of radius `radius` around the
// origin, -1 when it misses or lies behind.
float atmo_ray_sphere(vec3 o, vec3 d, float radius) {
	float b = dot(o, d);
	float c = dot(o, o) - radius * radius;
	float disc = b * b - c;
	if (disc < 0.0) {
		return -1.0;
	}
	float s = sqrt(disc);
	float t0 = -b - s;
	float t1 = -b + s;
	if (t0 >= 0.0) {
		return t0;
	}
	return t1 >= 0.0 ? t1 : -1.0;
}

// Scattering and extinction at a height above the ground (km).
void atmo_medium(AtmoAir air, float height, out vec3 rayleigh, out float mie, out vec3 extinction) {
	float h = max(height, 0.0);
	rayleigh = air.rayleigh_scattering * exp(-h / air.rayleigh_height);
	float mie_density = exp(-h / air.mie_height);
	mie = air.mie_scattering * mie_density;
	float ozone = max(0.0, 1.0 - abs(h - air.ozone_center) / air.ozone_half_width);
	extinction = rayleigh + (vec3(air.mie_extinction) + air.mie_absorption) * mie_density + air.ozone_absorption * ozone;
}

// The valley mist (plan step 7, the preset's MistHeight / MistDensity): an extra Mie layer below
// mist.x (km, world height, may be below the planet's surface height 0), its extinction (km⁻¹)
// rising from 0 at the ceiling to mist.y over ATMO_MIST_RAMP_KM below it. It scatters as the Mie
// aerosol (albedo 1). Only the aerial perspective carries it (its scale, metres, is far below the
// transmittance LUT's resolution); Atmosphere.MistExtinction is the C# copy.
const float ATMO_MIST_RAMP_KM = 0.02;
float atmo_mist_extinction(float height, vec2 mist) {
	if (mist.y <= 0.0 || height >= mist.x) {
		return 0.0;
	}
	return mist.y * (1.0 - exp(-(mist.x - height) / ATMO_MIST_RAMP_KM));
}

float atmo_rayleigh_phase(float cos_theta) {
	return 3.0 / (16.0 * ATMO_PI) * (1.0 + cos_theta * cos_theta);
}

// Henyey-Greenstein; cos_theta = dot(view direction, sun direction), so it peaks toward the sun.
float atmo_mie_phase(float g, float cos_theta) {
	float denom = 1.0 + g * g - 2.0 * g * cos_theta;
	return (1.0 - g * g) / (4.0 * ATMO_PI * denom * sqrt(denom));
}

// A [0, 1] coordinate onto the texel centres of a LUT of `size` texels and back (sebh).
float atmo_unit_to_sub_uv(float u, float size) {
	return (u + 0.5 / size) * (size / (size + 1.0));
}
float atmo_sub_uv_to_unit(float u, float size) {
	return (u - 0.5 / size) * (size / (size - 1.0));
}

// Transmittance LUT (Bruneton's mapping, sebh): u from the shortest to the longest ray to the
// top, v from the ground to the top. Only rays that miss the ground.
vec2 atmo_transmittance_uv(float r, float mu) {
	float H = sqrt(ATMO_TOP_KM * ATMO_TOP_KM - ATMO_BOTTOM_KM * ATMO_BOTTOM_KM);
	float rho = sqrt(max(0.0, r * r - ATMO_BOTTOM_KM * ATMO_BOTTOM_KM));
	float disc = r * r * (mu * mu - 1.0) + ATMO_TOP_KM * ATMO_TOP_KM;
	float d = max(0.0, -r * mu + sqrt(max(disc, 0.0)));
	float d_min = ATMO_TOP_KM - r;
	float d_max = rho + H;
	return vec2((d - d_min) / (d_max - d_min), rho / H);
}

void atmo_transmittance_params(vec2 uv, out float r, out float mu) {
	float H = sqrt(ATMO_TOP_KM * ATMO_TOP_KM - ATMO_BOTTOM_KM * ATMO_BOTTOM_KM);
	float rho = H * uv.y;
	r = sqrt(rho * rho + ATMO_BOTTOM_KM * ATMO_BOTTOM_KM);
	float d_min = ATMO_TOP_KM - r;
	float d_max = rho + H;
	float d = d_min + uv.x * (d_max - d_min);
	mu = d == 0.0 ? 1.0 : (H * H - rho * rho - d * d) / (2.0 * r * d);
	mu = clamp(mu, -1.0, 1.0);
}

// Transmittance from radius r to the top along cos(zenith) mu, 0 into the ground: the
// midpoint rule over t = L·u² (dense near the start), exactly as Atmosphere.Transmittance.
vec3 atmo_transmittance_integral(AtmoAir air, float r, float mu, int steps) {
	float ground = r * r * (mu * mu - 1.0) + ATMO_BOTTOM_KM * ATMO_BOTTOM_KM;
	if (mu < 0.0 && ground >= 0.0 && -r * mu - sqrt(ground) > 0.0) {
		return vec3(0.0);
	}
	float len = -r * mu + sqrt(max(0.0, r * r * (mu * mu - 1.0) + ATMO_TOP_KM * ATMO_TOP_KM));
	vec3 depth = vec3(0.0);
	for (int i = 0; i < steps; i++) {
		float u = (float(i) + 0.5) / float(steps);
		float t = len * u * u;
		float dt = 2.0 * len * u / float(steps);
		float h = sqrt(r * r + t * t + 2.0 * r * t * mu) - ATMO_BOTTOM_KM;
		vec3 rayleigh;
		float mie;
		vec3 extinction;
		atmo_medium(air, h, rayleigh, mie, extinction);
		depth += extinction * dt;
	}
	return exp(-depth);
}

// Multiple-scattering LUT: u the sun's cos(zenith) from -1 to 1, v the height (sebh).
vec2 atmo_multiscatter_uv(float r, float mu_sun) {
	vec2 uv = clamp(vec2(mu_sun * 0.5 + 0.5, (r - ATMO_BOTTOM_KM) / (ATMO_TOP_KM - ATMO_BOTTOM_KM)), 0.0, 1.0);
	return vec2(atmo_unit_to_sub_uv(uv.x, ATMO_MULTISCATTER_SIZE), atmo_unit_to_sub_uv(uv.y, ATMO_MULTISCATTER_SIZE));
}

// Sky-view LUT (sebh, non-linear latitude: dense at the horizon). v: zenith to horizon in the
// top half, horizon to nadir in the bottom; u: the azimuth from the sun (u 0, light_view_cos 1)
// to away from it (u 1), sqrt-spaced so the sun's side has more texels.
vec2 atmo_skyview_uv(bool ground, float view_zenith_cos, float light_view_cos, float r) {
	float v_horizon = sqrt(max(0.0, r * r - ATMO_BOTTOM_KM * ATMO_BOTTOM_KM));
	float beta = acos(clamp(v_horizon / r, -1.0, 1.0));
	float zenith_horizon = ATMO_PI - beta;
	float zenith = acos(clamp(view_zenith_cos, -1.0, 1.0));
	vec2 uv;
	if (!ground) {
		float coord = 1.0 - sqrt(max(0.0, 1.0 - zenith / zenith_horizon));
		uv.y = coord * 0.5;
	} else {
		float coord = sqrt(clamp((zenith - zenith_horizon) / beta, 0.0, 1.0));
		uv.y = coord * 0.5 + 0.5;
	}
	uv.x = sqrt(clamp(-light_view_cos * 0.5 + 0.5, 0.0, 1.0));
	return vec2(atmo_unit_to_sub_uv(uv.x, ATMO_SKYVIEW_SIZE.x), atmo_unit_to_sub_uv(uv.y, ATMO_SKYVIEW_SIZE.y));
}

void atmo_skyview_params(vec2 uv_in, float r, out float view_zenith_cos, out float light_view_cos) {
	vec2 uv = vec2(atmo_sub_uv_to_unit(uv_in.x, ATMO_SKYVIEW_SIZE.x), atmo_sub_uv_to_unit(uv_in.y, ATMO_SKYVIEW_SIZE.y));
	float v_horizon = sqrt(max(0.0, r * r - ATMO_BOTTOM_KM * ATMO_BOTTOM_KM));
	float beta = acos(clamp(v_horizon / r, -1.0, 1.0));
	float zenith_horizon = ATMO_PI - beta;
	if (uv.y < 0.5) {
		float coord = 1.0 - 2.0 * uv.y;
		coord = 1.0 - coord * coord;
		view_zenith_cos = cos(zenith_horizon * coord);
	} else {
		float coord = uv.y * 2.0 - 1.0;
		view_zenith_cos = cos(zenith_horizon + beta * coord * coord);
	}
	float c = uv.x * uv.x;
	light_view_cos = -(c * 2.0 - 1.0);
}

// The sky-view LUT's coordinates of a view direction (y up) from radius r, with the sun at
// sun_dir: sebh's FASTSKY lookup.
vec2 atmo_skyview_uv_of(vec3 dir, vec3 sun_dir, float r) {
	vec2 d = dir.xz;
	vec2 s = sun_dir.xz;
	float dl = length(d);
	float sl = length(s);
	float light_view_cos = (dl > 1e-6 && sl > 1e-6) ? dot(d, s) / (dl * sl) : 1.0;
	bool ground = atmo_ray_sphere(vec3(0.0, r, 0.0), dir, ATMO_BOTTOM_KM) >= 0.0;
	return atmo_skyview_uv(ground, dir.y, light_view_cos, r);
}

#endif
