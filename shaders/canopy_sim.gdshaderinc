// The canopy simulation near the player (CanopySim.cs, canopy_sim.gdshader):
// a grid of damped springs, one per 0.25 m cell over 64 m around the player,
// driven by the wind field. It holds the canopy's bend (in units of plant
// height, like wind_amount x the wind direction) and its velocity, so the
// grass has inertia and waves spread from cell to cell. A second pass
// (canopy_trample.gdshader) presses the plants down where the player walks
// and lets them rise again over seconds.
//
// The grid wraps: world cell (x, z) lives in texel (x mod 256, z mod 256),
// so it never moves data as the player walks or the floating origin shifts;
// cells that enter the window start at their wind target.
//
// Define CANOPY_SIM_CONSTANTS_ONLY before including to get only the grid
// constants (the simulation shader itself).
#ifndef CANOPY_SIM_GDSHADERINC
#define CANOPY_SIM_GDSHADERINC

// Mirrored by CanopySim.CellSize and CanopySim.GridSize (a test checks).
const float CANOPY_SIM_CELL = 0.25;
const float CANOPY_SIM_SIZE = 256.0;

// Whether a world cell lies in the window starting at origin.
bool canopy_sim_in_window(vec2 cell, vec2 origin) {
	vec2 r = cell - origin;
	return all(greaterThanEqual(r, vec2(0.0))) && all(lessThan(r, vec2(CANOPY_SIM_SIZE)));
}

#ifndef CANOPY_SIM_CONSTANTS_ONLY

// x: 1 while the simulation runs (key 3), y: which state finished last
// frame (0: canopy_state_a, 1: canopy_state_b). Set by CanopySim.cs.
global uniform vec2 canopy_sim;
// The two states the simulation alternates between (RGBA half floats:
// bend xz, velocity xz), and the two of the trample pass (see
// canopy_trample.gdshader), set on the materials by CanopySim.cs.
uniform sampler2D canopy_state_a : hint_default_black, filter_linear, repeat_enable;
uniform sampler2D canopy_state_b : hint_default_black, filter_linear, repeat_enable;
uniform sampler2D canopy_trample_a : hint_default_black, filter_linear, repeat_enable;
uniform sampler2D canopy_trample_b : hint_default_black, filter_linear, repeat_enable;

// Share of the simulated bend at a scene position (needs player_position):
// full inside the window, fading to the wind field over its outer 6 m (the
// window is snapped to cells, so it may sit up to a cell off the player).
float canopy_sim_weight(vec2 scene_xz) {
	if (canopy_sim.x < 0.5) {
		return 0.0;
	}
	vec2 d = abs(scene_xz - player_position.xz);
	float half_size = CANOPY_SIM_CELL * CANOPY_SIM_SIZE * 0.5;
	return 1.0 - smoothstep(half_size - 8.0, half_size - 2.0, max(d.x, d.y));
}

// Simulated canopy bend at a world position (bilinear between cell centres).
vec2 canopy_sim_bend(vec2 world_xz) {
	vec2 uv = world_xz / (CANOPY_SIM_CELL * CANOPY_SIM_SIZE);
	return (canopy_sim.y < 0.5 ? textureLod(canopy_state_a, uv, 0.0) : textureLod(canopy_state_b, uv, 0.0)).xy;
}

// Trampled bend (in units of plant height) at a world position: away from
// the closest point of the player's path. Plants right on the path go down
// every which way, by r (a per-plant random in [0, 1)).
vec2 canopy_trample_bend(vec2 world_xz, float r) {
	vec2 uv = world_xz / (CANOPY_SIM_CELL * CANOPY_SIM_SIZE);
	vec4 t = canopy_sim.y < 0.5 ? textureLod(canopy_trample_a, uv, 0.0) : textureLod(canopy_trample_b, uv, 0.0);
	vec2 away = -t.xy + vec2(cos(TAU * r), sin(TAU * r)) * (0.02 * t.z);
	return away / max(length(away), 1e-5) * t.z;
}

#endif
#endif
