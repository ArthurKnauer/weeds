// Cloud shadows on the meadow: the share of the direct sun the clouds let
// through to a ground point, for the sun term of the terrain, grass and
// flowers (multiplied into ATTENUATION in their light()).
//
// The map is SunshineClouds3's own sun-space shadow map (Meadow patch
// "meadow shadows", scripts/CloudShadows.cs): the sun's transmittance
// through the cloud layer, marched with the clouds' own noise and drift, so
// the shadows match the visible clouds. It repeats every extent metres of
// light space; cloud_shadow_x / _y map a world point straight to its UV
// (rows of world-to-light over the extent, + 0.5, y flipped as the addon
// reads it). docs/volumetric-clouds.md → "Cloud shadows on the meadow".
#ifndef CLOUD_SHADOW_GDSHADERINC
#define CLOUD_SHADOW_GDSHADERINC

global uniform sampler2D cloud_shadow_map : filter_linear, repeat_enable;
global uniform vec4 cloud_shadow_x;
global uniform vec4 cloud_shadow_y;
// 1 while the map holds the clouds' shadows (clouds shown, toggle on), else 0.
global uniform float cloud_shadow_on;
// Share of the direct sun a fully opaque cloud takes (F7).
global uniform float cloud_shadow_strength;
// Width of the shadow's edge, as a share of the cloud's opacity range:
// small = hard edges, 1 = the map's own gradient (F7).
global uniform float cloud_shadow_softness;

// The UV of world point p in the shadow map.
vec2 cloud_shadow_uv(vec3 p) {
	return vec2(dot(cloud_shadow_x.xyz, p) + cloud_shadow_x.w, dot(cloud_shadow_y.xyz, p) + cloud_shadow_y.w);
}

// Sun left after the clouds' shadow, from the clouds' opacity toward the sun.
float cloud_shadow_sun_from_opacity(float opacity) {
	float s = clamp(cloud_shadow_softness, 0.01, 1.0) * 0.5;
	return 1.0 - cloud_shadow_strength * smoothstep(0.5 - s, 0.5 + s, opacity);
}

// Share of the direct sun reaching world point p through the clouds.
float cloud_sun(vec3 p) {
	if (cloud_shadow_on <= 0.0) {
		return 1.0;
	}
	float transmittance = textureLod(cloud_shadow_map, cloud_shadow_uv(p), 0.0).r;
	return cloud_shadow_sun_from_opacity(1.0 - clamp(transmittance, 0.0, 1.0));
}

#endif
