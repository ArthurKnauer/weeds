// One step of the canopy simulation (canopy_sim.gdshaderinc, CanopySim.cs):
// each texel is a world cell of the window around the player, a damped
// spring pulled towards the wind field's bend there and coupled to its four
// neighbours, so gusts are followed with lag and overshoot and waves spread.
// Reads the previous state, writes the new one (RGBA: bend xz, velocity xz).
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/wind.gdshaderinc"
#define CANOPY_SIM_CONSTANTS_ONLY
#include "res://shaders/canopy_sim.gdshaderinc"

uniform sampler2D previous : filter_nearest, repeat_enable;
// First (lowest) world cell of the window this step and last step; a cell
// outside last step's window holds stale data and restarts at its target.
uniform vec2 window_origin;
uniform vec2 previous_origin;
uniform vec2 player_world;
// Seconds simulated this step (frame time, clamped by CanopySim.cs).
uniform float step_time;
// The plants' sway frequency (Hz): the honami frequency (WindController).
uniform float natural_frequency;
// 1: critically damped, no overshoot; lower: the canopy swings back.
uniform float damping_ratio;
// Speed (m/s) of waves passing from cell to cell (plants leaning on their
// neighbours); 0: every cell on its own.
uniform float coupling_speed;

bool in_window(vec2 cell, vec2 origin) {
	vec2 r = cell - origin;
	return all(greaterThanEqual(r, vec2(0.0))) && all(lessThan(r, vec2(CANOPY_SIM_SIZE)));
}

// A neighbour's bend; its own bend where the neighbour has no valid state
// (outside the window or just entered it).
vec2 neighbour(ivec2 texel, vec2 cell, ivec2 offset, vec2 own) {
	vec2 other = cell + vec2(offset);
	if (!in_window(other, window_origin) || !in_window(other, previous_origin)) {
		return own;
	}
	int size = int(CANOPY_SIM_SIZE);
	return texelFetch(previous, (texel + offset + size) % size, 0).xy;
}

void fragment() {
	ivec2 texel = ivec2(FRAGCOORD.xy);
	// The window's cell stored in this texel.
	vec2 cell = window_origin + mod(vec2(texel) - window_origin, CANOPY_SIM_SIZE);
	vec2 world = (cell + 0.5) * CANOPY_SIM_CELL;

	// The wind field at this cell (wind_amount_detail, taken apart). The
	// honami waves drive the springs at their own frequency, where a spring
	// answers 1 / (2 damping) times as strongly as to a steady push: their
	// swing drives it that much more weakly (their mean push stays), so the
	// waves near the player come out as strong as the wind field draws them
	// beyond (no seam at the window), but as a resonance that rings on.
	vec2 f = wind_frame(world);
	float envelope = wind_envelope(textureLod(wind_noise, wind_uv_a(f), 0.0).r, textureLod(wind_noise, wind_uv_b(f), 0.0).r);
	float group = textureLod(wind_noise, wind_group_uv(f), 0.0).r;
	float detail = wind_wave_detail(length(world - player_world));
	float steady = WIND_WAVE_MEAN * wind_wave_group(group) * detail;
	float wave = steady + (wind_wave(f, group) * detail - steady) * min(2.0 * damping_ratio, 1.0);
	vec2 wdir = normalize(wind_direction + vec2(1e-5, 0.0));
	vec2 target = wdir * wind_strength * wind_field(envelope, wave);

	vec4 state = vec4(target, 0.0, 0.0);
	if (in_window(cell, previous_origin)) {
		state = texelFetch(previous, texel, 0);
		vec2 bend = state.xy;
		vec2 lap = (neighbour(texel, cell, ivec2(1, 0), bend) + neighbour(texel, cell, ivec2(-1, 0), bend)
				+ neighbour(texel, cell, ivec2(0, 1), bend) + neighbour(texel, cell, ivec2(0, -1), bend)
				- 4.0 * bend) / (CANOPY_SIM_CELL * CANOPY_SIM_CELL);
		float omega = TAU * natural_frequency;
		vec2 accel = omega * omega * (target - bend) - 2.0 * damping_ratio * omega * state.zw
				+ coupling_speed * coupling_speed * lap;
		// Semi-implicit Euler: stable for these springs at any frame rate the
		// step clamp allows.
		state.zw += accel * step_time;
		state.xy += state.zw * step_time;
	}
	COLOR = state;
}
