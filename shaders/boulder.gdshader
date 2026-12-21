// The boulders (Boulders.cs, BoulderMesh.Material): grey stone with a fine
// triplanar grain, mottled by the vertex colours. This is the shader Godot
// generates for the StandardMaterial3D they had (vertex colour as albedo,
// triplanar albedo and normal map, roughness 0.88), plus a light() that dims
// the sun under the clouds' shadow (cloud_shadow.gdshaderinc). The light()
// is Godot's own direct term (canopy_light without the canopy), so without
// clouds the stone looks as before.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// What canopy_light.gdshaderinc needs from grass_canopy.gdshaderinc (which
// needs the meadow noise and more): the boulders sit outside the canopy.
global uniform vec3 sun_direction;
global uniform float occlusion_depth;
#include "res://shaders/canopy_light.gdshaderinc"
#include "res://shaders/cloud_shadow.gdshaderinc"
#include "res://shaders/haze.gdshaderinc"

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D texture_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D texture_normal : hint_roughness_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float normal_scale : hint_range(-16.0, 16.0) = 1.0;
uniform float roughness : hint_range(0.0, 1.0) = 1.0;
uniform float specular : hint_range(0.0, 1.0) = 0.5;
uniform vec3 uv1_scale = vec3(1.0);

varying vec3 uv1_triplanar_pos;
varying vec3 uv1_power_normal;
// The sun the clouds let through at this pixel, for light().
varying float v_cloud_sun;

void vertex() {
	// StandardMaterial3D's triplanar tangents and weights (blend sharpness 1).
	vec3 normal = NORMAL;
	TANGENT = vec3(0.0, 0.0, -1.0) * abs(normal.x);
	TANGENT += vec3(1.0, 0.0, 0.0) * abs(normal.y);
	TANGENT += vec3(1.0, 0.0, 0.0) * abs(normal.z);
	TANGENT = normalize(TANGENT);
	BINORMAL = vec3(0.0, 1.0, 0.0) * abs(normal.x);
	BINORMAL += vec3(0.0, 0.0, -1.0) * abs(normal.y);
	BINORMAL += vec3(0.0, 1.0, 0.0) * abs(normal.z);
	BINORMAL = normalize(BINORMAL);
	uv1_power_normal = abs(NORMAL);
	uv1_triplanar_pos = VERTEX * uv1_scale;
	uv1_power_normal /= dot(uv1_power_normal, vec3(1.0));
	uv1_triplanar_pos *= vec3(1.0, -1.0, 1.0);
}

vec4 triplanar_texture(sampler2D p_sampler, vec3 p_weights, vec3 p_triplanar_pos) {
	vec4 samp = vec4(0.0);
	samp += texture(p_sampler, p_triplanar_pos.xy) * p_weights.z;
	samp += texture(p_sampler, p_triplanar_pos.xz) * p_weights.y;
	samp += texture(p_sampler, p_triplanar_pos.zy * vec2(-1.0, 1.0)) * p_weights.x;
	return samp;
}

void fragment() {
	vec4 albedo_tex = triplanar_texture(texture_albedo, uv1_power_normal, uv1_triplanar_pos);
	albedo_tex *= COLOR;
	ALBEDO = albedo.rgb * albedo_tex.rgb;
	METALLIC = 0.0;
	SPECULAR = specular;
	ROUGHNESS = roughness;
	NORMAL_MAP = triplanar_texture(texture_normal, uv1_power_normal, uv1_triplanar_pos).rgb;
	NORMAL_MAP_DEPTH = normal_scale;
	v_cloud_sun = cloud_sun((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
	FOG = scene_haze(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD.y);
}

void light() {
	float attenuation = ATTENUATION * (LIGHT_IS_DIRECTIONAL ? v_cloud_sun : 1.0);
	vec3 diffuse = DIFFUSE_LIGHT;
	vec3 spec = SPECULAR_LIGHT;
	canopy_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, LIGHT_IS_DIRECTIONAL, ROUGHNESS, ALBEDO,
			vec3(0.0), 0.0, 0.0, 0.16 * specular * specular, SPECULAR_AMOUNT, vec3(0.0), vec3(0.0), 0.0, diffuse, spec);
	DIFFUSE_LIGHT = diffuse;
	SPECULAR_LIGHT = spec;
}
