// Stylised golden-hour sky: gradient, Mie-like sun glow, sun disk, a thin
// procedural cloud layer and photographed clouds scattered to the horizon;
// at night stars and a full moon opposite the sun (NightSky.cs).
// Sun direction and colour come from the scene's DirectionalLight3D; once the
// sun has set that light is the moon's (SceneSettings.ApplySun).
shader_type sky;

#include "res://shaders/sky_common.gdshaderinc"
#include "res://shaders/six_way.gdshaderinc"

// Keep in sync with CloudField.MaxClouds (checked by a test).
#define MAX_CLOUDS 256

global uniform float sky_night; // 0 by day, 1 at night (NightSky.cs)
global uniform vec3 moon_direction; // opposite the sun

group_uniforms atmosphere;
uniform vec3 ground_color : source_color = vec3(0.32, 0.34, 0.26);
uniform float sun_glow = 1.0;

group_uniforms sun;
uniform float sun_angular_radius = 1.3; // degrees
uniform float sun_disk_intensity = 18.0;

group_uniforms night;
uniform float moon_angular_radius = 1.6; // degrees
uniform vec3 moon_color : source_color = vec3(0.92, 0.94, 1.0);
uniform float moon_disk_intensity = 2.5;
uniform float star_cells = 220.0;    // star grid cells across each face of a cube around the eye
uniform float star_density = 0.12;   // share of the cells that hold a star
uniform float star_brightness = 2.5; // the brightest stars; most are far fainter

group_uniforms clouds;
uniform bool noise_layer = true; // off while another cloud system is picked (Clouds.cs)
uniform sampler2D cloud_noise : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform float cloud_coverage : hint_range(0.0, 1.0) = 0.48;
uniform float cloud_softness : hint_range(0.01, 1.0) = 0.28;
uniform float cloud_scale = 0.32;
uniform vec2 cloud_velocity = vec2(0.0035, 0.0012);
uniform vec3 cloud_shadow_color : source_color = vec3(0.42, 0.44, 0.55);

// Photo clouds: cards placed by CloudField.cs. Each slice of the array holds
// R = opacity, G = opacity * brightness (see tools/build_clouds.py).
group_uniforms photo_clouds;
uniform sampler2DArray cloud_sprites : filter_linear_mipmap, repeat_disable;
uniform float cloud_layer_width = 1024.0; // texels per slice row
uniform vec3 photo_lit_tint : source_color = vec3(1.0, 0.93, 0.85);
uniform float photo_lit_strength = 0.62;
uniform float photo_ambient = 0.55;     // skylight in the shadowed parts
uniform float photo_shade_gamma = 1.4;  // contrast of the photographed shading
uniform float photo_backlight = 0.35;   // how much clouds near the sun darken
uniform float photo_silver = 1.8;       // thin edges glowing near the sun
uniform float horizon_dip = 0.0; // radians the true horizon lies below eye level
uniform int cloud_count = 0;
uniform vec4 cloud_dir[MAX_CLOUDS];  // xyz: unit direction to card centre, w: slice (< 0: the six-way card)
uniform vec4 cloud_size[MAX_CLOUDS]; // xy: half extents as tangents (x < 0 mirrors), z: fade, w: haze
uniform vec4 cloud_rect[MAX_CLOUDS]; // content rect in slice UV: x0, y0, x1, y1 (six-way: x = range to the centre, m)
uniform vec4 cloud_occluders[MAX_CLOUDS]; // six-way: x = start, y = count of the cards that may shade it in occluder_indices
// Indices (into the arrays above) of the cards that may shade each six-way card, four to a vec4
// (CardShadow.MaxOccluderIndices).
uniform vec4 occluder_indices[256];

// The relit tower: a six-way card (six_way.gdshaderinc), set up by CloudField.cs.
// Lightmaps are premultiplied radiance per unit sun irradiance / six_way_scale.
group_uniforms six_way_cloud;
uniform sampler2D six_way_pos : source_color, hint_default_transparent, filter_linear_mipmap, repeat_disable;
uniform sampler2D six_way_neg : source_color, hint_default_transparent, filter_linear_mipmap, repeat_disable;
uniform float six_way_scale = 1.0;
uniform float six_way_width = 512.0; // texels per row
uniform float six_way_sunlight = 1.0;
uniform float six_way_skylight = 0.5; // multiplies the skylight (1: as a Cycles sky-only render; CloudField sets it)
uniform bool six_way_directional_sky = true; // the baked sky-only render; off: a flat skylight x alpha
uniform float six_way_sky_scale = 1.0; // the pack's sky_scale (CloudField sets it)
uniform bool six_way_shadows = true; // towers shade each other (scripts/CardShadow.cs)
uniform float six_way_shadow_softness = 300.0; // shadow blur (m): the cards are flat, the clouds deep
uniform float six_way_shadow_scale = 1.0; // shadow size: each card's outline scaled about its centre (CardShadow.Occluder)
uniform float six_way_shadow_fade_in = 500.0; // m towards the sun from the occluder's plane over which its shadow builds up
// The flat skylight's best fit to a Cycles sky-only render of a baked tower
// (docs/six-way-cloud-cards.md, "Sky ambient").
const float SIX_WAY_FLAT_SKY = 0.58;

// The shading views of the clouds (ShadingView.SkyViews): a black sky, the
// clouds that are not relit dim brown.
#if defined(DEBUG_VIEW_CLOUD_LIGHT) || defined(DEBUG_VIEW_CLOUD_SHADOW_DEPTH)
#define CLOUD_VIEW
#endif

// The view "cloud shadow depth" takes the shadow's occluder from the loop
// below: an extra inout parameter, absent otherwise.
#ifdef DEBUG_VIEW_CLOUD_SHADOW_DEPTH
#define SHADOW_DEPTH_PARAM , inout vec4 shadow_depth
#define SHADOW_DEPTH_ARG , shadow_depth
#else
#define SHADOW_DEPTH_PARAM
#define SHADOW_DEPTH_ARG
#endif

// The share of sunlight reaching the point p (metres from the eye) on six-way
// card i past the cards that may shade it: each occluder's alpha where the
// sun ray passes it (turned towards the sun, six_way_shadow_scale times its
// size), blurred by six_way_shadow_softness. With SIX_WAY_ALL_OCCLUDERS
// (CloudField.TowerShadowCulling off) every other six-way card, not only the
// ones CardShadow.Occluders listed: the same shadows, if the lists miss none.
float six_way_sun_through(vec3 p, vec3 sun_dir, int i SHADOW_DEPTH_PARAM) {
	float through = 1.0;
#ifdef SIX_WAY_ALL_OCCLUDERS
	for (int j = 0; j < cloud_count; j++) {
		if (j == i || cloud_dir[j].w >= 0.0) {
			continue;
		}
#else
	int start = int(cloud_occluders[i].x);
	int end = start + int(cloud_occluders[i].y);
	for (int k = start; k < end; k++) {
		int j = int(occluder_indices[k / 4][k % 4]);
#endif
		float range = cloud_rect[j].x;
		vec2 half_size = cloud_size[j].xy * six_way_shadow_scale;
		vec3 hit = six_way_shadow_hit(p, sun_dir, cloud_dir[j].xyz, range, half_size);
		if (abs(hit.x) >= 1.0 || abs(hit.y) >= 1.0) {
			continue;
		}
		vec2 th = hit.xy * 0.5 + 0.5;
		float texel = 2.0 * abs(half_size.x) * range / six_way_width; // metres per texel
		float alpha = textureLod(six_way_pos, vec2(th.x, 1.0 - th.y), log2(max(six_way_shadow_softness / texel, 1.0))).a;
		// The bake cuts the cloud at the card's edges (a flat base, a clipped wisp): fade them out,
		// or a billboard turned towards the sun casts their straight lines.
		vec2 edge = smoothstep(vec2(1.0), vec2(0.8), abs(hit.xy));
		// The shadow builds up over six_way_shadow_fade_in towards the sun instead of starting
		// at once where the occluder's flat plane cuts through another tower (a straight line).
		// Short: a cloud is nearly opaque within a few hundred metres, so a tower a little
		// behind another is in its full shadow.
		float deep = smoothstep(0.0, max(six_way_shadow_fade_in, 1.0), hit.z);
#ifdef DEBUG_VIEW_CLOUD_SHADOW_DEPTH
		// The most opaque occluder, the nearest of equals: (distance towards the sun, opacity, depth ramp).
		float opacity = alpha * edge.x * edge.y * cloud_size[j].z;
		if (opacity > shadow_depth.y + 0.01 || (opacity > shadow_depth.y - 0.01 && hit.z < shadow_depth.x)) {
			shadow_depth = vec4(hit.z, opacity, deep, 0.0);
		}
#endif
		through *= 1.0 - alpha * edge.x * edge.y * deep * cloud_size[j].z;
	}
	return through;
}

#ifdef CLOUD_VIEW
// The shading view "cloud light" (ShadingView): where the light on the clouds
// comes from, over a black sky. On the six-way cards the sun's light (past the
// other cards' shadows) by its axis: red from behind the card, blue from its
// front, green from the side, above or below; the skylight grey. The colours
// of the sun and the sky are left out (their luminance stays), and so is the
// haze. Clouds that are not relit (photo cards, the noise layer) are dim brown.
const vec3 CLOUD_VIEW_BACK = vec3(1.0, 0.0, 0.0);
const vec3 CLOUD_VIEW_FRONT = vec3(0.0, 0.0, 1.0);
const vec3 CLOUD_VIEW_SIDE = vec3(0.0, 1.0, 0.0);
const vec3 CLOUD_VIEW_UNLIT = vec3(0.06, 0.035, 0.015);

float cloud_view_luminance(vec3 c) {
	return dot(c, vec3(0.2126, 0.7152, 0.0722));
}

// A six-way card's premultiplied radiance in the view's colours; sun: the sun's
// direction in card space, sunlight: its light energy past the shadows, ambient:
// the card's skylight.
vec3 cloud_view_six_way(vec4 pos, vec4 neg, vec3 sun, float sunlight, vec3 ambient) {
	vec3 axes = six_way_light_axes(pos, neg, sun) * (six_way_scale * SIX_WAY_TO_LIGHT_ENERGY * sunlight);
	return (sun.z < 0.0 ? CLOUD_VIEW_BACK : CLOUD_VIEW_FRONT) * axes.z
			+ CLOUD_VIEW_SIDE * (axes.x + axes.y)
			+ vec3(cloud_view_luminance(ambient));
}

// The shading view "cloud shadow depth" (ShadingView): on the six-way cards,
// how far towards the sun the tower that shades the point is (along the sun
// ray to the plane through its centre), by hue: 0 km red, 5 yellow, 10 green,
// 15 cyan, 20 km and more blue; brighter where it is more opaque there (dark:
// the ray passes a gap). Striped where the shadow is still fading in (the
// tower is closer than six_way_shadow_fade_in): the darker the stripes, the weaker.
// Dark grey: no tower towards the sun. shadow_depth: from six_way_sun_through.
vec3 cloud_view_shadow_depth(vec4 shadow_depth, vec2 uv) {
	vec3 none = vec3(0.04);
	float h = clamp(shadow_depth.x / 20000.0, 0.0, 1.0) * 0.66;
	vec3 hue = clamp(abs(fract(h + vec3(0.0, 2.0, 1.0) / 3.0) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
	float stripe = step(0.5, fract((uv.x + uv.y) * 60.0)) * (1.0 - shadow_depth.z);
	return mix(none, hue * (1.0 - 0.85 * stripe), shadow_depth.y);
}
#endif

// Hashes of a 2D cell, each in [0, 1).
vec3 star_hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	q += dot(q, q.yxz + 33.33);
	return fract((q.xxy + q.yzz) * q.zyx);
}

// Stars: at most one per cell of a grid on each face of a cube around the eye,
// kept off the cell's edges so it is never cut there; about a pixel wide,
// twinkling, most faint. Black where no star is.
vec3 stars(vec3 dir, float pixel_angle) {
	vec3 a = abs(dir);
	vec2 uv;
	float face;
	if (a.x >= a.y && a.x >= a.z) {
		uv = dir.yz / a.x;
		face = dir.x > 0.0 ? 0.0 : 1.0;
	} else if (a.y >= a.z) {
		uv = dir.xz / a.y;
		face = dir.y > 0.0 ? 2.0 : 3.0;
	} else {
		uv = dir.xy / a.z;
		face = dir.z > 0.0 ? 4.0 : 5.0;
	}
	vec2 g = (uv * 0.5 + 0.5) * star_cells;
	vec2 cell = floor(g);
	vec3 h = star_hash(cell + face * 1013.0);
	if (h.x >= star_density) {
		return vec3(0.0);
	}
	vec2 centre = cell + 0.3 + 0.4 * h.yz;
	// A face's uv spans about 2 per radian near its centre: cells / 2 cells per radian.
	float pixel = max(pixel_angle * star_cells * 0.5, 1e-4);
	float d = length(g - centre) / pixel;
	float magnitude = h.x / star_density; // uniform in [0, 1)
	float bright = star_brightness * exp2(-7.0 * magnitude);
	float twinkle = 0.75 + 0.25 * sin(TIME * (1.5 + 3.0 * h.y) + h.z * 40.0);
	vec3 tint = mix(vec3(0.75, 0.85, 1.0), vec3(1.0, 0.86, 0.72), fract(h.y * 7.31));
	return tint * bright * twinkle * exp(-1.4 * d * d);
}

// Value noise and a few octaves of it, for the moon's dark seas.
float moon_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = star_hash(i).x;
	float b = star_hash(i + vec2(1.0, 0.0)).x;
	float c = star_hash(i + vec2(0.0, 1.0)).x;
	float d = star_hash(i + vec2(1.0, 1.0)).x;
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float moon_fbm(vec2 p) {
	return 0.55 * moon_noise(p) + 0.3 * moon_noise(p * 2.3 + 5.2) + 0.15 * moon_noise(p * 5.1 + 1.7);
}

// The full moon in direction dir: a disk with darker seas and a little limb
// darkening, antialiased by pixel_angle, and a faint halo. moon: the unit
// direction to it.
vec3 full_moon(vec3 dir, vec3 moon, float pixel_angle) {
	float c = dot(dir, moon);
	if (c <= 0.0) {
		return vec3(0.0);
	}
	vec3 halo = moon_color * (0.012 * pow(c, 80.0) + 0.05 * pow(c, 2000.0));
	vec3 right = normalize(cross(moon, abs(moon.y) < 0.999 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
	vec3 up = cross(right, moon);
	float t = tan(radians(moon_angular_radius));
	vec2 local = vec2(dot(dir, right), dot(dir, up)) / (c * t);
	float r = length(local);
	float edge = pixel_angle / t;
	float disk = 1.0 - smoothstep(1.0 - edge, 1.0 + edge, r);
	if (disk <= 0.0) {
		return halo;
	}
	float seas = smoothstep(0.48, 0.62, moon_fbm(local * 1.7 + vec2(3.1, 7.4)));
	float limb = mix(0.78, 1.0, pow(sqrt(max(1.0 - r * r, 0.0)), 0.5));
	return halo + moon_color * moon_disk_intensity * disk * limb * mix(1.0, 0.6, seas);
}

// Composites the photo clouds back to front over col; returns their coverage.
float photo_clouds(vec3 dir, float pixel_angle, vec3 sun_dir, vec3 sun_col, vec3 horizon, inout vec3 col) {
	float mu = dot(dir, sun_dir);
	float back = smoothstep(0.4, 0.97, mu);
	vec3 skylight = mix(horizon, sky_zenith(), 0.45) * photo_ambient;
	vec3 sunlight = sun_col * photo_lit_tint * photo_lit_strength;
	float cover = 0.0;
	for (int i = 0; i < cloud_count; i++) {
		vec3 f = cloud_dir[i].xyz;
		float c = dot(dir, f);
		// Cheap reject: outside the cone through the card's corners.
		if (c < inversesqrt(1.0 + dot(cloud_size[i].xy, cloud_size[i].xy))) {
			continue;
		}
		// Gnomonic projection onto the card's plane: undistorted at any elevation.
		vec3 right = normalize(cross(f, vec3(0.0, 1.0, 0.0)));
		vec3 up = cross(right, f);
		vec3 p = dir / c;
		vec2 local = vec2(dot(p, right), dot(p, up)) / cloud_size[i].xy;
		if (abs(local.x) >= 1.0 || abs(local.y) >= 1.0) {
			continue;
		}
		vec4 rect = cloud_rect[i];
		vec2 t = local * 0.5 + 0.5;
		vec2 uv = vec2(mix(rect.x, rect.z, t.x), mix(rect.w, rect.y, t.y));
		if (cloud_dir[i].w < 0.0) {
			uv = vec2(t.x, 1.0 - t.y); // a tower covers its whole texture
			float lod = log2(max(pixel_angle * six_way_width / (2.0 * abs(cloud_size[i].x)), 1e-4));
			vec4 pos = textureLod(six_way_pos, uv, lod);
			float alpha = pos.a * cloud_size[i].z;
			if (alpha <= 0.002) {
				continue;
			}
			vec4 neg = textureLod(six_way_neg, uv, lod);
			// A mirrored card (negative width) swaps its left and right maps: flip the sun's x.
			vec3 sun_card = six_way_sun(f, sun_dir) * vec3(sign(cloud_size[i].x), 1.0, 1.0);
			float light = six_way_radiance(pos, neg, sun_card, six_way_scale);
#ifdef DEBUG_VIEW_CLOUD_SHADOW_DEPTH
			vec4 shadow_depth = vec4(0.0);
#endif
			if (six_way_shadows) {
				light *= six_way_sun_through(p * cloud_rect[i].x, sun_dir, i SHADOW_DEPTH_ARG);
			}
			vec3 sky = mix(horizon, sky_zenith(), 0.45);
			vec3 ambient = six_way_directional_sky
					? six_way_sky(neg, sky, six_way_sky_scale)
					: sky * SIX_WAY_FLAT_SKY * pos.a;
			// Premultiplied, like the bake: colour + background * (1 - alpha).
#ifdef DEBUG_VIEW_CLOUD_LIGHT
			float sunlight = cloud_view_luminance(sun_col) * six_way_sunlight
					* (six_way_shadows ? six_way_sun_through(p * cloud_rect[i].x, sun_dir, i) : 1.0);
			vec3 cloud = cloud_view_six_way(pos, neg, sun_card, sunlight, ambient * six_way_skylight) * cloud_size[i].z;
#elif defined(DEBUG_VIEW_CLOUD_SHADOW_DEPTH)
			vec3 cloud = cloud_view_shadow_depth(shadow_depth, uv) * alpha;
#else
			vec3 cloud = (sun_col * six_way_sunlight * light + ambient * six_way_skylight) * cloud_size[i].z;
			cloud = mix(cloud, horizon * alpha, cloud_size[i].w * mix(1.0, 0.75, t.y));
#endif
			col = cloud + col * (1.0 - alpha);
			cover = 1.0 - (1.0 - cover) * (1.0 - alpha);
			continue;
		}
		// Explicit LOD: derivatives are unreliable inside this divergent loop.
		float texels_per_radian = (rect.z - rect.x) * cloud_layer_width / (2.0 * abs(cloud_size[i].x));
		float lod = log2(max(pixel_angle * texels_per_radian, 1e-4));
		vec2 s = textureLod(cloud_sprites, vec3(uv, cloud_dir[i].w), lod).rg;
		float opacity = s.r * cloud_size[i].z;
		if (opacity <= 0.002) {
			continue;
		}
		float bright = pow(clamp(s.g / max(s.r, 1e-3), 0.0, 1.0), photo_shade_gamma);
		// Tops catch more sun than bases; seen against the sun, the facing side is in shadow.
		float lit = bright * mix(0.7, 1.0, t.y) * (1.0 - back * photo_backlight);
		vec3 cloud = skylight * mix(0.85, 1.1, t.y) + sunlight * lit;
		// Thin, translucent parts forward-scatter sunlight: silver lining. Thinness
		// comes from a blurrier mip so the glow spreads inward instead of outlining.
		float silver = pow(max(mu, 0.0), 10.0);
		if (silver > 0.01) {
			float thick = textureLod(cloud_sprites, vec3(uv, cloud_dir[i].w), lod + 3.0).r;
			cloud += sun_col * photo_silver * silver * (1.0 - thick) * (1.0 - 0.5 * s.r);
		}
		// Aerial perspective, stronger lower down where the line of sight is longer.
		cloud = mix(cloud, horizon, cloud_size[i].w * mix(1.0, 0.75, t.y));
#ifdef CLOUD_VIEW
		cloud = CLOUD_VIEW_UNLIT;
#endif
		col = mix(col, cloud, opacity);
		cover = 1.0 - (1.0 - cover) * (1.0 - opacity);
	}
	return cover;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	float pixel_angle = length(fwidth(dir));
	vec3 sun_dir = normalize(LIGHT0_DIRECTION);
	// The sun may be split into two lights with the same direction (the
	// canopy sun, CanopyShadow.cs): the sky sees their sum.
	vec3 sun_col = (LIGHT0_ENABLED ? LIGHT0_COLOR * LIGHT0_ENERGY : vec3(0.0))
			+ (LIGHT1_ENABLED ? LIGHT1_COLOR * LIGHT1_ENERGY : vec3(0.0));
	float mu = max(dot(dir, sun_dir), 0.0);
	float up = dir.y;
	// Once the sun has set the light is the moon's: the sun lies opposite it.
	vec3 moon = normalize(moon_direction);
	bool moonlit = dot(sun_dir, moon) > 0.0;
	vec3 solar_dir = moonlit ? -sun_dir : sun_dir;

	// Sky gradient, warmed towards the sun.
	// The horizon turns warm only in the sun's half of the sky (at dusk too).
	vec3 horizon = sky_horizon(dir, solar_dir);
	vec3 col = sky_gradient(dir, horizon);
	vec3 warm = vec3(1.0, 0.62, 0.32);
	if (!moonlit) {
		col += sun_col * warm * sun_glow * (0.05 * pow(mu, 4.0) + 0.25 * pow(mu, 24.0) + 0.6 * pow(mu, 400.0));
	}
	// Stars and the moon, behind the clouds; the stars fade near the horizon.
	if (sky_night > 0.0 && up > 0.0) {
		col += stars(dir, pixel_angle) * smoothstep(0.4, 1.0, sky_night) * smoothstep(0.0, 0.15, up);
	}
	if (moon.y > -0.05) {
		col += full_moon(dir, moon, pixel_angle) * mix(0.35, 1.0, sky_night) * smoothstep(-pixel_angle, pixel_angle, up);
	}
#ifdef CLOUD_VIEW
	col = vec3(0.0);
#endif

	// Clouds on a virtual plane above the camera.
	float cover = 0.0;
	if (noise_layer && up > 0.0 && cloud_coverage > 0.0) {
		vec2 uv = dir.xz / (up + 0.1) * cloud_scale + TIME * cloud_velocity;
		float n = texture(cloud_noise, uv).r * 0.7 + texture(cloud_noise, uv * 2.9 + vec2(0.31, 0.17)).r * 0.3;
		float threshold = 1.0 - cloud_coverage;
		cover = smoothstep(threshold, threshold + cloud_softness, n);
		cover *= smoothstep(0.0, 0.2, up);

		// Cheap self-shadowing: compare density a step towards the sun.
		vec2 to_sun = normalize(sun_dir.xz + vec2(1e-4)) * 0.035;
		float n_sun = texture(cloud_noise, uv + to_sun).r * 0.7 + texture(cloud_noise, (uv + to_sun) * 2.9 + vec2(0.31, 0.17)).r * 0.3;
		float lit = clamp(0.6 + (n - n_sun) * 4.0, 0.0, 1.0);

		vec3 cloud_col = mix(cloud_shadow_color, vec3(1.0, 0.9, 0.78) * (0.55 + sun_col * 0.35), lit);
		cloud_col += sun_col * warm * pow(mu, 12.0) * (1.0 - cover) * 1.5; // silver lining
		cloud_col = mix(cloud_col, horizon, smoothstep(0.35, 0.0, up) * 0.6); // haze
#ifdef CLOUD_VIEW
		cloud_col = CLOUD_VIEW_UNLIT;
#endif
		col = mix(col, cloud_col, cover * 0.92);
	}
	// Below the true horizon the Earth hides every cloud, however tall.
	float above_horizon = smoothstep(-pixel_angle, pixel_angle, up + horizon_dip);
	vec3 clouded = col;
	float photo_cover = photo_clouds(dir, pixel_angle, sun_dir, sun_col, horizon, clouded) * above_horizon;
	col = mix(col, clouded, above_horizon);
	cover = 1.0 - (1.0 - cover) * (1.0 - photo_cover);

#ifdef CLOUD_VIEW
	COLOR = col * smoothstep(-0.06, 0.0, up);
#else
	// Sun disk.
	float disk_cos = cos(radians(sun_angular_radius));
	float disk = smoothstep(disk_cos - 0.00004, disk_cos + 0.00004, dot(dir, sun_dir));
	if (!moonlit) {
		col += sun_col * vec3(1.0, 0.85, 0.65) * disk * sun_disk_intensity * (1.0 - cover);
	}

	// Below the horizon, fade into hazy ground (mostly hidden by fog).
	col = mix(col, ground_color * (0.4 + 0.6 * horizon), smoothstep(0.0, -0.06, up));

	COLOR = col;
#endif
}
