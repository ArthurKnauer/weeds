// The Milky Way (MilkyWay.cs, assets/milky_way): the light of the stars the catalogue leaves out.
#ifndef MILKY_WAY_GDSHADERINC
#define MILKY_WAY_GDSHADERINC

global uniform sampler2D milky_way : filter_linear, repeat_enable; // the square root of the brightness
global uniform vec3 milky_way_peak; // a white texel's radiance over the sun's irradiance, per steradian (0: hidden)

// Its radiance over the sun's irradiance toward an equatorial direction (star_basis · the scene's), laid out
// as MilkyWay.Uv. What even the darkest sky has of it is in sky.gdshader's NIGHT_GLOW, not here.
vec3 milky_way_light(vec3 d) {
	// Half a texel off the poles, as v would repeat to the other one.
	float edge = 0.5 / float(textureSize(milky_way, 0).y);
	vec2 uv = vec2(0.5 - atan(d.y, d.x) / TAU, clamp(acos(clamp(d.z, -1.0, 1.0)) / PI, edge, 1.0 - edge));
	float t = textureLod(milky_way, uv, 0.0).r;
	return milky_way_peak * (t * t);
}

#endif
