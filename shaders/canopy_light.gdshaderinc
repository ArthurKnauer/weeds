// Direct lighting for a custom light() that dims only the sun under the grass
// canopy (docs/canopy-shadow-edge.md, section 4). Godot gives a light one
// shadow map; the canopy's shadow comes from the depth below the canopy top
// instead (grass_sun_through), so it reaches any distance and has no edge.
//
// A custom light() replaces Godot's whole direct term, so this is Godot
// 4.7's own light_compute (scene_forward_lights_inc.glsl) for the modes the
// plants and the ground use: diffuse_burley, specular_schlick_ggx, BACKLIGHT
// and RIM, and ANISOTROPY along a blade's long axis (the default flow),
// derived from the flat blade's normal and the up direction. Left out: the
// light's angular size (0 on the sun) and the specular energy compensation
// (from a DFG texture light() cannot read; within 1 % of 1 for this f0).
// Godot still multiplies the diffuse by ALBEDO and AO afterwards, as without
// light().
//
// Requires grass_canopy.gdshaderinc first (sun_direction, occlusion_depth).
#ifndef CANOPY_LIGHT_GDSHADERINC
#define CANOPY_LIGHT_GDSHADERINC

// Share of the direct sun the canopy takes deep inside it
// (CanopyShadow.Factor; 0 when off or when the second sun casts it).
global uniform float canopy_sun_shadow;

// The direct sun left at a point that gets sun_through of it through the canopy.
float canopy_sun(float sun_through) {
	return 1.0 - canopy_sun_shadow * (1.0 - sun_through);
}

// grass_sun_through averaged over a canopy h metres tall (the mean of
// exp(-depth / d) over 0..h is d / h * (1 - exp(-h / d))): for the far
// ground, which shows the whole canopy at once.
float canopy_mean_sun_through(float h) {
	float d = occlusion_depth * max(sun_direction.y, 0.25);
	h = max(h, 1e-3);
	return d / h * (1.0 - exp(-h / d));
}

float canopy_schlick(float u) {
	float m = 1.0 - u;
	float m2 = m * m;
	return m2 * m2 * m;
}

// Godot's specular_schlick_ggx without the Fresnel's f0: cndotl x D x G (x)
// and that times Schlick's (1 - l.h)^5 (y), so the specular is
// canopy_specular(terms, f0). The rest as canopy_light. Split out so the
// blades can run it per vertex for the sun (grass.gdshader).
vec2 canopy_specular_terms(vec3 n, vec3 l, vec3 v, float roughness, vec3 up, vec3 flat_n, float anisotropy) {
	float cndotl = clamp(dot(n, l), 0.0, 1.0);
	float cndotv = max(dot(n, v), 1e-4);
	vec3 h = normalize(v + l);
	float cldoth = clamp(dot(l, h), 0.0, 1.0);
	float cndoth = clamp(dot(n, h), 0.0, 1.0);
	float alpha = roughness * roughness;
	float d;
	float g;
	if (anisotropy > 0.0) {
		// A blade lying flat (flat_n = up) has no long axis left: any will do.
		vec3 f = normalize(flat_n);
		vec3 t = up - f * dot(f, up);
		t *= inversesqrt(max(dot(t, t), 1e-8));
		vec3 b = cross(t, f);
		float aspect = sqrt(1.0 - anisotropy * 0.9);
		float ax = alpha / aspect;
		float ay = alpha * aspect;
		float a2 = ax * ay;
		vec3 dv = vec3(ay * dot(t, h), ax * dot(b, h), a2 * cndoth);
		float w2 = a2 / dot(dv, dv);
		d = a2 * w2 * w2 * (1.0 / PI);
		float lambda_v = cndotl * length(vec3(ax * dot(t, v), ay * dot(b, v), cndotv));
		float lambda_l = cndotv * length(vec3(ax * dot(t, l), ay * dot(b, l), cndotl));
		g = 0.5 / (lambda_v + lambda_l);
	} else {
		float a = cndoth * alpha;
		float k = alpha / (1.0 - cndoth * cndoth + a * a);
		d = k * k * (1.0 / PI);
		g = 0.5 / mix(2.0 * cndotl * cndotv, cndotl + cndotv, alpha);
	}
	float x = cndotl * d * g;
	return vec2(x, x * canopy_schlick(cldoth));
}

// The specular reflectance from canopy_specular_terms: f0 + (f90 - f0) x Schlick, times cndotl x D x G.
float canopy_specular(vec2 terms, float f0) {
	float f90 = clamp(f0 * 50.0 * 0.99, 0.0, 1.0);
	return f0 * terms.x + (f90 - f0) * terms.y;
}

// Godot's light_compute, non-metallic. f0: 0.16 * SPECULAR^2 (0 skips the
// specular); rim and rim_tint as RIM and RIM_TINT; anisotropy as ANISOTROPY
// (0: isotropic, up and flat_n unused). The anisotropy runs along a blade,
// whose side axis is horizontal: up (the world's, in n's space) projected
// onto the flat blade (normal flat_n, before rounding and the field normal
// blend) is its long axis, so no tangent interpolants are needed
// (docs/perf/2026-10-22-anisotropy-from-normal).
void canopy_light(vec3 n, vec3 l, vec3 v, vec3 light_color, float attenuation, bool directional,
		float roughness, vec3 albedo, vec3 backlight, float rim, float rim_tint, float f0, float specular_amount,
		vec3 up, vec3 flat_n, float anisotropy,
		inout vec3 diffuse_light, inout vec3 specular_light) {
	float ndotl = min(dot(n, l), 1.0);
	float cndotv = max(dot(n, v), 1e-4);
	if (!directional && attenuation <= 0.0) {
		return;
	}
	// Godot leaves the rim unattenuated; an omni or spot light then lit the
	// rim at full strength in every Forward+ cluster cell it touches, past its
	// range (blocky patches round a pumpkin). The sun keeps it as Godot has it.
	float rim_light = pow(max(1e-4, 1.0 - cndotv), max(0.0, (1.0 - roughness) * 16.0));
	diffuse_light += rim_light * rim * mix(vec3(1.0), albedo, rim_tint) * light_color * (directional ? 1.0 : attenuation);
	float cndotl = max(ndotl, 0.0);
	vec3 h = normalize(v + l);
	float cldoth = clamp(dot(l, h), 0.0, 1.0);
	float fd90_minus_1 = 2.0 * cldoth * cldoth * roughness - 0.5;
	float fdv = 1.0 + fd90_minus_1 * canopy_schlick(cndotv);
	float fdl = 1.0 + fd90_minus_1 * canopy_schlick(cndotl);
	float diffuse_brdf_nl = (1.0 / PI) * fdv * fdl * cndotl;
	diffuse_light += light_color * diffuse_brdf_nl * attenuation;
	diffuse_light += light_color * (1.0 / PI - diffuse_brdf_nl) * backlight * attenuation;

	if (f0 > 0.0 && roughness > 0.0) {
		vec2 terms = canopy_specular_terms(n, l, v, roughness, up, flat_n, anisotropy);
		specular_light += canopy_specular(terms, f0) * light_color * attenuation * specular_amount;
	}
}

#endif
