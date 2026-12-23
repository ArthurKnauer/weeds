#[compute]
#version 450

// Meadow patch (bounced light), our own code after an idea of Tailfin's and Cloud Lab's (docs/licences.md): the sunlight
// the clouds around a point scatter towards it, from the light grid (SunshineClouds3Raymarch.glsl, LIGHT_CACHE_BAKE).
// One bounce between neighbours, gathered at two distances in metres; an approximation, not a simulation.
layout(local_size_x = 4, local_size_y = 4, local_size_z = 4) in;

// Texture x, y, z = world x, z, y. r = optical depth towards the sun past the first step, g = extinction (1/m).
layout(set = 0, binding = 0) uniform sampler3D light_grid;
// The light arriving, as a share of the sun's: 1 = from fully lit cloud all around.
layout(r16f, set = 0, binding = 1) uniform restrict writeonly image3D bounced_light_image;

layout(push_constant, std430) uniform GatherConstants {
	vec4 span; // 0, xyz = the grid's extent (m), w = the view's first light step (m), which the light grid leaves out
	vec4 radii; // 16, x, y = how far away the light is gathered (m), z, w unused
} gather;

// How fast light that has been scattered many times fades with depth: as 1 / (1 + 0.75 (1 - g) tau), the two-stream
// result for a thick layer that absorbs nothing, with the droplets' g = 0.85. Far slower than exp(-tau).
const float DIFFUSION = 0.75 * (1.0 - 0.85);
// A cloud this thick (m) at a neighbour's extinction scatters its light towards here.
const float SOURCE_THICKNESS = 300.0;

float diffuse(float tau) {
	return 1.0 / (1.0 + DIFFUSION * tau);
}

// The light the cloud at offset (m, world axes) sends to uvw, whose own extinction is density.
float light_from(vec3 uvw, vec3 offset, float density) {
	vec3 there = uvw + offset.xzy / gather.span.xzy;
	if (there.z < 0.0 || there.z > 1.0) {
		return 0.0; // Over or under the layers: clear air.
	}
	vec2 cloud = textureLod(light_grid, there, 0.0).rg;
	float lit = diffuse(cloud.r + cloud.g * gather.span.w);
	float between = diffuse(0.5 * (density + cloud.g) * length(offset));
	return (1.0 - exp(-cloud.g * SOURCE_THICKNESS)) * lit * between;
}

void main() {
	ivec3 id = ivec3(gl_GlobalInvocationID);
	ivec3 size = imageSize(bounced_light_image);
	if (any(greaterThanEqual(id, size))) {
		return;
	}
	vec3 uvw = (vec3(id) + 0.5) / vec3(size);
	float density = textureLod(light_grid, uvw, 0.0).g;
	// The near ones along the axes, the far ones along the cube's diagonals.
	float near = 0.0;
	float far = 0.0;
	for (int i = 0; i < 6; i++) {
		vec3 axis = vec3(0.0);
		axis[i >> 1] = (i & 1) == 0 ? 1.0 : -1.0;
		near += light_from(uvw, axis * gather.radii.x, density);
	}
	for (int i = 0; i < 8; i++) {
		vec3 diagonal = vec3((i & 1) == 0 ? 1.0 : -1.0, (i & 2) == 0 ? 1.0 : -1.0, (i & 4) == 0 ? 1.0 : -1.0) * 0.57735;
		far += light_from(uvw, diagonal * gather.radii.y, density);
	}
	imageStore(bounced_light_image, id, vec4(0.5 * (near / 6.0 + far / 8.0)));
}
