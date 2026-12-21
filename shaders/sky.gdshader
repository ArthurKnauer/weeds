// Stylised golden-hour sky: gradient, Mie-like sun glow, sun disk; the clouds
// are SunshineClouds3's (VolumetricClouds3.cs), drawn over it.
// At night stars and a full moon opposite the sun (NightSky.cs).
// Sun direction and colour come from the scene's DirectionalLight3D; once the
// sun has set that light is the moon's (SceneSettings.ApplySun).
// With sky_model 1 (SceneSettings.SkyModel Hillaire) the physical sky instead: the sky-view LUT
// (AtmosphereLuts.cs, docs/hillaire-sky-plan.md step 5) and a limb-darkened sun disk.
shader_type sky;

#include "res://shaders/sky_common.gdshaderinc"
#include "res://shaders/atmosphere_maths.gdshaderinc"

global uniform float sky_night; // 0 by day, 1 at night (NightSky.cs)
global uniform vec3 moon_direction; // opposite the sun
global uniform sampler2D atmo_skyview : filter_linear, repeat_disable;
global uniform sampler2D atmo_transmittance : filter_linear, repeat_disable;
global uniform float atmo_view_radius_km; // the camera's distance from the planet's centre
global uniform vec3 atmo_solar_irradiance; // π·K·W, the sun's light above the atmosphere (AtmosphereLuts)
global uniform vec3 atmo_ground_radiance; // the meadow lit by the model's sun and sky (AtmosphereSkyLight.GroundRadiance)
#include "res://shaders/aerial.gdshaderinc"

group_uniforms atmosphere;
uniform vec3 ground_color : source_color = vec3(0.32, 0.34, 0.26);
uniform float sun_glow = 1.0;

group_uniforms sun;
uniform float sun_angular_radius = 1.3; // degrees
uniform float sun_disk_intensity = 18.0;

group_uniforms physical_sun; // sky_model 1 only
uniform float physical_sun_angular_radius : hint_range(0.05, 3.0, 0.01) = 0.27; // degrees
// The disk's radiance over the sun's light: far below the real ~14000, so it saturates AgX's
// white without drowning the bloom. 18 / π: the light became π·K·W in step 6, the disk kept its look.
uniform float physical_sun_disk_intensity = 5.73;

group_uniforms night;
uniform float moon_angular_radius = 1.6; // degrees
uniform vec3 moon_color : source_color = vec3(0.92, 0.94, 1.0);
// The nearside as LRO photographed it (assets/moon), 128 px: the disk's brightness is
// this times the photo's (linear; mean 0.1, its brightest craters 0.48).
uniform sampler2D moon_texture : source_color, hint_default_white, filter_linear_mipmap, repeat_disable;
uniform float moon_disk_intensity = 3.5;
uniform float star_cells = 220.0;    // star grid cells across each face of a cube around the eye
uniform float star_density = 0.12;   // share of the cells that hold a star
uniform float star_brightness = 2.5; // the brightest stars; most are far fainter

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

// The full moon in direction dir: the photographed disk (moon_texture), its
// rim antialiased by pixel_angle, and a faint halo. moon: the unit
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
	// Explicit LOD: derivatives are unreliable past the early returns.
	float lod = log2(max(pixel_angle * float(textureSize(moon_texture, 0).x) / (2.0 * t), 1e-4));
	vec3 photo = textureLod(moon_texture, vec2(0.5 + 0.5 * local.x, 0.5 - 0.5 * local.y), lod).rgb;
	return halo + moon_color * moon_disk_intensity * disk * photo;
}

// The physical sky: the sky-view LUT (built for this camera height and sun, with the sun at
// azimuth 0), the sun disk from the transmittance along the eye ray, limb-darkened
// (1 - 0.6 (1 - cos)), then the stars and the moon as in the hand-tuned sky. Below the horizon
// what the ground at the far ring's edge looks like through the aerial perspective (step 7: the
// meadow lit by the model, atmo_ground_radiance, behind the air to that edge), so the far terrain
// meets it without a seam.
vec3 physical_sky(vec3 dir, float pixel_angle) {
	vec3 sun = -normalize(moon_direction);
	float r = atmo_view_radius_km;
	vec3 col = textureLod(atmo_skyview, atmo_skyview_uv_of(dir, sun, r), 0.0).rgb;
	float radius = radians(physical_sun_angular_radius);
	float c = dot(dir, sun);
	if (c > cos(radius + 2.0 * pixel_angle) && atmo_ray_sphere(vec3(0.0, r, 0.0), dir, ATMO_BOTTOM_KM) < 0.0) {
		float rn = length(cross(dir, sun)) / sin(radius);
		float edge = pixel_angle / radius;
		float disk = 1.0 - smoothstep(1.0 - edge, 1.0 + edge, rn);
		float limb = 1.0 - 0.6 * (1.0 - sqrt(max(0.0, 1.0 - min(rn * rn, 1.0))));
		vec3 t = textureLod(atmo_transmittance, atmo_transmittance_uv(r, dir.y), 0.0).rgb;
		col += atmo_solar_irradiance * t * (physical_sun_disk_intensity * limb * disk);
	}
	if (dir.y < 0.0 && atmo_aerial_params.w > 0.0) {
		// The meadow continued past the far ring as the ground plane (world y 0): visible only past the
		// ring's square edge, and toward the horizon ever farther, so ever hazier, into the sky above it.
		float height_m = max((r - ATMO_BOTTOM_KM) * 1000.0, 1.0);
		float ring = atmo_aerial_params.z / max(max(abs(dir.x), abs(dir.z)), 1e-4);
		float d = max(height_m / max(-dir.y, 1e-5), ring);
		vec4 ap = aerial_perspective(dir * d);
		col = ap.rgb + ap.a * atmo_ground_radiance;
	}
	if (AT_CUBEMAP_PASS) {
		// The radiance cubemap (Godot's ambient and reflections): no sun disk (the light is the
		// sun), and below the horizon the meadow lit by the model's sun and sky, as the old sky's
		// cubemap shows its ground there.
		col = textureLod(atmo_skyview, atmo_skyview_uv_of(dir, sun, r), 0.0).rgb;
		col = mix(col, atmo_ground_radiance, smoothstep(0.0, -0.06, dir.y));
	}
	float up = dir.y;
	vec3 moon = normalize(moon_direction);
	if (sky_night > 0.0 && up > 0.0) {
		col += stars(dir, pixel_angle) * smoothstep(0.4, 1.0, sky_night) * smoothstep(0.0, 0.15, up);
	}
	if (moon.y > -0.05) {
		col += full_moon(dir, moon, pixel_angle) * mix(0.35, 1.0, sky_night) * smoothstep(-pixel_angle, pixel_angle, up);
	}
	return col;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	float pixel_angle = length(fwidth(dir));
	if (sky_model == 1) {
		COLOR = physical_sky(dir, pixel_angle);
	} else {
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
		if (!moonlit) {
			col += sun_col * sky_glow_warm * sun_glow * sky_glow_lobes(mu);
		}
		// Stars and the moon; the stars fade near the horizon.
		if (sky_night > 0.0 && up > 0.0) {
			col += stars(dir, pixel_angle) * smoothstep(0.4, 1.0, sky_night) * smoothstep(0.0, 0.15, up);
		}
		if (moon.y > -0.05) {
			col += full_moon(dir, moon, pixel_angle) * mix(0.35, 1.0, sky_night) * smoothstep(-pixel_angle, pixel_angle, up);
		}
		// Sun disk.
		float disk_cos = cos(radians(sun_angular_radius));
		float disk = smoothstep(disk_cos - 0.00004, disk_cos + 0.00004, dot(dir, sun_dir));
		if (!moonlit) {
			col += sun_col * vec3(1.0, 0.85, 0.65) * disk * sun_disk_intensity;
		}

		// Below the horizon the visible sky is what fully hazed ground looks like
		// (haze_of()'s colour: the horizon plus the glow), so the ground past the far
		// ring's edge fades into it without a dark band. The radiance cubemap (ambient
		// and reflections) still sees the meadow below.
		if (AT_CUBEMAP_PASS) {
			col = mix(col, ground_color * (0.4 + 0.6 * horizon), smoothstep(0.0, -0.06, up));
		}

		COLOR = col;
	}
}
