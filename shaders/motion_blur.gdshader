// Camera motion blur as a full-screen post-process (MotionBlur.cs puts it on a
// quad in front of the camera). Each pixel's world position is rebuilt from
// the depth buffer and projected with last frame's camera; the colour is then
// averaged along that screen-space motion, centred on the pixel. The sky (no
// depth) is a direction at infinity, so only the camera's turn moves it.
//
// It blurs everything by how the camera moves past it (turning, walking,
// flying), not things moving on their own: the motes, or grass swaying in the
// wind. Works with MSAA, since it reads the resolved screen and depth.
shader_type spatial;
render_mode unshaded, fog_disabled, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;

// Set by MotionBlur.cs every frame.
uniform mat4 previous_view;      // last frame's world -> view transform
uniform float blur_scale = 1.0;  // exposure time / frame time: share of a frame's motion smeared
uniform float max_blur_pixels = 64.0;
uniform int samples = 12;
// Weights each tap by 1 / (1 + brightness above highlight_knee), so a tiny
// HDR highlight can't smear into a long streak bright enough for glow to bloom
// (and flicker). Below the knee every tap counts fully: weighting all of them
// biases the mean towards the darker ones, and a far field of bright tips and
// dark gaps then dims while the camera turns.
uniform bool tame_highlights = true;
uniform float highlight_knee = 1.2; // MotionBlur.cs: the glow HDR threshold

void vertex() {
	// Full-screen quad, whatever the camera does.
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

void fragment() {
	vec2 uv = SCREEN_UV;
	float depth = textureLod(depth_texture, uv, 0.0).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(uv * 2.0 - 1.0, depth, 1.0);

	// A surface point, or for the sky (reverse Z: depth 0) the direction to it.
	vec4 world;
	if (depth <= 0.0) {
		world = vec4(mat3(INV_VIEW_MATRIX) * view.xyz, 0.0);
	} else {
		world = INV_VIEW_MATRIX * vec4(view.xyz / view.w, 1.0);
	}

	vec4 before = PROJECTION_MATRIX * (previous_view * world);
	vec2 motion = vec2(0.0);
	if (before.w > 1e-5) {
		motion = (uv - (before.xy / before.w * 0.5 + 0.5)) * blur_scale;
	}
	float length_px = length(motion * VIEWPORT_SIZE);
	if (length_px > max_blur_pixels) {
		motion *= max_blur_pixels / length_px;
		length_px = max_blur_pixels;
	}

	vec3 color = textureLod(screen_texture, uv, 0.0).rgb;
	if (length_px >= 0.5) {
		// Centred taps, each from a mip level as wide as the gap between taps, so
		// small bright things smear into streaks rather than rows of dots; a
		// per-pixel offset turns leftover banding into fine noise.
		int taps = max(samples, 2);
		float lod = log2(max(length_px / float(taps), 1.0));
		float jitter = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715)))) - 0.5;
		vec3 sum = vec3(0.0);
		float weights = 0.0;
		for (int i = 0; i < taps; i++) {
			float t = (float(i) + 0.5 + jitter) / float(taps) - 0.5;
			vec3 tap = textureLod(screen_texture, uv + motion * t, lod).rgb;
			float weight = tame_highlights ? 1.0 / (1.0 + max(dot(tap, vec3(0.2126, 0.7152, 0.0722)) - highlight_knee, 0.0)) : 1.0;
			sum += tap * weight;
			weights += weight;
		}
		color = sum / weights;
	}
	ALBEDO = color;
}
