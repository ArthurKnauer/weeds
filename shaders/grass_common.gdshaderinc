// Shared by every grass representation (grass.gdshader blades and
// grass_cards.gdshader alpha cards) so they thin, sway and part identically.
// Requires world.gdshaderinc and meadow.gdshaderinc to be included first.

#include "res://shaders/wind.gdshaderinc"
// blade_height (grass_sway). Shaders that define CANOPY_OWN_DRY_GROWTH do so
// before including this file.
#include "res://shaders/grass_canopy.gdshaderinc"

global uniform vec3 player_position;
#include "res://shaders/canopy_sim.gdshaderinc"

// Driven by GrassField.cs so CPU chunk LOD and GPU thinning always agree
// (GrassField.DrivenShaderParameters); the defaults here only mirror its own.
group_uniforms lod;
uniform float lod_full_distance = 16.0;
uniform float lod_min_fraction = 0.03;
uniform float max_distance = 180.0;
// Cap on blade widening; at sqrt(1 / lod_min_fraction) (5.8 for 0.03) blades keep
// widening for as long as they thin, so the cover holds out to the density floor.
uniform float max_widen = 5.8;
// Extra density close to the viewer: lod_near_multiplier times the base
// density up to lod_near_fade_start, blending back to the base by lod_near_fade_end.
uniform float lod_near_multiplier = 1.0;
uniform float lod_near_fade_start = 5.0;
uniform float lod_near_fade_end = 10.0;
// Instances per square metre of the full set (GrassField.cs), for scatter.
uniform float instance_density = 88.0;
// Cap on scatter jitter (grass_scatter); GrassField.MaxScatterJitter reads it
// to widen the chunk bounds.
uniform float scatter_jitter_max = 0.6;
// GrassField.Seed: fields sharing chunk cells still get their own randoms.
uniform int instance_seed = 0;
// Shadow casters thin out between these distances, one random plant at a
// time, so the grass shadows end without an edge (GrassField.ShadowDistance
// and ShadowFadeLength; chunks that may hold plants nearer cast shadows).
uniform float shadow_fade_start = 6.0;
uniform float shadow_fade_end = 10.0;

group_uniforms wind;
// How far gusts and flutter bend the plants: 1 for grass, less for stiffer
// stems (flowers). The plant's own lean and the player's push are separate.
uniform float wind_bend : hint_range(0.0, 2.0, 0.05) = 1.0;
uniform float flutter = 0.1;
// Blade sway (BladeSway.cs): the flutter comes from the motion texture
// (tools/build_sway_texture.py), so each plant rings like a damped spring at
// its own resonance. sway_frequency is the resonance (Hz) of a plant
// blade_height tall with wind_bend 1.
uniform float sway_frequency = 1.0;
// Shorter plants are stiffer: their sway scales with (height / blade_height)
// to this power. 0: the same bend whatever the height; 1: a blade whose
// thickness grows with its length (half as tall, half the tilt); more: also
// the shelter of the canopy above.
uniform float sway_height_stiffness : hint_range(0.0, 3.0, 0.05) = 1.0;
// Bends up to bend_knee stay as asked; beyond it they roll off smoothly
// toward GRASS_BEND_MAX instead of stopping there, so the strongest gusts and
// the softest plants still bend a little further than the rest and keep
// their flutter. At GRASS_BEND_MAX it is a hard limit (grass_bend_limit).
uniform float bend_knee : hint_range(0.25, 1.25, 0.05) = 0.25;
// How much a plant already bent by its lean, the player's push or the trail
// sways less (Jahrmann's uprightness term): 0 = sways the same however bent;
// 1 = the sway fades to nothing as that bend nears GRASS_BEND_MAX.
uniform float wind_upright : hint_range(0.0, 1.0, 0.05) = 0.0;
uniform sampler2D sway_motion : hint_default_black, filter_linear, repeat_enable;

group_uniforms root_fade;
// Between these distances the dark root colour lifts toward the tip colour,
// by far_root_lift at root_lift_end and beyond: thinned far grass shows its
// lower parts through the gaps, which would otherwise read as dark speckle.
// Plants only: the ground keeps its own root colour.
uniform float root_lift_start = 12.0;
uniform float root_lift_end = 60.0;
uniform float far_root_lift : hint_range(0.0, 1.0, 0.01) = 0.6;

group_uniforms interaction;
uniform float push_radius = 1.3;
uniform float push_strength = 1.0;
// The body parts the grass above this height (m); feet step between and over
// shorter blades, so those are not pushed (see grass_push_reach).
uniform float push_min_height : hint_range(0.0, 1.0, 0.01) = 0.2;

group_uniforms;

// The motion texture's resonance (cycles per tile along x) and the range of
// rows a plant's path drifts per column. Mirrored by build_sway_texture.py
// (a test checks).
const float SWAY_RESONANCE_CYCLES = 16.0;
const float SWAY_DRIFT_MIN = 0.1;
const float SWAY_DRIFT_MAX = 0.2;

// Plants fade out from this fraction of max_distance to all of it
// (mirrored by GrassLod.FadeStartFraction).
const float FADE_START = 0.7;


// Base density (relative to the far-field reference): full up close, then
// ~1/d^2 so the on-screen density stays roughly constant.
float density_base(float d) {
	float f = lod_full_distance / max(d, lod_full_distance);
	return max(f * f, lod_min_fraction);
}

// Fraction of all instances kept at a given distance (the full instance set
// carries the near multiplier). Mirrored by GrassLod.DensityFraction.
float density_fraction(float d) {
	float near = 1.0 - smoothstep(lod_near_fade_start, max(lod_near_fade_end, lod_near_fade_start + 1e-3), d);
	return density_base(d) * (1.0 + (lod_near_multiplier - 1.0) * near) / lod_near_multiplier;
}

// Random seed of one instance, made only of exact integers: the chunk's
// world cell (an instance uniform set by GrassField.cs), the field's seed and
// the instance's index in the low-discrepancy sequence (INSTANCE_CUSTOM.g; not
// INSTANCE_ID, as the buffer is reordered spatially). Hashing positions
// instead would re-roll instances near cell edges whenever the floating
// origin shifts and float rounding of their position changes.
ivec2 grass_seed(ivec2 chunk_cell, int instance_id) {
	uint chunk = world_hash_bits(chunk_cell + ivec2(instance_seed * 7919, instance_seed * -4513));
	return ivec2(instance_id, int(chunk >> 1u));
}

// Offset of an instance from its point in the shared low-discrepancy layout.
// A sparse prefix of that layout is nearly a lattice and every chunk repeats
// it, which reads as crop rows in the distance. Jitter each instance by about
// half the spacing of the sparsest LOD level containing it (rank ~ its
// fraction): far survivors move freely, the dense near set barely changes,
// and since it depends on rank, not distance, nothing swims as you walk.
vec2 grass_scatter(ivec2 seed, float rank) {
	float angle = world_hash(seed + ivec2(4271, -887)) * TAU;
	float radius = sqrt(world_hash(seed + ivec2(-3301, 1597)));
	float spacing = inversesqrt(instance_density * max(rank, 1e-4));
	return vec2(cos(angle), sin(angle)) * radius * min(0.5 * spacing, scatter_jitter_max);
}

// Per-plant randoms in [0, 1): x (r0) height or size and flutter phase, y (r1)
// width, lean, flutter speed and colour, z (r2) yaw. In one place so blades
// and cards draw them with the same seed offsets.
vec3 grass_randoms(ivec2 seed) {
	return vec3(world_hash(seed), world_hash(seed + ivec2(911, 37)), world_hash(seed + ivec2(-71, 513)));
}

// True in the sun's (directional) shadow passes, whose cameras are orthographic; the torch's are not. For any: IN_SHADOW_PASS.
bool is_orthographic(mat4 projection) {
	return projection[3][3] == 1.0;
}

// Height fraction along a plant (0 root, 1 tip) from its interpolated value.
// With MSAA a pixel is shaded at its centre even when the triangle only
// covers one of its samples, so varyings are extrapolated: on sub-pixel
// far blades t ran far above 1 and the backlight (x t) lit single pixels
// white. Clamp everything derived from it.
float grass_height_fraction(float v_height) {
	return clamp(v_height, 0.0, 1.0);
}

// 1 for plants that cast a shadow at this distance, 0 for those that don't.
float grass_casts_shadow(ivec2 seed, float dist) {
	float fade = smoothstep(shadow_fade_start, max(shadow_fade_end, shadow_fade_start + 1e-3), dist);
	return step(fade, world_hash(seed + ivec2(-6113, 2333)));
}

// 0 for plants that cast no shadow at this distance, in shadow passes; 1 otherwise.
float grass_shadow_keep(ivec2 seed, float dist, bool shadow_pass) {
	if (!shadow_pass) {
		return 1.0;
	}
	return grass_casts_shadow(seed, dist);
}

// 1 for instances the LOD keeps, falling to 0 just before one is culled.
float lod_keep(float rank, float frac, float dist) {
	float keep = clamp((frac - rank) / (frac * 0.3), 0.0, 1.0);
	return keep * (1.0 - smoothstep(max_distance * FADE_START, max_distance, dist));
}

// How strongly the player's body bends a plant of this height (m): by the
// share of the plant that stands above push_min_height, the part the legs
// and body sweep. Ankle-high grass stays put, knee-high grass bends about
// three quarters, tall grass nearly fully.
float grass_push_reach(float height) {
	return clamp(1.0 - push_min_height / max(height, 1e-3), 0.0, 1.0);
}

// A plant's height relative to blade_height, within the range the sway
// scales over.
float grass_sway_relative_height(float height) {
	return clamp(height / max(blade_height, 1e-3), 0.5, 2.0);
}

// A plant's sway frequency as a multiple of sway_frequency (see grass_sway).
float grass_sway_frequency_factor(float height, float r0, float r1, float softness) {
	float h1 = fract(r0 * 97.0 + r1 * 61.0);
	return inversesqrt(max(wind_bend * softness, 0.1)) * (0.85 + 0.3 * h1) / grass_sway_relative_height(height);
}

// A plant's sway from the motion texture: x along the wind, y across, each
// N(0, 1) times the stiffness by height (sway_height_stiffness). The plant
// reads the texture along its own line, so the speed sets its resonance:
// sway_frequency for blade_height, higher for shorter plants (f ~ 1 /
// height) and stiffer ones (f ~ sqrt(stiffness), wind_bend ~ 1 /
// stiffness), +-15 % per plant. r0, r1: per-plant randoms; softness scales
// wind_bend for this plant (see grass_bend).
vec2 grass_sway(float height, float r0, float r1, float softness) {
	float h2 = fract(r0 * 53.0 + r1 * 29.0);
	float relative = grass_sway_relative_height(height);
	float f = sway_frequency * grass_sway_frequency_factor(height, r0, r1, softness);
	vec2 path = vec2(1.0, mix(SWAY_DRIFT_MIN, SWAY_DRIFT_MAX, h2));
	return textureLod(sway_motion, vec2(r0, r1) + path * (TIME * f / SWAY_RESONANCE_CYCLES), 0.0).xy
			* pow(relative, sway_height_stiffness);
}

// Horizontal tip displacement asked for (in units of plant height; drawn
// within grass_bend_limit, see grass_bend) at a root position
// (scene coordinates, like player_position): the plant's own lean, travelling
// gusts (simulated near the player while the canopy simulation runs), a
// per-plant flutter (see grass_sway), the player parting the
// grass and the trail the player's feet leave (simulated too). height is
// the plant's full height (m); r0, r1 are per-plant randoms; softness scales
// how far the wind bends it (lean, push and trampling stay), and a softer
// plant sways slower (1 = as wind_bend); gust returns the gust strength for
// wind sheen.
vec2 grass_bend_asked(vec2 root_xz, float root_y, float height, vec2 lean, float r0, float r1, float softness, out float gust) {
	vec2 wdir = wind_dir();
	vec2 world_xz = root_xz + world_origin;
	vec2 away = root_xz - player_position.xz;
	float away_len = length(away);
	float wind = wind_amount_detail(world_xz, wind_wave_detail(away_len), gust);
	// Flutter along (x) and across (y, at 0.35 of it) the wind, with the
	// standard deviation of a sine of amplitude flutter_amount (the flutter
	// the sway replaced, docs/visual/2026-10-16-blade-sway).
	float flutter_amount = flutter * (0.35 + wind_strength * 0.65);
	vec2 flick = grass_sway(height, r0, r1, softness) * (flutter_amount * 0.70710678);
	vec2 sway = wdir * (wind + flick.x);
	vec2 trampled = vec2(0.0);
	float sim = canopy_sim_weight(root_xz);
	if (sim > 0.0) {
		vec2 field = mix(wdir * wind, canopy_sim_bend(world_xz), sim);
		gust = sqrt(length(field) / max(wind_strength * WIND_GUST_GAIN, 1e-4));
		sway = field + wdir * flick.x;
		trampled = canopy_trample_bend(world_xz, fract(r0 * 37.0 + r1 * 17.0)) * sim;
	}

	float vertical = abs(root_y - player_position.y);
	float push = (1.0 - smoothstep(push_radius * 0.25, push_radius, away_len))
			* (1.0 - smoothstep(0.5, 1.5, vertical)) * push_strength * grass_push_reach(height);
	// The bend that isn't wind; the more of it, the less the wind moves the
	// plant (wind_upright). 1.25 is GRASS_BEND_MAX, declared below.
	vec2 rest = lean + away / max(away_len, 1e-3) * push * 1.4 + trampled;
	float upright = 1.0 - smoothstep(0.0, 1.25, length(rest));
	return rest + (sway + vec2(-wdir.y, wdir.x) * flick.y * 0.35)
			* (mix(1.0, upright, wind_upright) * wind_bend * softness);
}

// The largest bend grass_bent_point draws: the tip about 60 degrees over and
// starting to droop. Beyond it the top hooks down (into the ground at about
// 1.9), and grass_bent_length_inv is fitted up to it.
const float GRASS_BEND_MAX = 1.25;

// The bend as drawn: unchanged up to bend_knee, then
// knee + room * tanh((len - knee) / room), which leaves the slope 1 at the
// knee and approaches GRASS_BEND_MAX without reaching it.
vec2 grass_bend_limit(vec2 bend) {
	float len = length(bend);
	float room = GRASS_BEND_MAX - bend_knee;
	float limited = room <= 1e-4 ? min(len, GRASS_BEND_MAX)
			: (len <= bend_knee ? len : bend_knee + room * tanh((len - bend_knee) / room));
	return len > limited ? bend * (limited / len) : bend;
}

// grass_bend_asked within grass_bend_limit.
vec2 grass_bend(vec2 root_xz, float root_y, float height, vec2 lean, float r0, float r1, float softness, out float gust) {
	return grass_bend_limit(grass_bend_asked(root_xz, root_y, height, lean, r0, r1, softness, gust));
}

// Root colour of a plant at this distance from the viewer (see root_fade).
vec3 grass_far_root(vec3 root, vec3 tip, float dist) {
	return mix(root, tip, far_root_lift * smoothstep(root_lift_start, root_lift_end, dist));
}

// 1 / arc length of grass_bent_point per unit height. The length depends only
// on |bend|, so a quadratic in dot(bend, bend) fits it within 0.5 % up to the
// 1.25 clamp (exact: 3-point Gauss-Legendre over grass_bent_tangent; 1.254
// long at the clamp), with no square roots.
float grass_bent_length_inv(vec2 bend) {
	float s = dot(bend, bend);
	return 1.0 - s * (0.1103759 + 0.0139924 * s);
}

// Position along a bent stem at height fraction t, keeping the stem's length
// (without that factor the curve grows up to 25 % longer as it bends).
vec3 grass_bent_point(vec3 root, float height, vec2 bend, float t) {
	height *= grass_bent_length_inv(bend);
	float sag = 0.28 * dot(bend, bend);
	return root + vec3(0.0, height * t * (1.0 - sag * t * t), 0.0)
			+ vec3(bend.x, 0.0, bend.y) * height * 0.75 * t * t;
}

// Tangent of grass_bent_point (unnormalised, per unit height).
vec3 grass_bent_tangent(vec2 bend, float t) {
	float sag = 0.28 * dot(bend, bend);
	return vec3(0.0, 1.0 - 3.0 * sag * t * t, 0.0) + vec3(bend.x, 0.0, bend.y) * 1.5 * t;
}
