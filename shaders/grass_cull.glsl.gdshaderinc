// GLSL compute, not a Godot shader (the .gdshaderinc extension only keeps
// Godot from importing it): GrassGpuField.cs assembles it with GdShaderGlsl,
// which inlines the includes below and declares their Godot uniforms (set 0),
// and compiles it once per pass (PASS 1, 2, 3).
//
// GrassGpuField also defines CLASSES (two per segment tier), TIERS and
// TIER_HEIGHT_RANGE, and replaces the grass_classes pragma below with each class's
// buffers and the functions write_blade and set_instance_count.
//
// It culls and builds the GPU-driven grass field each frame, once per blade
// instead of once per vertex (grass.gdshader draws the result).
// The blades each chunk's LOD submits are cut into batches of GROUP, one
// workgroup each (a workgroup per chunk made the near, full chunks long
// serial chains: docs/perf/2026-10-16-gpu-driven-blades):
// 1. count: each blade is classified (thinned out, out of view, or one of
//    the draw classes) and each batch counts its classes.
// 2. offsets: one workgroup turns the counts into each batch's first index
//    per class and writes the totals into the indirect draw commands.
// 3. write: each batch packs its survivors to its first lanes, which work
//    them out (grass_blade) and write them at their indices, in blade order:
//    the result is the same every frame and keeps the chunks' near-to-far order.
// Classes: 2 × tier for blades of that segment tier that cast shadows, + 1
// for those that don't (GrassGpuField.ClassTier, ClassCasts); tier 0 is the nearest.

// This frame (GrassGpuField.FrameStride).
layout(set = 1, binding = 12, std140) uniform Frame {
	// The camera's frustum planes in scene space, normals pointing in: xyz . p + w >= 0 inside.
	vec4 frustum[6];
	// xyz: unit direction toward the sun; w: 1 while the grass casts shadows.
	vec4 sun;
	vec4 tiers;          // x: blade height the tier ends hold for (SegmentTiers.HeightReference), 0: by distance only
	float frame_time;    // the renderer's TIME this frame
	uint batch_count;
	float max_plant_height;
	float max_reach;     // farthest any point of the tallest plant gets from its root (GrassField.CullSphere); the test takes each blade's own (grass_blade_reach)
	float max_shadow_length;
	float debug_tint;    // 1: blades take their class's colour (class_tint), frozen culling
	float debug_radii;   // 1: blades are drawn as lines as tall as their culling radius (radius view, Ctrl+H)
	vec4 eye;            // xyz: the camera in scene space
	vec4 frozen_centre;  // w 1: distances are measured from xyz instead of player_position
	// Occlusion culling: last frame's view-projection, moved into this frame's scene space
	// (origin shifts), as HzbEffect rendered the depth pyramid with it.
	mat4 hzb_view_projection;
	vec4 hzb;            // x: 1 once a pyramid exists, y: its levels, zw: size of level 0
	mat4 hzb_view;       // its view matrix alone, moved the same way
	vec4 hzb_projection; // x, y: its projection's [0][0] and [1][1] (symmetric, y flip included); z: 1 culls, 0 only counts
	uvec4 capacity[4];   // instances each class's buffer holds (GrassGpuField.MaxClasses)
	vec4 tier_end[2];    // where each segment tier ends (m), in tier order; huge past the last
};

uint class_capacity(uint cls) {
	return capacity[cls >> 2u][cls & 3u];
}

// The includes' TIME: the renderer's, so the compute and the spatial shaders agree.
#define TIME frame_time

// GROUP: blades per batch and workgroup, defined by GrassGpuField.BatchSize.
layout(local_size_x = GROUP) in;

// A chunk of the field (GrassGpuField.ChunkStride): its layout points turned
// and moved as its MultiMeshInstance3D would place them.
struct Chunk {
	vec4 basis;   // xz part of the chunk's Basis: row 0 x, row 0 z, row 2 x, row 2 z
	vec4 origin;  // scene position of the chunk centre (xyz); w 1 while its blades may cast shadows
	ivec4 cell;   // world cell (xy), blades its LOD submits (z), first entry in classes (w)
};

layout(set = 1, binding = 0, std430) restrict readonly buffer Chunks { Chunk chunks[]; };
// The shared low-discrepancy layout (GrassInstances): local x, local z, rank, seed index.
layout(set = 1, binding = 1, std430) restrict readonly buffer Points { vec4 points[]; };
// Per batch, CLASSES each: blades per class (pass 1), then the batch's first index per class (pass 2).
layout(set = 1, binding = 2, std430) restrict buffer Counts { uint counts[]; };
// Per submitted blade: 0 dropped, else 1 + its class, + HIDDEN_FLAG when a
// probe found it hidden (behind the terrain or the depth pyramid) (pass 1 writes, pass 3 reads).
layout(set = 1, binding = 3, std430) restrict buffer Classes { uint classes[]; };
// Each class's MultiMesh buffer (5 vec4 per blade, grass_blade_pack) and indirect
// draw command (index count, instance count, first index, vertex offset, first instance).
#pragma grass_classes
// Per batch: its chunk's index and its first blade there.
layout(set = 1, binding = 13, std430) restrict readonly buffer Batches { uvec2 batches[]; };
// Zeroed before each frame's passes: blades in view that the terrain hides
// (measurement only: OCCLUSION_PROBE, `--occlusion-probe`) and that last frame's
// depth pyramid hides (occlusion culling, or `--hzb-probe` counting only).
// The scythe's cuts (GrassCutMap.cs): one key per world cell of CUT_CELL metres, slot
// (x mod CUT_SIZE, z mod CUT_SIZE); a cell is cut when its slot holds its own key.
layout(set = 1, binding = 4, std430) restrict readonly buffer Cuts { uint cuts[]; };

layout(set = 1, binding = 14, std430) restrict buffer Probe { uint behind_terrain_count; uint behind_hzb_count; };
// Last frame's farthest-depth pyramid (HzbEffect); a 1 × 1 stand-in without it.
layout(set = 1, binding = 15) uniform sampler2D hzb_pyramid;


// Whether a sphere touches the frustum.
bool in_frustum(vec3 centre, float radius) {
	for (int i = 0; i < 6; i++) {
		if (dot(frustum[i].xyz, centre) + frustum[i].w < -radius) {
			return false;
		}
	}
	return true;
}

#if PASS != 2
// The Godot uniforms of the includes (set 0). Pass 2 needs none of them, and
// a set a shader does not use cannot be bound.
#pragma godot_uniforms
#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"
#include "res://shaders/grass_blade.gdshaderinc"

// Blade i of a chunk: its root (after the scatter), seed, rank and distance.
void blade_at(Chunk c, uint i, out vec3 origin, out ivec2 seed, out float rank, out float dist) {
	vec4 p = points[i];
	origin = vec3(c.basis.x * p.x + c.basis.y * p.y + c.origin.x, c.origin.y, c.basis.z * p.x + c.basis.w * p.y + c.origin.z);
	seed = grass_seed(c.cell.xy, int(p.w));
	rank = p.z;
	origin.xz += grass_scatter(seed, rank);
	vec3 centre = frozen_centre.w > 0.5 ? frozen_centre.xyz : player_position;
	dist = length(origin.xz - centre.xz);
}

// Whether the scythe cut the cell the root at scene_xz stands in (GrassCutMap.Key, .Slot).
bool grass_cut(vec2 scene_xz) {
	ivec2 cell = ivec2(floor((scene_xz + world_origin) / CUT_CELL));
	uint mask = uint(CUT_SIZE) - 1u;
	uint slot = (uint(cell.y) & mask) * uint(CUT_SIZE) + (uint(cell.x) & mask);
	uint key = 0x80000000u | ((uint(cell.x >> CUT_SHIFT) & 0x7FFFu) << 16) | (uint(cell.y >> CUT_SHIFT) & 0xFFFFu);
	return cuts[slot] == key;
}

// Marks a blade a probe found hidden, drawn only for the tint; above 1 + any class.
#define HIDDEN_FLAG 256u
#endif

#if PASS == 1
shared uint group_counts[CLASSES];

#ifdef OCCLUSION_PROBE
shared uint group_behind_terrain;

// Whether the terrain hides from the eye the top of the tallest plant that could
// stand at origin: a march along the line of sight, 1 m steps, over the terrain mesh's
// heights. Brute force, to measure what an exact terrain occlusion test would cull.
bool behind_terrain(vec3 origin, float ground) {
	vec3 top = vec3(origin.x, ground + max_plant_height + 0.1, origin.z);
	vec3 to_eye = eye.xyz - top;
	int steps = int(clamp(ceil(length(to_eye.xz)), 1.0, 512.0));
	for (int s = 1; s < steps; s++) {
		vec3 p = top + to_eye * (float(s) / float(steps));
		vec2 rel = (p.xz - world_data_origin) / world_data_step;
		vec2 cell = floor(rel);
		float h = world_data_covers(cell) ? world_data_terrain_height(ivec2(cell), rel - cell) : world_height(p.xz + world_origin);
		if (h > p.y) {
			return true;
		}
	}
	return false;
}
#endif

// Blades last frame's depth pyramid hid in this batch (occlusion culling, or --hzb-probe).
shared uint group_behind_hzb;

// Texels per axis behind_hzb reads at most (HZB_TAPS² fetches).
#define HZB_TAPS 4

// Whether last frame's depth pyramid hides a sphere: its rectangle on last
// frame's screen (the sphere's exact outline), the finest pyramid level
// where that covers at most HZB_TAPS x HZB_TAPS texels, and the farthest depth of
// those against the sphere's nearest point (reverse Z: larger is nearer). Anything reaching behind
// last frame's camera or off its screen counts as seen.
bool behind_hzb(vec3 centre, float radius) {
	if (hzb.x < 0.5) {
		return false;
	}
	// w grows with distance along last frame's view axis (a rigid view: unit gradient).
	vec3 away = normalize(vec3(hzb_view_projection[0][3], hzb_view_projection[1][3], hzb_view_projection[2][3]));
	vec4 nearest_clip = hzb_view_projection * vec4(centre - away * radius, 1.0);
	if (nearest_clip.w <= 0.05) {
		return false;
	}
	float nearest = nearest_clip.z / nearest_clip.w;
	// The sphere's exact outline on screen, per axis from the tangents through the eye
	// (Mara & McGuire 2013, "2D Polyhedral Bounds of a Clipped, Perspective-Projected
	// 3D Sphere"; as in niagara). View space with depth d = -z in front.
	vec3 v = (hzb_view * vec4(centre, 1.0)).xyz;
	vec3 c = vec3(v.xy, -v.z);
	if (c.z < radius + 0.05) {
		return false;
	}
	vec2 cx = vec2(c.x, c.z);
	vec2 tx = vec2(sqrt(dot(cx, cx) - radius * radius), radius);
	vec2 x0 = mat2(tx.x, tx.y, -tx.y, tx.x) * cx;
	vec2 x1 = mat2(tx.x, -tx.y, tx.y, tx.x) * cx;
	vec2 cy = vec2(c.y, c.z);
	vec2 ty = vec2(sqrt(dot(cy, cy) - radius * radius), radius);
	vec2 y0 = mat2(ty.x, ty.y, -ty.y, ty.x) * cy;
	vec2 y1 = mat2(ty.x, -ty.y, ty.y, ty.x) * cy;
	vec2 ndc0 = vec2(x0.x / x0.y * hzb_projection.x, y0.x / y0.y * hzb_projection.y);
	vec2 ndc1 = vec2(x1.x / x1.y * hzb_projection.x, y1.x / y1.y * hzb_projection.y);
	vec2 uv_lo = min(ndc0, ndc1) * 0.5 + 0.5;
	vec2 uv_hi = max(ndc0, ndc1) * 0.5 + 0.5;
	if (any(lessThan(uv_lo, vec2(0.0))) || any(greaterThan(uv_hi, vec2(1.0)))) {
		return false;
	}
	// The finest level where the rectangle covers at most HZB_TAPS x HZB_TAPS texels:
	// the coarsest one where it fits 2 x 2 tests up to twice its width and height,
	// which for a near blade reaches past an occluder's edge.
	vec2 texels = (uv_hi - uv_lo) * hzb.zw;
	int levels = int(hzb.y);
	int level = max(int(ceil(log2(max(max(texels.x, texels.y), 1.0)))) - 2, 0);
	ivec2 a, b;
	for (;; level++) {
		if (level >= levels) {
			return false;
		}
		// Texel q of a level covers level-0 texels q << level to ((q + 1) << level) - 1
		// (hzb_reduce.glsl).
		ivec2 size = textureSize(hzb_pyramid, level);
		a = clamp(ivec2(uv_lo * hzb.zw) >> level, ivec2(0), size - 1);
		b = clamp(ivec2(uv_hi * hzb.zw) >> level, ivec2(0), size - 1);
		if (all(lessThan(b - a, ivec2(HZB_TAPS)))) {
			break;
		}
	}
	float farthest = 1.0;
	for (int y = a.y; y <= b.y; y++) {
		for (int x = a.x; x <= b.x; x++) {
			farthest = min(farthest, texelFetch(hzb_pyramid, ivec2(x, y), level).r);
		}
	}
	return nearest < farthest;
}

// The segment tier of a blade at this distance and drawn height (SegmentTiers.TierOf).
uint tier_of(float dist, float height) {
	float metric = dist;
	if (tiers.x > 0.0) {
		metric /= clamp(height / tiers.x, 1.0 / TIER_HEIGHT_RANGE, TIER_HEIGHT_RANGE);
	}
	uint tier = 0u;
	while (tier + 1u < TIERS && metric >= tier_end[tier >> 2u][tier & 3u]) {
		tier++;
	}
	return tier;
}

// 0 dropped, else 1 + the blade's class.
uint classify(Chunk c, uint i) {
	vec3 origin;
	ivec2 seed;
	float rank, dist;
	blade_at(c, i, origin, seed, rank, dist);
	float dither_keep;
	float keep = grass_blade_lod(rank, dist, dither_keep);
	if (keep <= 0.0) {
		return 0u;
	}
	bool casts = sun.w > 0.5 && c.origin.w > 0.5 && grass_casts_shadow(seed, dist) > 0.0;
	// Bounds of the whole plant, any bend: a sphere on the root as large as the plant
	// (the bend keeps the stem's length), from its own height (grass_blade_reach).
	// GrassField.CullSphere shows it (the bound view, Ctrl+H).
	WorldSample world = world_sample(origin.xz);
	float ground = world.height;
	vec3 centre = vec3(origin.x, ground, origin.z);
	float grown = grass_blade_grown(origin.xz, world, seed);
	float radius = grass_blade_reach_of(grown, seed, keep, dist);
	bool seen = in_frustum(centre, radius);
	if (!seen && casts) {
		// Its shadow falls away from the sun, as far as the sun's height allows:
		// a sphere around the plant and its shadow on flat ground.
		float shadow = min(max_plant_height / max(sun.y, 0.05), max_shadow_length);
		seen = in_frustum(centre - sun.xyz * (shadow * 0.5), radius + shadow * 0.5);
	}
	if (!seen) {
		return 0u;
	}
	// The probes leave shadow casters alone: a hidden caster's shadow can still fall into view.
	bool hidden = false;
#ifdef OCCLUSION_PROBE
	if (!casts && behind_terrain(origin, ground)) {
		hidden = true;
		atomicAdd(group_behind_terrain, 1u);
#ifdef OCCLUSION_PROBE_CULL
		return 0u;
#endif
	}
#endif
	// Occlusion culling (O, GrassGpuField.Occlusion): hzb.x is 1 while it is on and
	// a pyramid exists. It culls, except counting only (--hzb-probe) and in the
	// frozen view, which tints hidden blades instead.
	if (!casts && hzb.x > 0.5 && behind_hzb(centre, radius)) {
		hidden = true;
		atomicAdd(group_behind_hzb, 1u);
		if (hzb_projection.z > 0.5 && debug_tint < 0.5) {
			return 0u;
		}
	}
	uint cls = 1u + tier_of(dist, grown * keep) * 2u + (casts ? 0u : 1u);
	if (hidden && debug_tint > 0.5) {
		cls |= HIDDEN_FLAG;
	}
	return cls;
}

void main() {
	uint batch = gl_WorkGroupID.x;
	uint lane = gl_LocalInvocationID.x;
	if (lane < CLASSES) {
		group_counts[lane] = 0u;
	}
#ifdef OCCLUSION_PROBE
	if (lane == 0u) {
		group_behind_terrain = 0u;
	}
#endif
	if (lane == 0u) {
		group_behind_hzb = 0u;
	}
	barrier();
	Chunk c = chunks[batches[batch].x];
	uint i = batches[batch].y + lane;
	if (i < uint(c.cell.z)) {
		uint cls = classify(c, i);
		classes[uint(c.cell.w) + i] = cls;
		if (cls > 0u) {
			atomicAdd(group_counts[(cls & ~HIDDEN_FLAG) - 1u], 1u);
		}
	}
	barrier();
	if (lane < CLASSES) {
		counts[batch * CLASSES + lane] = group_counts[lane];
	}
	if (lane == 0u) {
#ifdef OCCLUSION_PROBE
		atomicAdd(behind_terrain_count, group_behind_terrain);
#endif
		atomicAdd(behind_hzb_count, group_behind_hzb);
	}
}
#endif

#if PASS == 2
// Per lane, CLASSES sums.
shared uint sums[GROUP * CLASSES];

void main() {
	uint lane = gl_LocalInvocationID.x;
	uint per = (batch_count + GROUP - 1u) / GROUP;
	uint begin = min(lane * per, batch_count);
	uint end = min(begin + per, batch_count);
	uint own[CLASSES];
	for (uint k = 0u; k < CLASSES; k++) {
		own[k] = 0u;
	}
	for (uint i = begin; i < end; i++) {
		for (uint k = 0u; k < CLASSES; k++) {
			own[k] += counts[i * CLASSES + k];
		}
	}
	for (uint k = 0u; k < CLASSES; k++) {
		sums[lane * CLASSES + k] = own[k];
	}
	barrier();
	// Inclusive scan over the lanes (Hillis-Steele).
	for (uint offset = 1u; offset < GROUP; offset *= 2u) {
		uint add[CLASSES];
		for (uint k = 0u; k < CLASSES; k++) {
			add[k] = lane >= offset ? sums[(lane - offset) * CLASSES + k] : 0u;
		}
		barrier();
		for (uint k = 0u; k < CLASSES; k++) {
			sums[lane * CLASSES + k] += add[k];
		}
		barrier();
	}
	uint run[CLASSES];
	for (uint k = 0u; k < CLASSES; k++) {
		run[k] = lane > 0u ? sums[(lane - 1u) * CLASSES + k] : 0u;
	}
	for (uint i = begin; i < end; i++) {
		for (uint k = 0u; k < CLASSES; k++) {
			uint n = counts[i * CLASSES + k];
			counts[i * CLASSES + k] = run[k];
			run[k] += n;
		}
	}
	if (lane < CLASSES) {
		set_instance_count(lane, min(sums[(GROUP - 1u) * CLASSES + lane], class_capacity(lane)));
	}
}
#endif

#if PASS == 3
// Per lane, its blade's class as a one in that class's 16 bits (word k: classes
// 2k and 2k + 1), then the inclusive scan of those over the group.
#define WORDS ((CLASSES + 1u) / 2u)
shared uint scan[GROUP * WORDS];
// The batch's survivors in blade order: lane, class and index to write at.
shared uint survivor_lane[GROUP];
shared uint survivor_class[GROUP];
shared uint survivor_index[GROUP];
shared bool survivor_hidden[GROUP];

// Debug colours by segment tier (frozen culling), nearest first: cyan, blue, green,
// orange, purple, pink, grey, olive; shadow casters lean to yellow; hidden (a probe) red.
vec3 class_tint(uint cls, bool hidden) {
	if (hidden) {
		return vec3(0.9, 0.05, 0.03);
	}
	const vec3 tier_colors[8] = vec3[8](vec3(0.1, 0.75, 0.7), vec3(0.1, 0.25, 0.9), vec3(0.3, 0.8, 0.2), vec3(0.95, 0.55, 0.1),
		vec3(0.6, 0.2, 0.9), vec3(0.95, 0.4, 0.7), vec3(0.7, 0.7, 0.7), vec3(0.6, 0.6, 0.1));
	vec3 col = tier_colors[min(cls / 2u, 7u)];
	return (cls & 1u) == 0u ? mix(col, vec3(1.0, 0.85, 0.1), 0.6) : col;
}

// Lane flags or their scan (WORDS words from scan[at]): the part of class cls.
uint lane_part(uint at, uint cls) {
	uint word = scan[at + cls / 2u];
	return (cls & 1u) == 0u ? word & 0xFFFFu : word >> 16u;
}

// The sum over all classes.
uint all_parts(uint at) {
	uint sum = 0u;
	for (uint w = 0u; w < WORDS; w++) {
		sum += (scan[at + w] & 0xFFFFu) + (scan[at + w] >> 16u);
	}
	return sum;
}

void main() {
	uint batch = gl_WorkGroupID.x;
	uint lane = gl_LocalInvocationID.x;
	Chunk c = chunks[batches[batch].x];
	uint first = batches[batch].y;
	uint i = first + lane;
	uint stored = i < uint(c.cell.z) ? classes[uint(c.cell.w) + i] : 0u;
	bool hidden = (stored & HIDDEN_FLAG) != 0u;
	stored &= ~HIDDEN_FLAG;
	uint cls = stored - 1u;
	uint at = lane * WORDS;
	for (uint w = 0u; w < WORDS; w++) {
		scan[at + w] = stored > 0u && cls / 2u == w ? ((cls & 1u) == 0u ? 1u : 0x10000u) : 0u;
	}
	barrier();
	for (uint offset = 1u; offset < GROUP; offset *= 2u) {
		uint add[WORDS];
		for (uint w = 0u; w < WORDS; w++) {
			add[w] = lane >= offset ? scan[(lane - offset) * WORDS + w] : 0u;
		}
		barrier();
		for (uint w = 0u; w < WORDS; w++) {
			scan[at + w] += add[w];
		}
		barrier();
	}
	// Survivors before this one: of any class (the sum of the class counts), and of its own.
	uint packed = 0u, own_before = 0u;
	if (stored > 0u) {
		packed = all_parts(at) - 1u;
		own_before = lane_part(at, cls) - 1u;
	}
	uint total = all_parts((GROUP - 1u) * WORDS);
	if (stored > 0u) {
		survivor_lane[packed] = lane;
		survivor_class[packed] = cls;
		survivor_index[packed] = counts[batch * CLASSES + cls] + own_before;
		survivor_hidden[packed] = hidden;
	}
	barrier();
	// Lane k works out the k-th survivor, so the heavy work fills whole waves.
	if (lane < total) {
		uint out_class = survivor_class[lane];
		uint index = survivor_index[lane];
		if (index < class_capacity(out_class)) {
			vec3 origin;
			ivec2 seed;
			float rank, dist, dither_keep;
			blade_at(c, first + survivor_lane[lane], origin, seed, rank, dist);
			float keep = grass_blade_lod(rank, dist, dither_keep);
			GrassBlade b = grass_blade(origin, seed, keep, dist, dither_keep);
			if (grass_cut(origin.xz)) {
				// Stubble, a little uneven; the canopy around it is cut too.
				b.height = min(b.height, CUT_STUBBLE * (0.75 + 0.5 * b.roll));
				b.canopy = CUT_STUBBLE;
				b.cut = true;
			}
			if (debug_radii > 0.5) {
				// The radius of the sphere pass 1 tested, for grass.gdshader to draw as a line:
				// in the height, a negative width marks it. Cyan short to magenta the largest.
				b.height = grass_blade_reach(origin.xz, world_sample(origin.xz), seed, keep, dist);
				b.width = -1.0;
				b.tip_color = mix(vec3(0.1, 0.8, 0.9), vec3(0.95, 0.15, 0.6), clamp(b.height / max(max_reach, 1e-3), 0.0, 1.0));
				b.root_color = b.tip_color;
			}
			if (debug_tint > 0.5) {
				b.tip_color = class_tint(out_class, survivor_hidden[lane]);
				b.root_color = b.tip_color * (debug_radii > 0.5 ? 1.0 : 0.35);
			}
			vec4 row0, row1, row2, color, custom;
			grass_blade_pack(b, row0, row1, row2, color, custom);
			write_blade(out_class, index, row0, row1, row2, color, custom);
		}
	}
}
#endif
