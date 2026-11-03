// A glowing eye's horizontal streak (EyeGlow.cs): a quad held level on the
// screen at the eye, a bright core and a thin streak to both sides, added to
// what is behind it. Pulled a little toward the camera, so the face around
// the eye doesn't cut it; the head still hides it when Death looks away.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec3 color : source_color = vec3(1.0, 0.9, 0.0);
uniform float intensity = 3.0;
uniform vec2 size = vec2(1.4, 0.07); // m: the streak's length and height
uniform float toward_camera = 0.08;  // m

void vertex() {
	vec3 centre = (MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	centre += normalize(-centre) * toward_camera;
	// The quad mesh is 1 x 1 m: its corners at ±0.5.
	VERTEX = centre + vec3(VERTEX.x * size.x, VERTEX.y * size.y, 0.0);
	POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.0);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float across = exp(-p.y * p.y * 9.0);
	float streak = across * pow(1.0 - abs(p.x), 4.0);
	// The core: round on screen (the quad is size.x / size.y times wider than tall).
	float core = exp(-(p.x * p.x * size.x * size.x / (size.y * size.y) + p.y * p.y) * 6.0);
	ALBEDO = color * intensity * (0.5 * streak + 2.0 * core);
}
