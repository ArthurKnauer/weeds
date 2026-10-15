// World data around the player, baked on the CPU by scripts/WorldData.cs:
// what every plant needs from the world functions, fetched instead of
// evaluated (the analytic height alone hashes 20 lattice points per vertex).
// Outside the baked square, or before the first bake, it falls back to the
// analytic functions, which it matches.
//
// Heights are the terrain mesh's own: its grid nodes (WorldNoise.Height at
// multiples of the grid step) interpolated over the mesh's triangles, so plant
// roots sit exactly on the rendered ground instead of the smooth surface the
// grid approximates. Requires world.gdshaderinc first.
#ifndef WORLD_DATA_GDSHADERINC
#define WORLD_DATA_GDSHADERINC

// R32F: terrain height at each grid node.
global uniform sampler2D world_data_heights;
// RGBA16F, one texel per metre: slope (dh/dx, dh/dz), world_dryness_noise, world_clump.
global uniform sampler2D world_data_field;
// Scene xz of height node and field texel (0, 0); it moves with the floating origin.
global uniform vec2 world_data_origin;
// Terrain grid step (whole metres) and height nodes per side; 0 nodes: nothing baked.
global uniform float world_data_step;
global uniform int world_data_nodes;

struct WorldSample {
	float height;
	vec2 slope;
	float dryness_noise;
	float clump;
};

// Height of the terrain mesh in the grid cell holding p (in node units from
// node c): each cell is split along the diagonal from (0, 1) to (1, 0), as
// Godot's PlaneMesh does (guarded by a test against Terrain's mesh).
float world_data_terrain_height(ivec2 c, vec2 f) {
	float h01 = texelFetch(world_data_heights, c + ivec2(0, 1), 0).r;
	float h10 = texelFetch(world_data_heights, c + ivec2(1, 0), 0).r;
	if (f.x + f.y <= 1.0) {
		float h00 = texelFetch(world_data_heights, c, 0).r;
		return h00 + f.x * (h10 - h00) + f.y * (h01 - h00);
	}
	float h11 = texelFetch(world_data_heights, c + ivec2(1, 1), 0).r;
	return h11 + (1.0 - f.x) * (h01 - h11) + (1.0 - f.y) * (h10 - h11);
}

bool world_data_covers(vec2 cell) {
	return world_data_nodes > 1 && all(greaterThanEqual(cell, vec2(0.0))) && all(lessThan(cell, vec2(float(world_data_nodes - 1))));
}

// Slope (dh/dx, dh/dz), dryness noise and clump at a scene position, without
// the height (one fetch).
vec4 world_field(vec2 scene_xz) {
	vec2 rel = scene_xz - world_data_origin;
	if (world_data_covers(floor(rel / world_data_step))) {
		return textureLod(world_data_field, (rel + 0.5) / vec2(textureSize(world_data_field, 0)), 0.0);
	}
	vec2 world_xz = scene_xz + world_origin;
	return vec4(world_height_d(world_xz).yz, world_dryness_noise(world_xz), world_clump(world_xz));
}

// Terrain height at a grid node (a scene position on the terrain grid, as the
// terrain's own vertices): inside the baked square the node's baked height,
// the same value, fetched instead of hashing 20 lattice points; analytic
// outside.
float world_node_height(vec2 scene_xz) {
	vec2 node = round((scene_xz - world_data_origin) / max(world_data_step, 1.0));
	if (world_data_nodes > 1 && all(greaterThanEqual(node, vec2(0.0))) && all(lessThanEqual(node, vec2(float(world_data_nodes - 1))))) {
		return texelFetch(world_data_heights, ivec2(node), 0).r;
	}
	return world_height(scene_xz + world_origin);
}

WorldSample world_sample(vec2 scene_xz) {
	WorldSample s;
	vec2 p = (scene_xz - world_data_origin) / world_data_step;
	vec2 cell = floor(p);
	vec4 field = world_field(scene_xz);
	s.slope = field.xy;
	s.dryness_noise = field.z;
	s.clump = field.w;
	if (world_data_covers(cell)) {
		s.height = world_data_terrain_height(ivec2(cell), p - cell);
	} else {
		s.height = world_height(scene_xz + world_origin);
	}
	return s;
}

#endif
