// Debug overlays for the in-world sun shafts (sky-todo 1b item 8, scripts/ShaftDebug.cs,
// docs/visual/2026-12-22-shaft-debug/notes.md). A full-screen quad, drawn only while a shaft view is on.
// view 1 slice: a vertical cross-section from the camera toward the sun's azimuth, x 0-30 km (left to
//   right), height 0-5 km above the camera's ground (bottom to top). Grey: the direct sun the aerial pass
//   would get at each point (white lit, black shadowed). Above the clouds' floor (lit for the aerial
//   pass) blue shows the map's opacity there instead (the clouds above, along the sun). Yellow: the sun
//   ray from the camera; red: the clouds' floor; grid every 1 km up, 5 km out.
// view 2 froxel slice: in froxel slice `slice`, the share of the in-scatter the clouds' shadows took
//   out, loss / (in-scatter + loss), × gain; magenta off the froxels.
// view 3 ray fraction: per pixel, the share of the view ray (to the scene, the clouds' floor or 32 km,
//   whichever first) in cloud shadow, marched here at 256 steps with the aerial pass's lookup, × gain.
// view 5 map: the clouds' shadow map (or the test map) top-down, 80 x 45 km around the camera (red),
//   white lit; yellow toward the sun's azimuth.
// view 4 sky loss: the light the sky subtracts (sky.gdshader) over the sky view's colour there, × gain
//   (10: white is 10 %); the ground dark blue.
shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

#include "res://shaders/sky_haze.gdshaderinc"
#include "res://shaders/atmosphere_maths.gdshaderinc"
global uniform sampler2D atmo_skyview : filter_linear, repeat_disable;
global uniform float atmo_view_radius_km;
#include "res://shaders/aerial.gdshaderinc"
#include "res://shaders/cloud_shadow.gdshaderinc"

uniform int view = 1;
uniform int slice = 8;
uniform float gain = 1.0;
uniform int shadow_test = 0; // 0 the clouds' map, 1 stripes, 2 hole, 3 full (as the aerial pass's aerial_test_opacity)
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

const float MAX_KM = 32.0;
const int SLICES = 32; // AtmosphereLutKernels.AerialSlices

void vertex() {
	POSITION = vec4(VERTEX.xy * 2.0, 1.0, 1.0);
}

// Mirrors atmosphere_luts' aerial_test_opacity (keep them alike).
float shaft_test_opacity(vec2 uv, vec3 cam) {
	float k = length(cloud_shadow_y.xyz); // 1 / extent (m)
	if (shadow_test == 3) {
		return 1.0;
	}
	if (shadow_test == 1) {
		return fract(uv.y / (2000.0 * k)) < 0.5 ? 1.0 : 0.0;
	}
	vec3 toward = normalize(vec3(atmo_sun_direction.x, 0.0, atmo_sun_direction.z) + vec3(1e-6, 0.0, 0.0));
	vec2 cuv = cloud_shadow_uv(cam + toward * 4000.0);
	return length(uv - cuv) < 1000.0 * k ? 0.0 : 1.0;
}

float map_opacity(vec3 p, vec3 cam) {
	vec2 uv = cloud_shadow_uv(p);
	return shadow_test > 0 ? shaft_test_opacity(uv, cam) : 1.0 - clamp(textureLod(cloud_shadow_map, uv, 0.0).r, 0.0, 1.0);
}

// atmosphere_luts' aerial_cloud_sun: lit off the map's one tile and above the clouds' floor.
float aerial_sun(vec3 p, float h_km, vec3 cam) {
	if (atmo_aerial_shadow_params.w <= 0.0 || h_km >= atmo_aerial_shadow_params.x) {
		return 1.0;
	}
	vec2 uv = cloud_shadow_uv(p);
	if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) {
		return 1.0;
	}
	return cloud_shadow_sun_from_opacity(map_opacity(p, cam));
}

float luma(vec3 c) {
	return dot(c, vec3(0.2126, 0.7152, 0.0722));
}

void fragment() {
	vec3 cam = CAMERA_POSITION_WORLD;
	float cam_h = atmo_view_radius_km - ATMO_BOTTOM_KM; // km above the planet's surface
	float depth = texture(depth_texture, SCREEN_UV).r;
	vec4 near = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, 1.0, 1.0);
	vec3 dir = normalize((INV_VIEW_MATRIX * vec4(near.xyz / near.w, 0.0)).xyz);
	vec4 vp = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	float scene_m = depth <= 1e-7 ? 1e9 : length(vp.xyz / vp.w);
	vec3 col = vec3(0.0);
	if (view == 1) {
		vec3 toward = normalize(vec3(atmo_sun_direction.x, 0.0, atmo_sun_direction.z) + vec3(1e-6, 0.0, 0.0));
		float x_km = SCREEN_UV.x * 30.0;
		float h_km = (1.0 - SCREEN_UV.y) * 5.0; // above the camera's ground (planet surface)
		vec3 p = cam + toward * (x_km * 1000.0) + vec3(0.0, (h_km - cam_h) * 1000.0, 0.0);
		float sun = aerial_sun(p, h_km, cam);
		col = vec3(sun);
		if (h_km >= atmo_aerial_shadow_params.x) {
			col = mix(vec3(0.15, 0.2, 0.3), vec3(0.4, 0.7, 1.0), map_opacity(p, cam));
		}
		float px_km = 30.0 / VIEWPORT_SIZE.x;
		float sun_h = cam_h + x_km * atmo_sun_direction.y / max(length(atmo_sun_direction.xz), 1e-4);
		if (abs(h_km - sun_h) < 1.5 * px_km * 5.0 / 30.0 * VIEWPORT_SIZE.x / VIEWPORT_SIZE.y) {
			col = vec3(1.0, 0.9, 0.1);
		}
		if (abs(h_km - atmo_aerial_shadow_params.x) < 0.01) {
			col = vec3(1.0, 0.1, 0.1);
		}
		if (abs(fract(h_km + 0.5) - 0.5) < 0.004 || abs(fract(x_km / 5.0 + 0.5) - 0.5) * 5.0 < px_km) {
			col = mix(col, vec3(1.0, 0.3, 0.3), 0.5);
		}
	} else if (view == 5) {
		// Top-down, 80 x 45 km around the camera (north up the screen = -z): the map's transmittance.
		vec3 q = cam + vec3((SCREEN_UV.x - 0.5) * 80000.0, 0.0, (SCREEN_UV.y - 0.5) * 45000.0);
		col = vec3(1.0 - map_opacity(q, cam));
		vec2 d = (SCREEN_UV - 0.5) * vec2(80.0, 45.0); // km
		vec2 sd = normalize(atmo_sun_direction.xz + vec2(1e-6, 0.0));
		if (abs(dot(d, vec2(-sd.y, sd.x))) < 0.06 && dot(d, sd) > 0.0) {
			col = vec3(1.0, 0.9, 0.1);
		}
		if (length(d) < 0.4) {
			col = vec3(1.0, 0.1, 0.1);
		}
	} else if (view == 2) {
		float f = (float(clamp(slice, 0, SLICES - 1)) + 0.5) / float(SLICES);
		vec3 uvw;
		if (aerial_froxel_uvw(dir * (MAX_KM * f * f * 1000.0), atmo_aerial_view_proj, atmo_aerial_params, uvw)) {
			uvw.z = f;
			float loss = luma(textureLod(atmo_aerial_shadow_loss, uvw, 0.0).rgb);
			float lit = luma(textureLod(atmo_aerial, uvw, 0.0).rgb) + loss;
			col = vec3(loss / max(lit, 1e-9) * gain);
		} else {
			col = vec3(1.0, 0.0, 1.0);
		}
	} else if (view == 3) {
		float end = min(scene_m, MAX_KM * 1000.0);
		float floor_m = (atmo_aerial_shadow_params.x - cam_h) * 1000.0;
		if (dir.y > 0.0) {
			end = min(end, floor_m / dir.y);
		}
		float shadowed = 0.0;
		const int N = 256;
		for (int i = 0; i < N; i++) {
			float t = (float(i) + 0.5) / float(N) * end;
			shadowed += 1.0 - aerial_sun(cam + dir * t, cam_h + dir.y * t * 0.001, cam);
		}
		col = vec3(shadowed / float(N) * gain);
	} else {
		if (scene_m < 1e8 || dir.y <= 0.0) {
			col = vec3(0.0, 0.0, 0.15);
		} else {
			float floor_m = (atmo_aerial_shadow_params.x - cam_h) * 1000.0;
			vec3 loss = vec3(0.0);
			if (floor_m > 0.0) {
				loss = aerial_shadow_loss(dir * min(floor_m / dir.y, MAX_KM * 1000.0 * 0.999));
			}
			vec3 sky = textureLod(atmo_skyview, atmo_skyview_uv_of(dir, atmo_sun_direction, atmo_view_radius_km), 0.0).rgb;
			col = vec3(luma(loss) / max(luma(sky), 1e-9) * gain);
		}
	}
	ALBEDO = col;
	ALPHA = 1.0;
}
