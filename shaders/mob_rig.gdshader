// The rigged mobs (MobMesh.RigMaterial, MobRig.cs): the look of the other
// mobs' StandardMaterial3D (the atlas, matte), with each vertex turned by its
// instance's bones. The mesh's CUSTOM0 holds the vertex's two bones and the
// first one's share; the bones of every instance sit in one float texture,
// bone_row_mobs instances per row, MobRig.BoneCount bones of three texels
// each (the rows of a 3×4 transform, MobRig.Pack). One MultiMesh draw for
// all of a kind, no Skeleton3D per mob.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

const int BONE_COUNT = 6; // MobRig.BoneCount

uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_enable;
uniform float roughness = 0.85;
uniform sampler2D bones : filter_nearest, repeat_disable;
uniform int bone_row_mobs = 64;

// Bone b of the instance as a mat4 (Godot's column-major: the rows are texels).
mat4 bone_matrix(int id, int b) {
	ivec2 at = ivec2((id % bone_row_mobs) * BONE_COUNT * 3 + b * 3, id / bone_row_mobs);
	vec4 r0 = texelFetch(bones, at, 0);
	vec4 r1 = texelFetch(bones, at + ivec2(1, 0), 0);
	vec4 r2 = texelFetch(bones, at + ivec2(2, 0), 0);
	return mat4(vec4(r0.x, r1.x, r2.x, 0.0), vec4(r0.y, r1.y, r2.y, 0.0), vec4(r0.z, r1.z, r2.z, 0.0), vec4(r0.w, r1.w, r2.w, 1.0));
}

void vertex() {
	mat4 a = bone_matrix(INSTANCE_ID, int(CUSTOM0.x + 0.5));
	mat4 b = bone_matrix(INSTANCE_ID, int(CUSTOM0.y + 0.5));
	// Broken apart (INSTANCE_CUSTOM.x, MobRig.Shatter): each vertex goes with its main bone only, so
	// the pieces come apart whole instead of stretching across the joints.
	float share = INSTANCE_CUSTOM.x > 0.5 ? step(0.5, CUSTOM0.z) : CUSTOM0.z;
	mat4 skin = a * share + b * (1.0 - share);
	VERTEX = (skin * vec4(VERTEX, 1.0)).xyz;
	// Not the inverse transpose: off by a few degrees under the squash, unseen on these matte bones.
	NORMAL = normalize(mat3(skin) * NORMAL);
}

void fragment() {
	ALBEDO = texture(atlas, UV).rgb;
	ROUGHNESS = roughness;
}
