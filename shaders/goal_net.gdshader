// The goals' net (Goals.cs): a rigid see-through grid on a flat panel, white like the posts.
// UV runs 0..1 over the panel; `size` (m) turns it into metres so the mesh squares stay the
// same on every panel. Alpha scissor: a hole is not drawn, no sorting. The line width never
// drops below a pixel's footprint (fwidth), so the grid stays visible at distance instead of
// shimmering away.
shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec2 size = vec2(1.0);
uniform float cell = 0.3;
uniform float thickness = 0.025;
uniform vec3 albedo : source_color = vec3(0.95);

void fragment() {
	vec2 p = UV * size;
	vec2 dist = abs(fract(p / cell + 0.5) - 0.5) * cell; // m to the nearest line, per axis
	vec2 footprint = fwidth(p);
	vec2 half_width = max(vec2(0.5 * thickness), 0.5 * footprint);
	vec2 line = 1.0 - smoothstep(half_width - footprint * 0.5, half_width + footprint * 0.5, dist);
	ALBEDO = albedo;
	ROUGHNESS = 0.8;
	ALPHA = max(line.x, line.y);
	ALPHA_SCISSOR_THRESHOLD = 0.5;
}
