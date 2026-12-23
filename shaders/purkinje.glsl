#[compute]
#version 450

// The night's Purkinje shift, step 1 (PurkinjeEffect.cs; the maths mirror scripts/Purkinje.cs, Apply):
// the HDR image's colours fade toward the rods' scotopic blue as their absolute luminance falls
// through the mesopic range. Writes the shifted image beside the source; step 2 draws it back.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D source;
layout(rgba16f, set = 0, binding = 1) uniform restrict writeonly image2D target;

layout(push_constant, std430) uniform Params {
	vec4 blue;  // xyz Purkinje.NightBlue, w Purkinje.WhiteScotopicRatio
	vec4 range; // x cd/m² per unit (Purkinje.CdPerUnit), y log10 cd/m² fully scotopic below, z photopic above, w strength 0..1
} params;

void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(target);
	if (any(greaterThanEqual(texel, size))) {
		return;
	}
	vec4 c = texelFetch(source, texel, 0);
	vec3 rgb = max(c.rgb, vec3(0.0));
	float y = dot(rgb, vec3(0.2126, 0.7152, 0.0722));
	float t = clamp((log2(max(y * params.range.x, 1e-12)) * 0.30103 - params.range.y) / (params.range.z - params.range.y), 0.0, 1.0);
	float s = (1.0 - t * t * (3.0 - 2.0 * t)) * params.range.w;
	if (s > 0.0) {
		vec3 xyz = vec3(dot(rgb, vec3(0.4124, 0.3576, 0.1805)), y, dot(rgb, vec3(0.0193, 0.1192, 0.9505)));
		float v = xyz.x > 1e-9 ? max(xyz.y * (1.33 * (1.0 + (xyz.y + xyz.z) / xyz.x) - 1.68), 0.0) : 0.0;
		c.rgb = mix(c.rgb, params.blue.xyz * (v / params.blue.w), s);
	}
	imageStore(target, texel, c);
}
