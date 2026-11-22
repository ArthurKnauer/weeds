// The tuning panel demo's ball: uniforms of every kind the panel shows, in two groups.
shader_type spatial;

group_uniforms surface;
uniform vec3 albedo : source_color = vec3(0.85, 0.45, 0.2);
uniform vec3 stripe_color : source_color = vec3(0.15, 0.2, 0.5);
uniform float roughness : hint_range(0.0, 1.0, 0.01) = 0.45;
uniform float metallic : hint_range(0.0, 1.0, 0.01) = 0.0;

group_uniforms pattern;
uniform int pattern : hint_enum("Plain", "Stripes", "Checker") = 1;
uniform int stripes : hint_range(1, 32) = 8;
uniform bool rim_light = true;
uniform float rim_strength : hint_range(0.0, 2.0, 0.01) = 0.6;
group_uniforms;

void fragment() {
	vec2 cells = UV * vec2(float(stripes) * 2.0, float(stripes));
	float band = 0.0;
	if (pattern == 1) {
		band = step(0.5, fract(cells.y));
	} else if (pattern == 2) {
		band = mod(floor(cells.x) + floor(cells.y), 2.0);
	}
	ALBEDO = mix(albedo, stripe_color, band);
	ROUGHNESS = roughness;
	METALLIC = metallic;
	RIM = rim_light ? rim_strength : 0.0;
	RIM_TINT = 0.5;
}
