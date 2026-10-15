// The canopy simulation near the player (CanopySim.cs, canopy_sim.gdshader):
// a grid of damped springs, one per 0.25 m cell over 64 m around the player,
// driven by the wind field. It holds the canopy's bend (in units of plant
// height, like wind_amount x the wind direction) and its velocity, so the
// grass has inertia and waves spread from cell to cell.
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

#ifndef CANOPY_SIM_CONSTANTS_ONLY

// x: 1 while the simulation runs (key 3), y: which state finished last
// frame (0: canopy_state_a, 1: canopy_state_b). Set by CanopySim.cs.
global uniform vec2 canopy_sim;
// The two states the simulation alternates between (RGBA half floats:
// bend xz, velocity xz), set on the materials by CanopySim.cs.
uniform sampler2D canopy_state_a : hint_default_black, filter_linear, repeat_enable;
uniform sampler2D canopy_state_b : hint_default_black, filter_linear, repeat_enable;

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

#endif
#endif
