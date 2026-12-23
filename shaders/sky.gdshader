// The physical sky (Hillaire): the sky-view LUT (AtmosphereLuts.cs, docs/hillaire-sky-plan.md
// step 5) and a limb-darkened sun disk; the clouds are SunshineClouds3's (VolumetricClouds3.cs),
// drawn over it. At night the moon (its own sky view, its phase and place, SkyEphemeris.cs), the
// stars of the Yale Bright Star Catalogue (StarCatalogue.cs), the Milky Way of the fainter ones
// (MilkyWay.cs) and the night sky's glow, all in the
// sun's units (pre-exposed, AtmosphereLuts.PreExposure), dimmed by the air along the ray.
shader_type sky;

#include "res://shaders/sky_haze.gdshaderinc"
#include "res://shaders/atmosphere_maths.gdshaderinc"
#include "res://shaders/milky_way.gdshaderinc"

global uniform float moon_disk_scale; // the moon disk's light over Lommel–Seeliger's at this phase (SkyEphemeris)
global uniform mat4 star_basis;      // scene directions to the stars' equatorial frame (NightSky.cs)
global uniform sampler2D star_cells : filter_nearest, repeat_disable; // StarCatalogue.cs
global uniform vec3 atmo_moon_irradiance; // the moon's light above the atmosphere (as atmo_solar_irradiance)
global uniform sampler2D atmo_skyview : filter_linear, repeat_disable;
global uniform sampler2D atmo_transmittance : filter_linear, repeat_disable;
global uniform float atmo_view_radius_km; // the camera's distance from the planet's centre
global uniform vec3 atmo_solar_irradiance; // π·K·W, the sun's light above the atmosphere (AtmosphereLuts)
global uniform vec3 atmo_starlight; // the moonless night sky's light on the scene, as an even sky (AtmosphereLuts.StarlightRadiance)
global uniform vec3 atmo_ground_radiance; // the meadow lit by the model's sun and sky (AtmosphereSkyLight.GroundRadiance)
// The camera's exposure multiplier (SceneSettings.CameraExposure).
global uniform float camera_exposure;
#include "res://shaders/aerial.gdshaderinc"
#include "res://shaders/world.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/far_meadow.gdshaderinc"
#include "res://shaders/far_meadow_light.gdshaderinc"
#include "res://shaders/cloud_shadow.gdshaderinc"

group_uniforms atmosphere;
// The meadow's albedo under the clouds (VolumetricClouds3 reads it for their light from below).
uniform vec3 ground_color : source_color = vec3(0.32, 0.34, 0.26);

group_uniforms sun_and_moon_disk;
// Times the real size (a larger disk keeps its brightness per area, and the light on the scene stays as it is), and
// times the brightness it has at 1. A monitor shows both far smaller than the eye remembers them.
uniform float sun_disk_size : hint_range(0.2, 10.0, 0.05) = 1.0;
uniform float sun_disk_brightness : hint_range(0.0, 20.0, 0.05) = 1.0;
uniform float moon_disk_size : hint_range(0.2, 10.0, 0.05) = 1.0;
uniform float moon_disk_brightness : hint_range(0.0, 20.0, 0.05) = 1.0;
const float SUN_RADIUS_DEG = 0.27;
// The disk's radiance over the sun's light: far below the real ~14000, so it saturates AgX's
// white without drowning the bloom. 18 / π: the light became π·K·W in step 6, the disk kept its look.
const float SUN_DISK_INTENSITY = 5.73;

group_uniforms night;
// The nearside as LRO photographed it (assets/moon), 128 px, linear; its mean is MOON_PHOTO_MEAN.
uniform sampler2D moon_texture : source_color, hint_default_white, filter_linear_mipmap, repeat_disable;

// The moon's mean angular radius (SkyEphemeris.MoonAngularRadiusDeg, 0.259°) in radians.
const float MOON_RADIUS = 0.00452;
const float MOON_PHOTO_MEAN = 0.1;
// 1 / the moon's solid angle (π · MOON_RADIUS²): its disk's radiance over its irradiance.
const float MOON_PER_SR = 15580.0;
// The eye's local adaptation to the moon's disk: its brightness (before the photo's detail) rolls off
// toward this radiance, x / (1 + x / max), so the full moon at night keeps its maria instead of a
// white blob (its physical radiance is ~10⁵ × the moonlit meadow's), while a moon in twilight or by
// day, at or under it, keeps its physical brightness against the sky.
uniform float moon_disk_max = 8.0;
// The brightest star's irradiance over the sun's (Sirius, V −1.46): to skip the stars where they can't show.
const float BRIGHTEST_STAR = 7.7e-11;
// The natural night sky's glow (airglow, zodiacal light, the faint stars of the darkest sky; the Milky Way's
// come on top, milky_way.gdshaderinc): V 21.6 mag/arcsec² at the zenith,
// as radiance over the sun's irradiance per steradian: 10^(−0.4 (21.6 + 26.74)) · 206265².
const float NIGHT_GLOW = 1.9e-9;

// The equatorial direction of the cell (face, g in cells) of the star texture (StarCatalogue.Cell's inverse).
vec3 star_cell_direction(int face, vec2 g, float cells) {
	vec2 uv = g / cells * 2.0 - 1.0;
	vec3 d;
	if (face < 2) {
		d = vec3(face == 0 ? 1.0 : -1.0, uv.x, uv.y);
	} else if (face < 4) {
		d = vec3(uv.x, face == 2 ? 1.0 : -1.0, uv.y);
	} else {
		d = vec3(uv.x, uv.y, face == 4 ? 1.0 : -1.0);
	}
	return normalize(d);
}

// The stars (StarCatalogue.cs: the Yale Bright Star Catalogue in cells of a cube in equatorial
// coordinates) as point sources: each star's irradiance (over the sun's, times its colour) spread over a
// Gaussian about a pixel wide (σ = 0.6 px) whose integral is the irradiance, so a star's light doesn't
// depend on the resolution; the bloom spreads the brightest. The pixel's cell and the three toward its
// nearest corner, as a star near a cell's edge reaches over it (stars on a face's edge lose that side).
vec3 stars(vec3 dir, float pixel_angle) {
	vec3 d = mat3(star_basis) * dir;
	vec3 a = abs(d);
	vec2 uv;
	int face;
	if (a.x >= a.y && a.x >= a.z) {
		uv = d.yz / a.x;
		face = d.x > 0.0 ? 0 : 1;
	} else if (a.y >= a.z) {
		uv = d.xz / a.y;
		face = d.y > 0.0 ? 2 : 3;
	} else {
		uv = d.xy / a.z;
		face = d.z > 0.0 ? 4 : 5;
	}
	ivec2 size = textureSize(star_cells, 0);
	float cells = float(size.y);
	vec2 g = (uv * 0.5 + 0.5) * cells;
	ivec2 cell = ivec2(floor(g));
	ivec2 toward = ivec2(sign(fract(g) - 0.5));
	float sigma = 0.6 * pixel_angle;
	float inv = 1.0 / (2.0 * sigma * sigma);
	vec3 sum = vec3(0.0);
	for (int k = 0; k < 4; k++) {
		ivec2 c = cell + ivec2(k & 1, k >> 1) * toward;
		if (c.x < 0 || c.y < 0 || c.x >= size.y || c.y >= size.y) {
			continue;
		}
		vec4 t = texelFetch(star_cells, ivec2(face * size.y + c.x, c.y), 0);
		if (t.r + t.g + t.b <= 0.0) {
			continue;
		}
		vec2 offset = (vec2(mod(t.a, 256.0), floor(t.a / 256.0)) + 0.5) / 256.0;
		vec3 s = star_cell_direction(face, vec2(c) + offset, cells);
		vec3 e = s - d;
		sum += t.rgb * exp(-dot(e, e) * inv);
	}
	return sum * inv / PI;
}

// The moon's disk toward dir: the photographed nearside (moon_texture, normalised to its mean) lit by the
// sun with the Lommel–Seeliger law (cos i / (cos i + cos e): a flat full moon, a terminator that fades),
// scaled by moon_disk_scale so the disk's light follows the phase curve (SkyEphemeris.MoonOverSun),
// its rim antialiased by pixel_angle, moon_disk_size times the real size at the real brightness per area. irradiance: the moon's light at the eye (through the air).
// cover: how much of the pixel the disk fills, lit or not (it hides what is behind it).
vec3 moon_disk(vec3 dir, vec3 moon, vec3 sun, float pixel_angle, vec3 irradiance, out float cover) {
	cover = 0.0;
	float c = dot(dir, moon);
	float radius = MOON_RADIUS * moon_disk_size;
	if (c < cos(radius + 2.0 * pixel_angle)) {
		return vec3(0.0);
	}
	vec3 right = normalize(cross(moon, abs(moon.y) < 0.999 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
	vec3 up = cross(right, moon);
	float t = tan(MOON_RADIUS) * moon_disk_size; // so that 1 is exactly the real size; the same to 1e-3 at 10 times
	vec2 local = vec2(dot(dir, right), dot(dir, up)) / (c * t);
	float r = length(local);
	float edge = pixel_angle / radius;
	float disk = 1.0 - smoothstep(1.0 - edge, 1.0 + edge, r);
	cover = disk;
	vec2 l = local / max(r, 1.0);
	float cos_e = sqrt(max(1.0 - dot(l, l), 0.0));
	vec3 n = right * l.x + up * l.y - moon * cos_e;
	float cos_i = max(dot(n, sun), 0.0);
	float lit = 2.0 * cos_i / max(cos_i + cos_e, 1e-4);
	float lod = log2(max(pixel_angle * float(textureSize(moon_texture, 0).x) / (2.0 * t), 1e-4));
	vec3 photo = textureLod(moon_texture, vec2(0.5 + 0.5 * l.x, 0.5 - 0.5 * l.y), lod).rgb / MOON_PHOTO_MEAN;
	vec3 radiance = irradiance * (MOON_PER_SR * lit * moon_disk_scale);
	float lum = dot(radiance, vec3(0.2126, 0.7152, 0.0722));
	return radiance / (1.0 + lum / moon_disk_max) * photo * (disk * moon_disk_brightness);
}

// The physical sky: the sky-view LUT (built for this camera height and sun, with the sun at
// azimuth 0), the sun disk from the transmittance along the eye ray, limb-darkened
// (1 - 0.6 (1 - cos)); the moon's sky, the night glow, the stars and the moon. Below the horizon
// the meadow continued past the far ring: the far terrain's own albedo (far_meadow.gdshaderinc) at
// the ground point under its light (far_meadow_light.gdshaderinc), the clouds' shadow and the aerial
// perspective, so the far terrain meets it without a seam.
vec3 physical_sky(vec3 dir, float pixel_angle, vec3 camera) {
	vec3 sun = normalize(atmo_sun_direction);
	vec3 moon = normalize(moon_direction);
	float r = atmo_view_radius_km;
	// The sky lit by the sun, by the moon, and the night's own glow (outside the air: dimmed with the stars).
	vec3 sky = textureLod(atmo_skyview, atmo_skyview_uv_of(dir, sun, r), 0.0).rgb
		+ textureLod(atmo_skyview_moon, atmo_skyview_uv_of(dir, moon, r), 0.0).rgb;
	vec3 glow = atmo_solar_irradiance * NIGHT_GLOW;
	vec3 col = sky;
	bool open_sky = atmo_ray_sphere(vec3(0.0, r, 0.0), dir, ATMO_BOTTOM_KM) < 0.0;
	if (open_sky) {
		vec3 t = textureLod(atmo_transmittance, atmo_transmittance_uv(r, dir.y), 0.0).rgb;
		col += glow * t;
		vec3 disk = vec3(0.0);
		float behind = 1.0; // what the moon leaves to see of the sky behind it
		if (!AT_CUBEMAP_PASS && dot(atmo_moon_irradiance, vec3(1.0)) > 0.0) {
			float cover;
			disk = moon_disk(dir, moon, sun, pixel_angle, atmo_moon_irradiance * t, cover);
			behind -= cover;
		}
		// The stars and the Milky Way where they can show: the brightest's peak over a thousandth of the sky.
		float sigma = 0.6 * pixel_angle;
		float peak = BRIGHTEST_STAR * atmo_solar_irradiance.g / (2.0 * PI * sigma * sigma);
		if (!AT_CUBEMAP_PASS && peak > 1e-3 * col.g) {
			col += stars(dir, pixel_angle) * atmo_solar_irradiance * t * behind;
		}
		if (!AT_CUBEMAP_PASS && milky_way_peak.g * atmo_solar_irradiance.g > 1e-3 * sky.g) {
			col += milky_way_light(mat3(star_basis) * dir) * atmo_solar_irradiance * t * behind;
		}
		col += disk;
	}
	float radius = radians(SUN_RADIUS_DEG * sun_disk_size);
	float c = dot(dir, sun);
	if (c > cos(radius + 2.0 * pixel_angle) && open_sky) {
		float rn = length(cross(dir, sun)) / sin(radius);
		float edge = pixel_angle / radius;
		float disk = 1.0 - smoothstep(1.0 - edge, 1.0 + edge, rn);
		float limb = 1.0 - 0.6 * (1.0 - sqrt(max(0.0, 1.0 - min(rn * rn, 1.0))));
		vec3 t = textureLod(atmo_transmittance, atmo_transmittance_uv(r, dir.y), 0.0).rgb;
		col += atmo_solar_irradiance * t * (SUN_DISK_INTENSITY * sun_disk_brightness * limb * disk);
	}
	if (dir.y > 0.0 && !AT_CUBEMAP_PASS && atmo_aerial_params.w > 0.0) {
		// In-world sun shafts: the air up to the clouds' floor (or the froxels' end) under the clouds'
		// shadows. The sky view has no cloud shadows, so take out the sun light they cut off there
		// (a difference, not a ratio: the sky view's air beyond, above the clouds, stays lit). The
		// clouds composite over this with their own (already shadowed) aerial perspective.
		float floor_m = (atmo_aerial_shadow_params.x - (r - ATMO_BOTTOM_KM)) * 1000.0;
		if (floor_m > 0.0) {
			float d = min(floor_m / dir.y, atmo_aerial_params.x * 1000.0 * 0.999);
			col = max(col - aerial_shadow_loss(dir * d), vec3(0.0));
		}
	}
	if (dir.y < 0.0 && atmo_aerial_params.w > 0.0) {
		// The meadow continued past the far ring as the ground plane (world y 0): visible only past the
		// ring's square edge, and toward the horizon ever farther, so ever hazier, into the sky above it.
		float height_m = max((r - ATMO_BOTTOM_KM) * 1000.0, 1.0);
		float ring = atmo_aerial_params.z / max(max(abs(dir.x), abs(dir.z)), 1e-4);
		float d = max(height_m / max(-dir.y, 1e-5), ring);
		vec3 t_rgb;
		vec4 ap = aerial_perspective_rgb(dir * d, t_rgb);
		vec3 p = camera + dir * d;
		// The pixel's length on the ground: grazing pixels stretch over many metres.
		float footprint = d * pixel_angle / max(-dir.y, 1e-3);
		vec3 albedo = far_meadow_albedo_filtered(p.xz, footprint);
		col = ap.rgb + t_rgb * far_meadow_radiance(albedo, -dir, cloud_sun(p));
	}
	if (AT_CUBEMAP_PASS) {
		// The radiance cubemap (Godot's ambient and reflections): no sun disk (the light is the
		// sun), and below the horizon the meadow lit by the model's sun and sky.
		// Godot 4.8 bakes the camera's exposure into this map and multiplies by it again where a surface reads the map
		// (IBL_exposure_normalization): divide it out here, so ambient and reflections count it once, as lights,
		// sky and emission do (tested: "Camera exposure" in tests/TestRunner.Exposure.cs).
		col = mix(sky + atmo_starlight, atmo_ground_radiance, smoothstep(0.0, -0.06, dir.y)) / camera_exposure;
	}
	return col;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	COLOR = physical_sky(dir, length(fwidth(dir)), POSITION);
}
