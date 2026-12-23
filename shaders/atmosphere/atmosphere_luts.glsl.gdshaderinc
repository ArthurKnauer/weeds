// GLSL compute, not a Godot shader (the .gdshaderinc extension only keeps Godot from
// importing it): AtmosphereLuts.cs assembles it with GdShaderGlsl, which inlines the shared
// maths, and compiles it once per pass (PASS 1 transmittance, 2 multiple scattering, 3 sky view,
// 4 the sky light: irradiance and the sky's gradient texels, read back by the CPU, 5 the aerial
// perspective froxels with the clouds' shadows, plan steps 7-8).
// docs/hillaire-sky-plan.md steps 4-5; sebh's UnrealEngineSkyAtmosphere
// (RenderSkyRayMarching.hlsl: TransmittanceLut, NewMultiScattCS, SkyViewLutPS).

#include "res://shaders/atmosphere_maths.gdshaderinc"

// AtmosphereLutKernels.ParamBlock.
layout(set = 0, binding = 0, std140) uniform Params {
	vec4 rayleigh;      // xyz scattering, w scale height
	vec4 mie;           // scattering, extinction, scale height, g
	vec4 ozone;         // xyz absorption, w centre height
	vec4 misc;          // ozone half width, ground albedo, view radius (km), sun cos(zenith)
	vec4 solar;         // xyz solar irradiance at the top (π·K·W × tint), the sky view's light; w cloud height (km)
	vec4 smoke;         // xyz extra Mie absorption (smoke), w unused
	vec4 moon;          // pass 4: xyz toward the moon in the sky view's frame (sun in xy, x toward it), w its weight (0..1)
	vec4 moon_solar;    // pass 4: xyz the moon's irradiance at the top × its weight, w 1 when it lights the sky light
} params;

#if PASS == 5
layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly image3D out_aerial;
#else
layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly image2D out_lut;
#endif
#if PASS >= 2
layout(set = 0, binding = 2) uniform sampler2D transmittance_lut;
#endif
#if PASS >= 3
layout(set = 0, binding = 3) uniform sampler2D multiscatter_lut;
#endif
#if PASS == 4
layout(set = 0, binding = 4) uniform sampler2D skyview_lut;
#ifdef ATMO_MOON
layout(set = 0, binding = 5) uniform sampler2D skyview_moon_lut; // the moon's sky view (lit by its unweighted irradiance)
#endif
#endif

AtmoAir air() {
	return AtmoAir(params.rayleigh.xyz, params.rayleigh.w, params.mie.x, params.mie.y, params.mie.z, params.mie.w,
			params.ozone.xyz, params.ozone.w, params.misc.x, params.misc.y, params.smoke.xyz);
}

#if PASS >= 2
// Transmittance from a point (radius r) toward a direction at cos(zenith) mu; 0 below its horizon.
vec3 transmittance_to(float r, float mu) {
	return textureLod(transmittance_lut, atmo_transmittance_uv(r, mu), 0.0).rgb;
}

// The single-scattering march of a ray from `pos` along `dir` (unit), sebh's
// IntegrateScatteredLuminance: light 1 from sun_dir, Frostbite's per-step integral.
// mie_ray_phase false: the isotropic phase (the MS pass). ground: add the ground's bounce.
// Returns the in-scatter; multi_scat_as_1: the scattering integral (sebh's MultiScatAs1).
vec3 integrate(vec3 pos, vec3 dir, vec3 sun_dir, int steps, bool non_linear, bool mie_ray_phase, bool ground,
		bool use_ms, out vec3 multi_scat_as_1) {
	AtmoAir a = air();
	multi_scat_as_1 = vec3(0.0);
	float t_bottom = atmo_ray_sphere(pos, dir, ATMO_BOTTOM_KM);
	float t_top = atmo_ray_sphere(pos, dir, ATMO_TOP_KM);
	float t_max;
	if (t_bottom < 0.0) {
		if (t_top < 0.0) {
			return vec3(0.0);
		}
		t_max = t_top;
	} else {
		t_max = t_top > 0.0 ? min(t_top, t_bottom) : t_bottom;
	}
	float cos_theta = dot(sun_dir, dir);
	float mie_phase = atmo_mie_phase(a.mie_g, cos_theta);
	float rayleigh_phase = atmo_rayleigh_phase(cos_theta);
	const float uniform_phase = 1.0 / (4.0 * ATMO_PI);
	vec3 L = vec3(0.0);
	vec3 throughput = vec3(1.0);
	float t = 0.0;
	for (int s = 0; s < steps; s++) {
		float dt;
		if (non_linear) {
			float t0 = float(s) / float(steps);
			float t1 = float(s + 1) / float(steps);
			t0 = t_max * t0 * t0;
			t1 = t_max * t1 * t1;
			// The segment's midpoint: sebh's 0.3 put the zenith 4.5 % over a 400-step
			// reference (the samples sit low in each long segment, in denser air).
			t = t0 + (t1 - t0) * 0.5;
			dt = t1 - t0;
		} else {
			float new_t = t_max * (float(s) + 0.3) / float(steps);
			dt = new_t - t;
			t = new_t;
		}
		vec3 p = pos + t * dir;
		float pr = length(p);
		vec3 up = p / pr;
		vec3 rayleigh;
		float mie;
		vec3 extinction;
		atmo_medium(a, pr - ATMO_BOTTOM_KM, rayleigh, mie, extinction);
		vec3 scattering = rayleigh + vec3(mie);
		vec3 sample_t = exp(-extinction * dt);
		float sun_mu = dot(sun_dir, up);
		vec3 to_sun = transmittance_to(pr, sun_mu);
		vec3 phase_scattering = mie_ray_phase ? vec3(mie * mie_phase) + rayleigh * rayleigh_phase : scattering * uniform_phase;
		// The planet's shadow (sebh offsets the sphere by 0.01 km along up).
		float earth = atmo_ray_sphere(p - up * 0.01, sun_dir, ATMO_BOTTOM_KM) >= 0.0 ? 0.0 : 1.0;
		vec3 ms = vec3(0.0);
#if PASS >= 3
		if (use_ms) {
			ms = textureLod(multiscatter_lut, atmo_multiscatter_uv(pr, sun_mu), 0.0).rgb;
		}
#endif
		vec3 S = earth * to_sun * phase_scattering + ms * scattering;
		vec3 safe_ext = max(extinction, vec3(1e-9));
		multi_scat_as_1 += throughput * (scattering - scattering * sample_t) / safe_ext;
		L += throughput * (S - S * sample_t) / safe_ext;
		throughput *= sample_t;
	}
	if (ground && t_bottom > 0.0 && t_max == t_bottom) {
		vec3 p = pos + t_bottom * dir;
		float pr = length(p);
		vec3 up = p / pr;
		float sun_mu = dot(sun_dir, up);
		L += transmittance_to(pr, sun_mu) * throughput * clamp(sun_mu, 0.0, 1.0) * a.ground_albedo / ATMO_PI;
	}
	return L;
}
#endif

#if PASS == 1
// 256 x 64, the u² midpoint rule of Atmosphere.Transmittance at 40 steps.
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	if (any(greaterThanEqual(texel, ivec2(ATMO_TRANSMITTANCE_SIZE)))) {
		return;
	}
	vec2 uv = (vec2(texel) + 0.5) / ATMO_TRANSMITTANCE_SIZE;
	float r;
	float mu;
	atmo_transmittance_params(uv, r, mu);
	imageStore(out_lut, texel, vec4(atmo_transmittance_integral(air(), r, mu, 40), 1.0));
}
#endif

#if PASS == 2
// 32 x 32 workgroups of 64 threads: each thread one of 64 directions (8 x 8 on the sphere),
// summed in shared memory (sebh NewMultiScattCS, Hillaire 2020 eq. 5-10).
layout(local_size_x = 1, local_size_y = 1, local_size_z = 64) in;
shared vec3 shared_ms[64];
shared vec3 shared_l[64];
void main() {
	ivec2 texel = ivec2(gl_WorkGroupID.xy);
	uint z = gl_LocalInvocationID.z;
	vec2 uv = (vec2(texel) + 0.5) / ATMO_MULTISCATTER_SIZE;
	uv = vec2(atmo_sub_uv_to_unit(uv.x, ATMO_MULTISCATTER_SIZE), atmo_sub_uv_to_unit(uv.y, ATMO_MULTISCATTER_SIZE));
	float sun_cos = uv.x * 2.0 - 1.0;
	vec3 sun_dir = vec3(0.0, sun_cos, sqrt(clamp(1.0 - sun_cos * sun_cos, 0.0, 1.0)));
	float r = ATMO_BOTTOM_KM + clamp(uv.y + 0.01, 0.0, 1.0) * (ATMO_TOP_KM - ATMO_BOTTOM_KM - 0.01);
	vec3 pos = vec3(0.0, r, 0.0);
	float i = 0.5 + float(z / 8u);
	float j = 0.5 + float(z % 8u);
	float theta = 2.0 * ATMO_PI * i / 8.0;
	float phi = acos(1.0 - 2.0 * j / 8.0);
	vec3 dir = vec3(cos(theta) * sin(phi), cos(phi), sin(theta) * sin(phi));
	vec3 ms_as_1;
	vec3 L = integrate(pos, dir, sun_dir, 20, false, false, true, false, ms_as_1);
	const float sphere = 4.0 * ATMO_PI;
	shared_ms[z] = ms_as_1 * sphere / 64.0;
	shared_l[z] = L * sphere / 64.0;
	barrier();
	for (uint half_count = 32u; half_count > 0u; half_count >>= 1u) {
		if (z < half_count) {
			shared_ms[z] += shared_ms[z + half_count];
			shared_l[z] += shared_l[z + half_count];
		}
		barrier();
	}
	if (z == 0u) {
		const float isotropic = 1.0 / sphere;
		vec3 f_ms = shared_ms[0] * isotropic;
		vec3 l2 = shared_l[0] * isotropic;
		imageStore(out_lut, texel, vec4(l2 / (1.0 - f_ms), 1.0));
	}
}
#endif

#if PASS == 3
// 192 x 108 at the camera's height, the sun in the x-y plane (azimuth 0), 30 steps
// spaced t² (sebh's variable sample count, fixed here), single scattering plus the MS LUT.
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	if (any(greaterThanEqual(texel, ivec2(ATMO_SKYVIEW_SIZE)))) {
		return;
	}
	vec2 uv = (vec2(texel) + 0.5) / ATMO_SKYVIEW_SIZE;
	float r = params.misc.z;
	float view_cos;
	float light_cos;
	atmo_skyview_params(uv, r, view_cos, light_cos);
	float sun_cos = params.misc.w;
	vec3 sun_dir = normalize(vec3(sqrt(clamp(1.0 - sun_cos * sun_cos, 0.0, 1.0)), sun_cos, 0.0));
	float view_sin = sqrt(clamp(1.0 - view_cos * view_cos, 0.0, 1.0));
	vec3 dir = vec3(view_sin * light_cos, view_cos, view_sin * sqrt(clamp(1.0 - light_cos * light_cos, 0.0, 1.0)));
	vec3 ms_as_1;
	vec3 L = integrate(vec3(0.0, r, 0.0), dir, sun_dir, 30, true, true, false, true, ms_as_1);
	imageStore(out_lut, texel, vec4(L * params.solar.xyz, 1.0));
}
#endif

#if PASS == 4
// 8 x 1, one workgroup of 256 threads per texel (AtmosphereSkyLight.cs reads them back):
// 0 the sky's irradiance on an upward plane at the camera, 1 the same at the clouds' height
// (256 cosine-weighted directions, 16 x 16 strata, one per thread: E = π · mean(L), 30 steps each,
// single scattering plus the MS LUT, as the sky view; 64 directions at 20 steps were 7 % low); 2-6 the sky view's own texels for the grass's sky gradient:
// 2 the zenith, 3 / 4 the horizon (5 % up, where the grass's fuzz clamps its direction) toward /
// away from the sun, 5 / 6 45 deg up toward / away. 7 is 0.
layout(local_size_x = 256, local_size_y = 1, local_size_z = 1) in;
shared vec3 shared_e[256];
void main() {
	int texel = int(gl_WorkGroupID.x);
	uint z = gl_LocalInvocationID.x;
	float sun_cos = params.misc.w;
	vec3 sun_dir = normalize(vec3(sqrt(clamp(1.0 - sun_cos * sun_cos, 0.0, 1.0)), sun_cos, 0.0));
	if (texel <= 1) {
		float r = texel == 0 ? params.misc.z : ATMO_BOTTOM_KM + params.solar.w;
		float phi = 2.0 * ATMO_PI * (0.5 + float(z / 16u)) / 16.0;
		// Cosine-weighted: sin²(zenith) uniform in [0, 1).
		float sin2 = (0.5 + float(z % 16u)) / 16.0;
		float s = sqrt(sin2);
		vec3 dir = vec3(cos(phi) * s, sqrt(1.0 - sin2), sin(phi) * s);
		vec3 ms_as_1;
		vec3 L = integrate(vec3(0.0, r, 0.0), dir, sun_dir, 30, true, true, false, true, ms_as_1);
		vec3 E = L * params.solar.xyz;
#ifdef ATMO_MOON
		// The moonlit sky (sky-todo 2): the variant AtmosphereLuts dispatches while the moon lights the sky.
		E += integrate(vec3(0.0, r, 0.0), dir, normalize(params.moon.xyz), 30, true, true, false, true, ms_as_1) * params.moon_solar.xyz;
#endif
		shared_e[z] = E * (ATMO_PI / 256.0);
		barrier();
		for (uint half_count = 128u; half_count > 0u; half_count >>= 1u) {
			if (z < half_count) {
				shared_e[z] += shared_e[z + half_count];
			}
			barrier();
		}
		if (z == 0u) {
			imageStore(out_lut, ivec2(texel, 0), vec4(shared_e[0], 1.0));
		}
	} else if (z == 0u) {
		vec3 L = vec3(0.0);
		if (texel <= 6) {
			float up = texel == 2 ? 1.0 : (texel <= 4 ? 0.05 : 0.70710678);
			float toward = (texel == 3 || texel == 5) ? 1.0 : -1.0;
			float side = sqrt(max(0.0, 1.0 - up * up));
			vec3 dir = vec3(side * toward, up, 0.0);
			L = textureLod(skyview_lut, atmo_skyview_uv_of(dir, sun_dir, params.misc.z), 0.0).rgb;
#ifdef ATMO_MOON
			L += params.moon.w * textureLod(skyview_moon_lut, atmo_skyview_uv_of(dir, normalize(params.moon.xyz), params.misc.z), 0.0).rgb;
#endif
		}
		imageStore(out_lut, ivec2(texel, 0), vec4(L, 1.0));
	}
}
#endif

#if PASS == 5
// The aerial perspective (sebh RenderCameraVolumePS, as compute): AERIAL_COLUMNS_X x _Y columns over the
// main camera's view (AtmosphereLuts.AerialViewProjection, a margin wider), each marched front to back
// over AERIAL_SLICES slices at distances max·((i + 0.5) / n)² (texel centres at w = sqrt(d / max)), 3 steps a
// slice. Per froxel: rgb the in-scatter from the camera to the slice (× the solar irradiance and
// tint, as the sky view), a the transmittance averaged over the channels. Single scattering with
// the planet's and the clouds' shadows (step 8: SunshineClouds3's sun-space shadow map at each step,
// the sun term only), plus the MS LUT and the valley mist. out_shadow_loss: the in-scatter the clouds'
// shadows took out (the same march without them, minus the shadowed; exactly 0 where the clouds let
// all the sun through), for the sky above the horizon (sky-todo 1b item 8).
// AERIAL_COLUMNS_X/_Y and AERIAL_SLICES come from AtmosphereLutKernels.PassSource.
layout(set = 0, binding = 4) uniform sampler2D cloud_shadow_map;
layout(set = 0, binding = 6, rgba16f) uniform restrict writeonly image3D out_shadow_loss;
layout(set = 0, binding = 5, std140) uniform Aerial {
	mat4 inv_view_proj; // (ndc x, ndc y, 0.5, 1) to a point on the view ray, camera at 0, world axes
	vec4 sun;           // xyz toward the sun (world), w the farthest slice (km)
	vec4 camera;        // xyz the camera (scene, m), w the margin: ndc = uv-ndc × w
	vec4 mist;          // x mist ceiling (km, world height), y its extinction (km⁻¹), z clouds' floor (km), w shadows on
	vec4 shadow_x;      // CloudShadows.UvRows: scene point (m) to the shadow map's uv
	vec4 shadow_y;
	vec4 shadow;        // x strength, y softness (cloud_shadow.gdshaderinc), z the debug test map (0 off, 1 stripes, 2 hole, 3 full), w 1: the map is the moon's
	vec4 moon;          // xyz toward the moon (world)
	vec4 moon_light;    // rgb the moon's irradiance over the sun's × its weight, w 1 when the moon lights the haze
} aerial;

const int AERIAL_STEPS = 3;

// The debug test map (`--shadow-test=stripes|hole`, docs/visual/2026-12-22-shaft-debug): the clouds'
// opacity at shadow-map uv. Stripes: 1 km bands of full shadow every 2 km of light-space y (across the sun rays, in their vertical plane); hole: full
// shadow but for a disc of 1 km radius whose sun column meets the camera's ground 4 km toward the sun.
// Mirrored by shaders/debug/shaft_debug.gdshader's shaft_test_opacity (keep them alike).
float aerial_test_opacity(vec2 uv, float mode) {
	if (mode > 2.5) {
		return 1.0;
	}
	if (mode < 1.5) {
		return fract(uv.y / (2000.0 * length(aerial.shadow_y.xyz))) < 0.5 ? 1.0 : 0.0; // |row| = 1 / extent (m)
	}
	vec3 toward = normalize(vec3(aerial.sun.x, 0.0, aerial.sun.z) + vec3(1e-6, 0.0, 0.0));
	vec3 c = aerial.camera.xyz + toward * 4000.0;
	vec2 cuv = vec2(dot(aerial.shadow_x.xyz, c) + aerial.shadow_x.w, dot(aerial.shadow_y.xyz, c) + aerial.shadow_y.w);
	return length(uv - cuv) < 1000.0 * length(aerial.shadow_x.xyz) ? 0.0 : 1.0;
}

// The share of the direct sun the clouds let through at scene point p (m), height h (km):
// cloud_shadow.gdshaderinc's cloud_sun(), lit outside the map's one tile (it repeats) and above
// the clouds' floor.
// x: the light that comes straight from the sun, y: what the shadows' strength leaves in them, which came through the
// clouds and so is scattered: no glow around the sun (aerial_shadowed_phase()).
vec2 aerial_cloud_sun(vec3 p, float h) {
	if (aerial.mist.w <= 0.0 || h >= aerial.mist.z) {
		return vec2(1.0, 0.0);
	}
	vec2 uv = vec2(dot(aerial.shadow_x.xyz, p) + aerial.shadow_x.w, dot(aerial.shadow_y.xyz, p) + aerial.shadow_y.w);
	if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) {
		return vec2(1.0, 0.0);
	}
	float opacity = 1.0 - clamp(textureLod(cloud_shadow_map, uv, 0.0).r, 0.0, 1.0);
	if (aerial.shadow.z > 0.0) {
		opacity = aerial_test_opacity(uv, aerial.shadow.z);
	}
	float s = clamp(aerial.shadow.y, 0.01, 1.0) * 0.5;
	float shadow = smoothstep(0.5 - s, 0.5 + s, opacity);
	return vec2(1.0 - shadow, (1.0 - aerial.shadow.x) * shadow);
}

// The haze's phase for light from all over a cloud instead of the sun's disk: without its peak, else as it is.
float aerial_shadowed_phase(float mie_phase) {
	return min(mie_phase, 1.0 / (4.0 * ATMO_PI));
}

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
void main() {
	ivec2 column = ivec2(gl_GlobalInvocationID.xy);
	ivec2 columns = ivec2(AERIAL_COLUMNS_X, AERIAL_COLUMNS_Y);
	if (any(greaterThanEqual(column, columns))) {
		return;
	}
	vec2 ndc = ((vec2(column) + 0.5) / vec2(columns) * 2.0 - 1.0) * aerial.camera.w;
	vec4 on_ray = aerial.inv_view_proj * vec4(ndc, 0.5, 1.0);
	vec3 dir = normalize(on_ray.xyz / on_ray.w);
	AtmoAir a = air();
	float r0 = params.misc.z;
	vec3 origin = vec3(0.0, r0, 0.0);
	vec3 sun_dir = aerial.sun.xyz;
	float cos_theta = dot(sun_dir, dir);
	float mie_phase = atmo_mie_phase(a.mie_g, cos_theta);
	float rayleigh_phase = atmo_rayleigh_phase(cos_theta);
	// The moonlit haze (the ATMO_MOON variant, dispatched while the moon lights the haze): the same single scattering plus MS along the moon (its own phase and planet shadow;
	// the clouds' shadow map is the one light's and shades only its haze: after sunset the sun still lights the air high up, and the
	// moon's map laid over that made the haze step in the frame the light turns to the moon).
#ifdef ATMO_MOON
	vec3 moon_dir = aerial.moon.xyz;
	float moon_cos = dot(moon_dir, dir);
	float moon_mie_phase = atmo_mie_phase(a.mie_g, moon_cos);
	float moon_rayleigh_phase = atmo_rayleigh_phase(moon_cos);
#endif
	vec3 L = vec3(0.0);
	vec3 L_lit = vec3(0.0); // the same without the clouds' shadows
	vec3 throughput = vec3(1.0);
	float t_prev = 0.0;
	for (int slice = 0; slice < AERIAL_SLICES; slice++) {
		float f = (float(slice) + 0.5) / float(AERIAL_SLICES);
		float t_slice = aerial.sun.w * f * f;
		float dt = (t_slice - t_prev) / float(AERIAL_STEPS);
		for (int s = 0; s < AERIAL_STEPS; s++) {
			float t = t_prev + (float(s) + 0.5) * dt;
			vec3 p = origin + t * dir;
			float pr = length(p);
			vec3 up = p / pr;
			float h = pr - ATMO_BOTTOM_KM;
			vec3 rayleigh;
			float mie;
			vec3 extinction;
			atmo_medium(a, h, rayleigh, mie, extinction);
			float mist = atmo_mist_extinction(h, aerial.mist.xy);
			mie += mist;
			extinction += vec3(mist);
			vec3 scattering = rayleigh + vec3(mie);
			vec3 sample_t = exp(-extinction * dt);
			float sun_mu = dot(sun_dir, up);
			float earth = atmo_ray_sphere(p - up * 0.01, sun_dir, ATMO_BOTTOM_KM) >= 0.0 ? 0.0 : 1.0;
			vec2 clouds = aerial_cloud_sun(aerial.camera.xyz + dir * (t * 1000.0), h);
			vec2 sun_clouds = aerial.shadow.w > 0.5 ? vec2(1.0, 0.0) : clouds;
			vec3 ms = textureLod(multiscatter_lut, atmo_multiscatter_uv(pr, sun_mu), 0.0).rgb;
			vec3 sun_t = transmittance_to(pr, sun_mu);
			vec3 sun_term = sun_t * (rayleigh * rayleigh_phase + vec3(mie * mie_phase));
			vec3 sun_shadowed = sun_t * (rayleigh * rayleigh_phase + vec3(mie * aerial_shadowed_phase(mie_phase)));
			vec3 S = (earth * sun_clouds.x) * sun_term + (earth * sun_clouds.y) * sun_shadowed + ms * scattering;
			vec3 S_lit = earth * sun_term + ms * scattering;
#ifdef ATMO_MOON
			{
				float moon_mu = dot(moon_dir, up);
				float moon_earth = atmo_ray_sphere(p - up * 0.01, moon_dir, ATMO_BOTTOM_KM) >= 0.0 ? 0.0 : 1.0;
				vec3 moon_ms = textureLod(multiscatter_lut, atmo_multiscatter_uv(pr, moon_mu), 0.0).rgb;
				vec3 moon_t = transmittance_to(pr, moon_mu);
				vec3 moon_term = moon_t * (rayleigh * moon_rayleigh_phase + vec3(mie * moon_mie_phase));
				vec3 moon_shadowed = moon_t * (rayleigh * moon_rayleigh_phase + vec3(mie * aerial_shadowed_phase(moon_mie_phase)));
				vec3 moon_ms_s = moon_ms * scattering * aerial.moon_light.rgb;
				vec2 moon_clouds = aerial.shadow.w > 0.5 ? clouds : vec2(1.0, 0.0);
				S += moon_earth * (moon_clouds.x * moon_term + moon_clouds.y * moon_shadowed) * aerial.moon_light.rgb + moon_ms_s;
				S_lit += moon_earth * moon_term * aerial.moon_light.rgb + moon_ms_s;
			}
#endif
			vec3 safe_ext = max(extinction, vec3(1e-9));
			L += throughput * (S - S * sample_t) / safe_ext;
			L_lit += throughput * (S_lit - S_lit * sample_t) / safe_ext;
			throughput *= sample_t;
		}
		t_prev = t_slice;
		imageStore(out_aerial, ivec3(column, slice), vec4(L * params.solar.xyz, dot(throughput, vec3(1.0 / 3.0))));
		imageStore(out_shadow_loss, ivec3(column, slice), vec4(max(L_lit - L, vec3(0.0)) * params.solar.xyz, 0.0));
	}
}
#endif
