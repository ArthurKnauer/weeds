// Glints: far away a pixel covers many blades, and the few that happen to
// mirror the sun toward the eye light it up as a sparkle. A smooth specular
// term can't show that (averaged over the pixel it is a dim sheen), and the
// blades' own specular only shimmers once they are sub-pixel. So the far
// ground and the far blades draw the glints statistically: the ground is cut
// into cells about a pixel across (powers of two, blended between the two
// nearest sizes, so nothing pops as the distance changes), each cell holds a
// random number of glinting facets drawn from a Poisson law around
// glint_density x its area, and the sun's reflection off a facet
// (glint_roughness) is scaled by that count over its mean: 1 on average,
// 0 in most cells and bright in a few. The cells are fixed in the world, so
// the glints stay put as the camera moves; glint_twinkle redraws them over
// time, crossfading, as swaying blades do.
// Requires world.gdshaderinc first (world_origin).
#ifndef GLINTS_GDSHADERINC
#define GLINTS_GDSHADERINC

// 0: no glints, 1: full.
global uniform float glint_strength;
// Glinting facets per square metre: fewer are sparser and brighter.
global uniform float glint_density;
// Roughness of a facet's reflection: how far from the mirror direction a glint still shows.
global uniform float glint_roughness;
// Redraws per second (0: still).
global uniform float glint_twinkle;

uvec4 glint_hash(uvec4 v) {
	// pcg4d (Jarzynski and Olano 2020).
	v = v * 1664525u + 1013904223u;
	v.x += v.y * v.w; v.y += v.z * v.x; v.z += v.x * v.y; v.w += v.y * v.z;
	v ^= v >> 16u;
	v.x += v.y * v.w; v.y += v.z * v.x; v.z += v.x * v.y; v.w += v.y * v.z;
	return v;
}

vec4 glint_unit(uvec4 h) {
	return vec4(h >> 8u) * (1.0 / 16777216.0);
}

// A Poisson-distributed count with mean lambda, from uniforms u and u2.
float glint_poisson(float lambda, float u, float u2) {
	if (lambda > 12.0) {
		// Normal approximation (Box-Muller).
		float g = sqrt(-2.0 * log(max(u, 1e-7))) * cos(6.2831853 * u2);
		return max(round(lambda + sqrt(lambda) * g), 0.0);
	}
	float p = exp(-lambda);
	if (lambda < 1.0) {
		// Usually: a count of 0 to 3 (the rest is under 2 % at lambda 1).
		float p1 = p * lambda;
		float p2 = p1 * lambda * 0.5;
		return u < p ? 0.0 : u < p + p1 ? 1.0 : u < p + p1 + p2 ? 2.0 : 3.0;
	}
	float cdf = p;
	float k = 0.0;
	for (int i = 0; i < 32 && u > cdf; i++) {
		k += 1.0;
		p *= lambda / k;
		cdf += p;
	}
	return k;
}

// The cell of size 2^level m that holds scene position p, numbered from the world's origin: the origin's own cells are
// added as integers, exact however far away. (It is a multiple of 256 m, FloatingOrigin.Quantum, so of any cell but those
// of half a kilometre up, a pixel's size only on the horizon.)
ivec2 glint_cell_of(vec2 p, float level) {
	ivec2 origin = ivec2(world_origin);
	int l = int(level);
	return ivec2(floor(p / exp2(level))) + (l >= 0 ? origin >> l : origin << -l);
}

// Count over its mean in the cell of this size holding p. With glint_twinkle
// each cell redraws at its own phase, crossfading into the next draw.
float glint_cell(vec2 p, float size, float level, float time) {
	uvec2 cell = uvec2(glint_cell_of(p, level));
	uint lv = uint(int(level) + 64);
	float lambda = size * size * glint_density;
	vec4 u = glint_unit(glint_hash(uvec4(cell, lv, 0u)));
	float count;
	if (glint_twinkle <= 0.0) {
		count = glint_poisson(lambda, u.x, u.y);
	} else {
		float t = time * glint_twinkle + u.z;
		float epoch = floor(t);
		vec4 a = glint_unit(glint_hash(uvec4(cell, lv, uint(int(epoch)) * 2u + 1u)));
		vec4 b = glint_unit(glint_hash(uvec4(cell, lv, uint(int(epoch) + 1) * 2u + 1u)));
		count = mix(glint_poisson(lambda, a.x, a.y), glint_poisson(lambda, b.x, b.y), smoothstep(0.0, 1.0, t - epoch));
	}
	return count / max(lambda, 1e-6);
}

// The cells of one size along the pixel's footprint (up to 2 along its long axis).
float glint_level(vec2 p, vec2 along, float major, float level, float time) {
	float size = exp2(level);
	float n = clamp(ceil(major / size), 1.0, 2.0);
	float span = min(major, 2.0 * size);
	float sum = 0.0;
	for (float i = 0.0; i < n; i += 1.0) {
		sum += glint_cell(p + along * (((i + 0.5) / n - 0.5) * span), size, level, time);
	}
	return sum / n;
}

float glint_at(vec2 p, vec2 along, vec2 footprint, float time) {
	float level = log2(max(footprint.x, 1e-3));
	float base = floor(level);
	return mix(glint_level(p, along, footprint.y, base, time),
			glint_level(p, along, footprint.y, base + 1.0, time), level - base);
}

// The facets' reflection lobe toward the eye relative to its peak (GGX with
// glint_roughness), 0 with the sun behind the ground. Glints are only drawn
// where it is above GLINT_LOBE_CUTOFF: elsewhere they would be faint anyway.
const float GLINT_LOBE_CUTOFF = 0.01;

float glint_lobe(vec3 n, vec3 sun, vec3 view) {
	if (dot(n, sun) <= 0.0 || dot(n, view) <= 0.0) {
		return 0.0;
	}
	float c = dot(n, normalize(sun + view));
	float a2 = glint_roughness * glint_roughness;
	a2 *= a2;
	float q = 1.0 + (a2 - 1.0) * c * c;
	return a2 * a2 / max(q * q, 1e-12);
}

// The glint factor (mean 1) of the pixel at scene_xz, at dist from the eye;
// view: world direction to the eye, field_n: the ground's normal, sun:
// world direction to the sun; pixel_angle: radians per pixel
// (glint_pixel_angle). 0 where the lobe is below GLINT_LOBE_CUTOFF.
float glint_factor(vec2 scene_xz, float dist, vec3 view, vec3 field_n, vec3 sun, float pixel_angle, float time) {
#ifndef DEBUG_VIEW_GLINTS // the glints view shows the factor at any sun angle
	if (glint_lobe(field_n, sun, view) < GLINT_LOBE_CUTOFF) {
		return 0.0;
	}
#endif
	float minor = dist * pixel_angle;
	float cos_view = max(abs(dot(view, field_n)), 0.05);
	vec2 flat_view = view.xz;
	vec2 along = dot(flat_view, flat_view) > 1e-8 ? normalize(flat_view) : vec2(1.0, 0.0);
	return glint_at(scene_xz, along, vec2(minor, minor / cos_view), time);
}

// Blades: a far blade is itself a facet. It glints with probability
// glint_density / blades_per_m2 (the blades around it, after the distance
// thinning), and the result is that over its mean, as glint_factor: per
// vertex, stable as long as the blade stands. seed: the blade's own random.
float glint_blade(float seed, float blades_per_m2, float time) {
	float q = clamp(glint_density / max(blades_per_m2, 1e-3), 1e-4, 1.0);
	uint s = floatBitsToUint(seed);
	vec4 u = glint_unit(glint_hash(uvec4(s, 91u, 0u, 0u)));
	if (glint_twinkle <= 0.0) {
		return (u.x < q ? 1.0 : 0.0) / q;
	}
	float t = time * glint_twinkle + u.z;
	float epoch = floor(t);
	float a = glint_unit(glint_hash(uvec4(s, 91u, uint(int(epoch)) * 2u + 1u, 0u))).x < q ? 1.0 : 0.0;
	float b = glint_unit(glint_hash(uvec4(s, 91u, uint(int(epoch) + 1) * 2u + 1u, 0u))).x < q ? 1.0 : 0.0;
	return mix(a, b, smoothstep(0.0, 1.0, t - epoch)) / q;
}

// Radians per pixel of this camera (abs: Godot's projection flips y).
float glint_pixel_angle(mat4 projection, vec2 viewport_size) {
	return 2.0 / (abs(projection[1][1]) * viewport_size.y);
}

// The sun's reflection off the glinting facets (GGX, Fresnel of a waxy
// cuticle, f0 0.04) times amount (glint factor x strength x where it applies).
vec3 glint_light(vec3 n, vec3 l, vec3 v, vec3 light_color, float attenuation, float amount) {
	float ndotl = max(dot(n, l), 0.0);
	float ndotv = max(dot(n, v), 1e-4);
	vec3 h = normalize(l + v);
	float ndoth = clamp(dot(n, h), 0.0, 1.0);
	float alpha = glint_roughness * glint_roughness;
	float a = ndoth * alpha;
	float k = alpha / (1.0 - ndoth * ndoth + a * a);
	float d = k * k * (1.0 / PI);
	float g = 0.5 / mix(2.0 * ndotl * ndotv, ndotl + ndotv, alpha);
	float ldoth = clamp(dot(l, h), 0.0, 1.0);
	float f = 0.04 + 0.96 * pow(1.0 - ldoth, 5.0);
	return light_color * attenuation * ndotl * d * g * f * amount;
}

#endif
