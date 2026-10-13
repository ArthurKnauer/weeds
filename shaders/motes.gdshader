// Drifting motes carried by the wind. They ride the same travelling gust
// field that bends the grass (wind.gdshaderinc), so when a gust wave sweeps
// across the meadow the motes in it speed up and lift, then settle behind it.
// Emitted in a box around the viewer (the GPUParticles3D follows the player),
// simulated in world space (local_coords off).
shader_type particles;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/wind.gdshaderinc"

group_uniforms emission;
uniform vec3 emission_box_extents = vec3(22.0, 3.0, 22.0);
uniform float scale_min = 0.5;
uniform float scale_max = 1.3;

group_uniforms drift;
// Drift speed (m/s) in typical wind at wind strength 1; scales with the strength.
uniform float drift_speed = 1.6;
// The gust field's typical value at wind strength 1 (as WindAudio.ReferenceWind).
uniform float reference_wind = 0.25;
// How strongly gusts stand out: speed ~ (local wind / typical)^gust_contrast.
// The field itself only varies about +-15%, so this exaggerates it into waves.
uniform float gust_contrast = 3.0;
// Updraft (m/s) per unit of extra gust: motes rise in gusts, sink in lulls.
uniform float gust_lift = 0.5;
// Per-mote random swirl (m/s), so they don't move in lockstep.
uniform float wander = 0.2;
// How quickly (1/s) a mote takes up the local wind: light motes respond fast.
uniform float response = 1.5;
// Motes stay at least this high above the ground.
uniform float ground_clearance = 0.25;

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
		vec3 offset = (vec3(mote_rand(state), mote_rand(state), mote_rand(state)) * 2.0 - 1.0) * emission_box_extents;
		// Born upwind by half a lifetime's drift, so the motes passing by stay centred on the viewer.
		vec2 dir = mote_wind_dir();
		offset.xz -= dir * drift_speed * wind_strength * LIFETIME * 0.5;
		TRANSFORM = mat4(1.0);
		TRANSFORM[3].xyz = (EMISSION_TRANSFORM * vec4(offset, 1.0)).xyz;
	}
	if (RESTART_VELOCITY) {
		VELOCITY = vec3(0.0);
	}
	if (RESTART_CUSTOM) {
		// x: size, y: age (0..1), z: swirl phase.
		CUSTOM = vec4(mix(scale_min, scale_max, mote_rand(state)), 0.0, mote_rand(state) * TAU, 0.0);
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

	float ground = world_height(world_xz) + ground_clearance;
	if (pos.y < ground) {
		TRANSFORM[3].y = ground;
		VELOCITY.y = max(VELOCITY.y, 0.0);
	}

	// Fade in and out over the lifetime.
	float age = CUSTOM.y;
	COLOR = vec4(1.0, 1.0, 1.0, smoothstep(0.0, 0.2, age) * (1.0 - smoothstep(0.8, 1.0, age)));
	float size = CUSTOM.x;
	TRANSFORM[0].xyz = vec3(size, 0.0, 0.0);
	TRANSFORM[1].xyz = vec3(0.0, size, 0.0);
	TRANSFORM[2].xyz = vec3(0.0, 0.0, size);
}
