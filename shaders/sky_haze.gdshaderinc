// The sky's colours and the aerial-perspective haze, as pure functions: every
// value comes in as an argument, and the code is the subset Godot's shader
// language and GLSL share, so one copy serves both:
// - the scene shaders, through haze.gdshaderinc and sky_common.gdshaderinc
//   (which pass the global shader parameters), and the sky shader;
// - SunshineClouds3's cloud resolve (Compute/SunshineClouds3Resolve.glsl,
//   GLSL, Meadow patch), which includes this file directly and gets the same
//   values from VolumetricClouds3.cs, so a far cloud melts into the same haze
//   as the far ground.
// Keep it plain: no uniforms, no built-ins, no Godot-only syntax.
#ifndef SKY_HAZE_GDSHADERINC
#define SKY_HAZE_GDSHADERINC

// Horizon colour in direction dir: warm only in the sun's half of the sky.
vec3 sky_horizon_of(vec3 dir, vec3 sun_dir, vec3 horizon, vec3 sunset) {
	float sun_side = pow(max(dot(normalize(dir.xz + vec2(1e-4)), normalize(sun_dir.xz + vec2(1e-4))), 0.0), 2.0);
	return mix(horizon, sunset, sun_side * 0.85);
}

// Clear-sky gradient (no sun glow, clouds or ground) for a direction at or
// above the horizon, given that direction's horizon colour.
vec3 sky_gradient_of(vec3 dir, vec3 horizon, vec3 zenith, float falloff) {
	return mix(horizon, zenith, pow(clamp(dir.y, 0.0, 1.0), falloff));
}

// The sun glow's lobes around the sun (mu: cosine to it), times the sun's
// colour, sky_glow_warm and the sky's sun_glow.
const vec3 sky_glow_warm = vec3(1.0, 0.62, 0.32);
float sky_glow_lobes(float mu) {
	return 0.05 * pow(mu, 4.0) + 0.25 * pow(mu, 24.0) + 0.6 * pow(mu, 400.0);
}

// Optical depth of the haze from a point at height `height` (m above the
// haze base) along a ray rising by dir_y per metre, over `distance` m. The
// haze is densest at the base (density, 1/m) and thins with height by
// exp(-h / scale_height): integrated, density * exp(-height / H) *
// distance * (1 - exp(-x)) / x with x = distance * dir_y / H, whose limit
// is 1 for a level ray.
float haze_optical_depth(float dist, float height, float dir_y, float density, float scale_height) {
	float x = dist * dir_y / scale_height;
	float shape = abs(x) < 1e-3 ? 1.0 - 0.5 * x : (1.0 - exp(-x)) / x;
	return density * exp(-height / scale_height) * dist * shape;
}

// The haze between the camera and a point to_point (m) away from it, as
// Godot's FOG: rgb = the haze's colour, a = how much it hides the point.
// parameters: x = density at the base (1/m), y = scale height (m), z = the
// base's height (scene y), w = 1 on, 0 off. mist: the valley mist under
// height x, thickening by y per metre below it (Godot's height fog; y = 0
// off). The colour is the clear sky at that direction (the horizon's for
// rays at or below it) plus the sun glow (glow: the sun's colour times
// sky_glow_warm and sun_glow, zero when the moon lights the sky), so the
// far ground fades into exactly the sky behind it.
vec4 haze_of(vec3 to_point, float camera_height, vec4 parameters, vec2 mist,
		vec3 zenith, vec3 horizon, vec3 sunset, float falloff, vec3 sun_dir, vec3 glow) {
	float dist = length(to_point);
	if (parameters.w <= 0.0 || dist <= 0.0) {
		return vec4(0.0);
	}
	vec3 dir = to_point / dist;
	float amount = 1.0 - exp(-haze_optical_depth(dist, camera_height - parameters.z, dir.y, parameters.x, parameters.y));
	if (mist.y != 0.0) {
		amount = max(amount, 1.0 - exp(min(0.0, (camera_height + to_point.y - mist.x) * mist.y)));
	}
	vec3 color = sky_gradient_of(dir, sky_horizon_of(dir, sun_dir, horizon, sunset), zenith, falloff)
			+ glow * sky_glow_lobes(max(dot(dir, sun_dir), 0.0));
	return vec4(color, amount);
}

// The physical sky's aerial-perspective froxels (aerial.gdshaderinc, and the clouds' resolve):
// where a point to_point (m, world axes) from the camera falls in them, given the view-projection
// they were built with and params = (farthest slice km, 1 / margin, -, -). uvw is the texture
// coordinate (w clamped to the first slice's centre); false off the froxels (behind or beside the
// view, past the farthest slice).
bool aerial_froxel_uvw(vec3 to_point, mat4 view_proj, vec4 params, out vec3 uvw) {
	vec4 clip = view_proj * vec4(to_point, 0.0);
	float w = sqrt(length(to_point) * 0.001 / params.x);
	vec2 uv = clip.xy / max(abs(clip.w), 1e-9) * params.y * 0.5 + 0.5;
	uvw = vec3(uv, max(w, 0.5 / 32.0));
	return clip.w > 0.0 && w <= 1.0 && all(greaterThanEqual(uv, vec2(0.0))) && all(lessThanEqual(uv, vec2(1.0)));
}

// A froxel sample (rgb in-scatter, a mean transmittance) faded toward no air nearer than the first
// slice's centre; len_m the point's distance (m), max_km the farthest slice.
vec4 aerial_froxel_near_fade(vec4 s, float len_m, float max_km) {
	float w = sqrt(len_m * 0.001 / max_km);
	float fade = min(w * 64.0 * w * 64.0, 1.0);
	return vec4(s.rgb * fade, 1.0 - (1.0 - s.a) * fade);
}

// Per-channel transmittance from the froxels' mean one (they store one): the optical depth spread
// over the channels as the extinction at the camera (rgb, any scale) spreads, then rescaled so the
// channels' mean is t_mean again (Godot's FOG amount stays the same; only the tint moves).
vec3 aerial_channel_transmittance(float t_mean, vec3 extinction) {
	float tau = -log(max(t_mean, 1e-4));
	vec3 t = exp(-tau * extinction / max(dot(extinction, vec3(1.0 / 3.0)), 1e-9));
	return min(t * (t_mean / max(dot(t, vec3(1.0 / 3.0)), 1e-6)), vec3(1.0));
}

#endif
