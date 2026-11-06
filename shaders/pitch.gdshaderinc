// The playing field's markings (scripts/PitchMarkings.cs sets them once the
// field is placed): the usual lines of a soccer pitch, at their real sizes,
// pitch_size.z wide. The grass blades on them turn white (grass_blade, in the
// compute pass) and so does the ground under them (terrain), so the lines show
// through the gaps. In world xz, so they stay put through origin shifts.
#ifndef PITCH_GDSHADERINC
#define PITCH_GDSHADERINC

// The field's centre (world xz) and its long axis (unit xz); a zero axis: no field.
uniform vec4 pitch_frame = vec4(0.0);
// Half the field's length and width, and the lines' width (m).
uniform vec3 pitch_size = vec3(0.0);

// The markings' white (linear albedo): painted lines, a little short of paper white.
const vec3 PITCH_WHITE = vec3(0.78, 0.8, 0.78);

// Mown blades and their shadow canopy share the same 20-30 cm target.
float pitch_mown_height(vec2 world_xz, float meadow_height, float random_height) {
    vec2 along = pitch_frame.zw;
    vec2 rel = world_xz - pitch_frame.xy;
    vec2 p = vec2(dot(rel, along), dot(rel, vec2(-along.y, along.x)));
    bool inside = dot(along, along) > 0.5 && all(lessThanEqual(abs(p), pitch_size.xy));
    return inside ? mix(0.20, 0.30, random_height) : meadow_height;
}

// The real pitch's markings (m): the goal's mouth, the goal area and the penalty
// area (out from the goal line, and out from each post), the penalty spot, the
// circles' radius (the centre circle and the arc round the penalty spot) and the
// corner arcs'. The goal area is the game's: as deep as the real one, but its
// side lines PITCH_GOAL_AREA_HALF out, where the goals' posts stand
// (scripts/GoalLayout.cs keeps it; a test checks they match).
const float PITCH_GOAL_HALF = 3.66;
const float PITCH_GOAL_AREA = 5.5;
const float PITCH_GOAL_AREA_HALF = 7.368;
const float PITCH_PENALTY_AREA = 16.5;
const float PITCH_PENALTY_SPOT = 11.0;
const float PITCH_CIRCLE = 9.15;
const float PITCH_CORNER = 1.0;
const float PITCH_SPOT = 0.15;

// How far p (centre-relative, along the long axis and across) lies from the
// outline of the box centred on c with half sizes h.
float pitch_box(vec2 p, vec2 c, vec2 h) {
	vec2 d = abs(p - c) - h;
	return abs(length(max(d, 0.0)) + min(max(d.x, d.y), 0.0));
}

// How far (m) world_xz lies from the nearest marking's middle line; a large
// distance without a field.
float pitch_distance(vec2 world_xz) {
	vec2 along = pitch_frame.zw;
	if (dot(along, along) < 0.5) {
		return 1e6;
	}
	vec2 rel = world_xz - pitch_frame.xy;
	vec2 p = vec2(dot(rel, along), dot(rel, vec2(-along.y, along.x)));
	vec2 half_size = pitch_size.xy;
	// The touch and goal lines, the halfway line, the centre circle and spot.
	float d = pitch_box(p, vec2(0.0), half_size);
	d = min(d, max(abs(p.x), abs(p.y) - half_size.y));
	d = min(d, abs(length(p) - PITCH_CIRCLE));
	d = min(d, length(p) - PITCH_SPOT);
	// Each end alike: the goal area, the penalty area, the spot, the arc outside the area.
	vec2 q = vec2(abs(p.x), p.y);
	float line = half_size.x;
	d = min(d, pitch_box(q, vec2(line - 0.5 * PITCH_GOAL_AREA, 0.0), vec2(0.5 * PITCH_GOAL_AREA, PITCH_GOAL_AREA_HALF)));
	d = min(d, pitch_box(q, vec2(line - 0.5 * PITCH_PENALTY_AREA, 0.0), vec2(0.5 * PITCH_PENALTY_AREA, PITCH_GOAL_HALF + PITCH_PENALTY_AREA)));
	vec2 spot = vec2(line - PITCH_PENALTY_SPOT, 0.0);
	d = min(d, length(q - spot) - PITCH_SPOT);
	if (q.x < line - PITCH_PENALTY_AREA) {
		d = min(d, abs(length(q - spot) - PITCH_CIRCLE));
	}
	// The corner arcs, inside the field.
	vec2 corner = abs(p);
	if (corner.x <= half_size.x && corner.y <= half_size.y) {
		d = min(d, abs(length(corner - half_size) - PITCH_CORNER));
	}
	return d;
}

// How much world_xz is on a marking (0..1), its edge softened over `soft` m
// (0: a hard edge).
float pitch_marking(vec2 world_xz, float soft) {
	float edge = 0.5 * pitch_size.z;
	float d = pitch_distance(world_xz);
	return soft > 0.0 ? 1.0 - smoothstep(edge - soft, edge + soft, d) : step(d, edge);
}

#endif
