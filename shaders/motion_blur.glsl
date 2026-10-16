#[vertex]
#version 450

// One triangle covering the screen.
void main() {
	vec2 corner = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
	gl_Position = vec4(corner * 2.0 - 1.0, 0.0, 1.0);
}

#[fragment]
#version 450

// Camera motion blur (MotionBlurEffect.cs draws it after the transparent pass,
// so alpha-pass materials blur too: the grass with its near fade as MSAA
// coverage, and the flower cards). Each pixel's view position is rebuilt
// from the depth buffer and projected with last frame's camera; the colour
// is then averaged along that screen-space motion, centred on the pixel. The
// sky (no depth) is a direction at infinity, so only the camera's turn moves
// it. Materials that write no depth (the flower cards, the motes) move with
// what is behind them, which is close enough for a turning camera.
//
// It blurs everything by how the camera moves past it (turning, walking,
// flying), not things moving on their own: the motes, or grass swaying in
// the wind.
//
// A raster pass into the image, not a compute pass: with MSAA the resolved
// image Godot hands to compositor effects cannot be a storage image.

// The image before blurring, with mips (motion_blur_mips.glsl).
layout(set = 0, binding = 0) uniform sampler2D source;
layout(set = 0, binding = 1) uniform sampler2D depth_texture;

layout(set = 0, binding = 2, std140) uniform Params {
	mat4 inv_projection; // NDC (Vulkan, reverse Z) -> view
	mat4 reproject;      // view -> last frame's clip space
	vec4 size;           // xy: pixels, zw: 1 / pixels
	// x: exposure time / frame time (share of a frame's motion smeared),
	// y: longest blur in pixels, z: taps,
	// w: brightness above which taps weigh less (negative: no taming).
	// Weighting taps by 1 / (1 + brightness above the knee) keeps a tiny HDR
	// highlight from smearing into a streak bright enough for glow to bloom
	// (and flicker). Below the knee every tap counts fully: weighting all of
	// them biases the mean towards the darker ones, and a far field of bright
	// tips and dark gaps then dims while the camera turns.
	vec4 settings;
} params;

layout(location = 0) out vec4 frag_color;

void main() {
	ivec2 pixel = ivec2(gl_FragCoord.xy);
	vec2 uv = (vec2(pixel) + 0.5) * params.size.zw;
	float depth = texelFetch(depth_texture, pixel, 0).r;
	vec4 view = params.inv_projection * vec4(uv * 2.0 - 1.0, depth, 1.0);

	// A surface point, or for the sky (reverse Z: depth 0) the direction to it.
	vec4 before = depth <= 0.0
		? params.reproject * vec4(view.xyz, 0.0)
		: params.reproject * vec4(view.xyz / view.w, 1.0);
	vec2 motion = vec2(0.0);
	if (before.w > 1e-5) {
		motion = (uv - (before.xy / before.w * 0.5 + 0.5)) * params.settings.x;
	}
	float max_blur_pixels = params.settings.y;
	float length_px = length(motion * params.size.xy);
	if (length_px < 0.5) {
		discard; // the pixel stays as rendered
	}
	if (length_px > max_blur_pixels) {
		motion *= max_blur_pixels / length_px;
		length_px = max_blur_pixels;
	}

	// Centred taps, each from a mip level as wide as the gap between taps, so
	// small bright things smear into streaks rather than rows of dots; a
	// per-pixel offset turns leftover banding into fine noise.
	int taps = max(int(params.settings.z), 2);
	float knee = params.settings.w;
	float lod = log2(max(length_px / float(taps), 1.0));
	float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))) - 0.5;
	vec3 sum = vec3(0.0);
	float weights = 0.0;
	for (int i = 0; i < taps; i++) {
		float t = (float(i) + 0.5 + jitter) / float(taps) - 0.5;
		vec3 tap = textureLod(source, uv + motion * t, lod).rgb;
		float weight = knee >= 0.0 ? 1.0 / (1.0 + max(dot(tap, vec3(0.2126, 0.7152, 0.0722)) - knee, 0.0)) : 1.0;
		sum += tap * weight;
		weights += weight;
	}
	frag_color = vec4(sum / weights, texelFetch(source, pixel, 0).a);
}
