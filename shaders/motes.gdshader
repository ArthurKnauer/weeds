// Drifting motes carried by the wind. They ride the same travelling gust
// field that bends the grass (wind.gdshaderinc), so when a gust wave sweeps
// across the meadow the motes in it speed up and lift, then settle behind it.
// Emitted over a square around the viewer (the GPUParticles3D follows the
// player), at heights above the local ground that are densest around eye
// height and thin out towards spawn_max_height; simulated in world space
// (local_coords off).
shader_type particles;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/wind.gdshaderinc"

group_uniforms spawn;
// Half size (m) of the square around the viewer that motes are born in.
uniform float emission_half_size : hint_range(5.0, 80.0, 0.5) = 22.0;
// Height above the ground where motes are densest (about eye height).
uniform float spawn_eye_height : hint_range(0.0, 5.0, 0.05) = 1.65;
// Share of motes born below spawn_eye_height (evenly, down to the grass).
uniform float spawn_below_share : hint_range(0.0, 1.0, 0.01) = 0.4;
// Above eye height, density falls off towards this height (and gusts can't lift them higher).
uniform float spawn_max_height : hint_range(0.5, 30.0, 0.05) = 6.75;
// Steepness of that falloff: 1 is even, higher keeps more motes near eye height.
uniform float spawn_falloff : hint_range(0.25, 8.0, 0.05) = 2.5;
// Motes stay at least this high above the ground.
uniform float ground_clearance : hint_range(0.0, 2.0, 0.05) = 0.25;

group_uniforms size;
// Overall size: 1 is the 9 cm quad of the mote mesh. Applies at once.
uniform float size : hint_range(0.05, 5.0, 0.05) = 1.0;
// Each mote's random size is between these (times size); applies to new motes.
uniform float size_min : hint_range(0.05, 4.0, 0.05) = 0.5;
uniform float size_max : hint_range(0.05, 4.0, 0.05) = 1.3;

group_uniforms opacity;
// Each mote's random opacity is between these (times the mote material's
// alpha and the fade over its lifetime); applies to new motes.
uniform float alpha_min : hint_range(0.0, 1.0, 0.01) = 0.5;
uniform float alpha_max : hint_range(0.0, 1.0, 0.01) = 1.0;

group_uniforms drift;
// Wind speed multiplier: drift speed (m/s) in typical wind at wind strength 1;
// scales with the strength.
uniform float drift_speed : hint_range(0.0, 15.0, 0.05) = 1.6;
// The gust field's median value per unit wind strength (measured over the
// meadow, waves included: 5th-95th percentile 0.08-0.84), where motes drift
// at drift_speed.
uniform float reference_wind : hint_range(0.05, 1.5, 0.01) = 0.35;
// How strongly gusts stand out: speed ~ (local wind / median)^gust_contrast.
// At 1.5 the speed ranges about 0.3x (lulls) to 3x (gusts).
uniform float gust_contrast : hint_range(0.0, 5.0, 0.05) = 1.5;
// Updraft (m/s) per unit of extra gust: motes rise in gusts, sink in lulls.
uniform float gust_lift : hint_range(0.0, 5.0, 0.05) = 0.5;
// Per-mote random swirl (m/s), so they don't move in lockstep.
uniform float wander : hint_range(0.0, 3.0, 0.05) = 0.2;
// How quickly (1/s) a mote takes up the local wind: light motes respond fast.
uniform float response : hint_range(0.05, 10.0, 0.05) = 1.5;

group_uniforms;

// PCG hash step: a random float in [0, 1).
float mote_rand(inout uint state) {
	state = state * 747796405u + 2891336453u;
	uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
	return float((word >> 22u) ^ word) * (1.0 / 4294967296.0);
}

vec2 mote_wind_dir() {
	return normalize(wind_direction + vec2(1e-5, 0.0));
}

// Gust factor at a world position: 1 in typical wind, more in gusts, less in lulls.
float mote_gust(vec2 world_xz) {
	float gust;
	float amount = wind_amount(world_xz, gust) / max(wind_strength, 1e-3);
	return min(pow(amount / reference_wind, gust_contrast), 4.0);
}

void start() {
	uint state = NUMBER * 1973u + RANDOM_SEED * 9277u + 1u;
	if (RESTART_POSITION) {
		vec2 offset = (vec2(mote_rand(state), mote_rand(state)) * 2.0 - 1.0) * emission_half_size;
		// Born upwind by half a lifetime's drift, so the motes passing by stay centred on the viewer.
		offset -= mote_wind_dir() * drift_speed * wind_strength * LIFETIME * 0.5;
		vec3 pos = EMISSION_TRANSFORM[3].xyz + vec3(offset.x, 0.0, offset.y);

		// Height above the local ground: even below eye height, falling off above it.
		float u = mote_rand(state);
		float height;
		if (u < spawn_below_share) {
			height = mix(ground_clearance, spawn_eye_height, u / spawn_below_share);
		} else {
			float t = (u - spawn_below_share) / max(1.0 - spawn_below_share, 1e-4);
			height = mix(spawn_eye_height, spawn_max_height, pow(t, spawn_falloff));
		}
		pos.y = world_height(pos.xz + world_origin) + height;
		TRANSFORM = mat4(1.0);
		TRANSFORM[3].xyz = pos;
	}
	if (RESTART_VELOCITY) {
		VELOCITY = vec3(0.0);
	}
	if (RESTART_CUSTOM) {
		// x: size, y: age (0..1), z: swirl phase, w: opacity.
		CUSTOM = vec4(mix(size_min, size_max, mote_rand(state)), 0.0, mote_rand(state) * TAU,
				mix(alpha_min, alpha_max, mote_rand(state)));
	}
}

void process() {
	CUSTOM.y += DELTA / LIFETIME;
	vec3 pos = TRANSFORM[3].xyz;
	vec2 world_xz = pos.xz + world_origin;

	float gust = mote_gust(world_xz);
	vec2 dir = mote_wind_dir();
	vec3 target = vec3(dir.x, 0.0, dir.y) * drift_speed * wind_strength * gust;
	target.y = gust_lift * wind_strength * (gust - 1.0);
	float phase = CUSTOM.z;
	target += wander * vec3(sin(TIME * 0.7 + phase), 0.5 * sin(TIME * 1.1 + phase * 1.7), cos(TIME * 0.9 + phase * 2.3));
	// The engine integrates VELOCITY into the position after process().
	VELOCITY = mix(VELOCITY, target, 1.0 - exp(-response * DELTA));

	float ground = world_height(world_xz);
	if (pos.y < ground + ground_clearance) {
		TRANSFORM[3].y = ground + ground_clearance;
		VELOCITY.y = max(VELOCITY.y, 0.0);
	} else if (pos.y > ground + spawn_max_height) {
		TRANSFORM[3].y = ground + spawn_max_height;
		VELOCITY.y = min(VELOCITY.y, 0.0);
	}

	// Fade in and out over the lifetime.
	float age = CUSTOM.y;
	COLOR = vec4(1.0, 1.0, 1.0, CUSTOM.w * smoothstep(0.0, 0.2, age) * (1.0 - smoothstep(0.8, 1.0, age)));
	float scale = size * CUSTOM.x;
	TRANSFORM[0].xyz = vec3(scale, 0.0, 0.0);
	TRANSFORM[1].xyz = vec3(0.0, scale, 0.0);
	TRANSFORM[2].xyz = vec3(0.0, 0.0, scale);
}
