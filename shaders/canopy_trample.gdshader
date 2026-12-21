// The trampled canopy (canopy_sim.gdshaderinc, CanopySim.cs): plants near
// the player are pressed down away from the point where the player passed
// closest, so walking parts them to either side of the path and standing
// presses them outwards, deepest at the player's position, none at the
// rim. They rise again over seconds after the player has left. Each texel
// is a world cell of the window around the player.
//
// RGBA: xy the offset (m) from the cell to the closest point of the
// player's path times b; b the trampled bend (in units of plant height);
// a the bend that closest pass asked for (decaying like b). The offset is
// stored, not the bend's direction: across a path it is linear (zero on the
// path), so blending cells gives each plant its own offset, where unit
// directions pointing left and right would cancel on the path.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#define CANOPY_SIM_CONSTANTS_ONLY
#include "res://shaders/canopy_sim.gdshaderinc"

// This pass's last output.
uniform sampler2D previous : filter_nearest, repeat_enable;
// First (lowest) world cell of the window this step and last step; a cell
// outside last step's window holds stale data and starts upright.
uniform vec2 window_origin;
uniform vec2 previous_origin;
uniform vec2 player_world;
// The player's position last step (player_world after a teleport): the
// path walked this step is the segment between them, so the closest point
// of the path does not depend on how far apart the frames sample it.
uniform vec2 previous_player;
// 1 while the player's feet are on the ground, 0 in the air or flying.
uniform float contact;
// Seconds simulated this step.
uniform float step_time;
// Radius (m) around the player's position within which plants are pressed.
uniform float trample_radius;
// Bend (in units of plant height) of plants at the player's position.
uniform float trample_depth;
// Seconds the plants take to go down.
uniform float press_time;
// Seconds after which a trampled plant has risen to 1/e of its bend.
uniform float recovery_time;

// The target is RGBA half floats, and writing to it drops the bits below
// half precision (towards zero, on the RX 6800). A slow decay changes a
// value by less than one step per frame, so every frame would lose a whole
// step instead: at 144 fps a 60 s recovery came out as 12 s. Adding a
// random fraction of a step first rounds right on average.
vec4 dither_half(vec4 v, vec2 texel) {
	vec4 u = fract(sin(vec4(dot(texel, vec2(12.9898, 78.233)) + TIME * vec4(1.0, 1.7, 2.3, 2.9))) * 43758.5453);
	vec4 step_size = exp2(floor(log2(max(abs(v), vec4(6.1e-5)))) - 10.0);
	return v + sign(v) * u * step_size;
}

void fragment() {
	ivec2 texel = ivec2(FRAGCOORD.xy);
	vec2 cell = window_origin + mod(vec2(texel) - window_origin, CANOPY_SIM_SIZE);
	vec2 world = (cell + 0.5) * CANOPY_SIM_CELL;

	vec4 state = vec4(0.0);
	if (canopy_sim_in_window(cell, previous_origin)) {
		state = texelFetch(previous, texel, 0);
		vec2 source = state.xy / max(state.z, 1e-4);
		float rise = exp(-step_time / max(recovery_time, 1e-3));
		float bend = state.z * rise;
		float peak = state.w * rise;

		// Nearer than at any pass so far (whose ask has decayed since): the
		// closest point of the path so far.
		vec2 walked = player_world - previous_player;
		vec2 closest = previous_player + walked * clamp(dot(world - previous_player, walked) / max(dot(walked, walked), 1e-8), 0.0, 1.0);
		vec2 to_player = closest - world;
		float asked = trample_depth * contact * (1.0 - smoothstep(0.0, trample_radius, length(to_player)));
		if (asked > peak) {
			peak = asked;
			source = to_player;
		}
		bend = mix(bend, peak, 1.0 - exp(-step_time / max(press_time, 1e-3)));
		state = dither_half(vec4(source * bend, bend, peak), vec2(texel));
	}
	COLOR = state;
}
