// Six-way relightable cloud cards (docs/six-way-cloud-cards.md). The texture
// layout is tools/pack_six_way.py's; scripts/SixWayCard.cs mirrors these
// functions on the CPU (parity test: tests/six_way_parity.gdshader).
//
//   pos: R = right (+x), G = top (+y),    B = back (-z),  A = alpha
//   neg: R = left (-x),  G = bottom (-y), B = front (+z), A = alpha
//
// Card space: x right, y world up, z towards the viewer.
#ifndef SIX_WAY_GDSHADERINC
#define SIX_WAY_GDSHADERINC

// The unit direction towards the sun in the space of a card that faces the
// viewer from direction to_card (unit, from the eye to the card).
vec3 six_way_sun(vec3 to_card, vec3 sun_dir) {
	vec3 right = normalize(cross(to_card, vec3(0.0, 1.0, 0.0)));
	vec3 front = cross(right, vec3(0.0, 1.0, 0.0));
	return vec3(dot(sun_dir, right), sun_dir.y, dot(sun_dir, front));
}

// The card's premultiplied radiance per unit sun irradiance, in units of the
// pack's `scale`: the six lightmaps weighted by the squared components of
// the sun direction (they sum to 1), each from the map on the sun's side.
float six_way_light(vec4 pos, vec4 neg, vec3 sun) {
	vec3 w = sun * sun;
	// pos holds +x, +y and -z (back): its blue map lights from behind the card.
	vec3 lit = mix(neg.rgb, pos.rgb, step(vec3(0.0), sun * vec3(1.0, 1.0, -1.0)));
	return dot(w, lit);
}

// The bake's radiance per unit irradiance follows Cycles: a white Lambertian
// surface under a sun of strength 1 renders 1/pi. Godot lights it to 1 per
// unit of light energy (its lights carry the pi), so the lightmaps gain pi.
const float SIX_WAY_TO_LIGHT_ENERGY = 3.14159265;

// The card's premultiplied radiance per unit of sun light energy.
float six_way_radiance(vec4 pos, vec4 neg, vec3 sun, float scale) {
	return six_way_light(pos, neg, sun) * scale * SIX_WAY_TO_LIGHT_ENERGY;
}

// Skylight from the same lightmaps: the sky as six lights, one per map, each
// standing for a sixth of the sphere (irradiance = radiance x 2pi/3; a Cycles
// sky-only render of a baked tower fits 2.03). The sky above lights the top
// map, the ground below the bottom map, their mean the four side maps (each
// sees half sky, half ground). Unlike a flat skylight x alpha it keeps the
// lobes, a brighter top and a darker base (docs/six-way-cloud-cards.md).
const float SIX_WAY_SKY_SOLID_ANGLE = 2.0943951;

// The card's premultiplied radiance under a sky of radiance `sky` above the
// horizon and `ground` below; radiance in, radiance out (no light-energy pi).
vec3 six_way_sky(vec4 pos, vec4 neg, vec3 sky, vec3 ground, float scale) {
	vec3 lit = pos.g * sky + neg.g * ground + (pos.r + neg.r + pos.b + neg.b) * 0.5 * (sky + ground);
	return lit * scale * SIX_WAY_SKY_SOLID_ANGLE;
}

// Cloud-on-cloud shadows (scripts/CardShadow.cs, mirrored by CardShadow.Hit):
// where the ray from point p (metres from the eye) towards the sun meets the
// plane of the card at to_card (unit direction to its centre, `range` metres
// away, half size `half_size` as tangents, x < 0 mirrored), in that card's
// local coordinates (inside: both within +-1); vec2(2.0) if the ray runs
// parallel to the plane or away from it.
vec2 six_way_shadow_hit(vec3 p, vec3 sun_dir, vec3 to_card, float range, vec2 half_size) {
	float along = dot(sun_dir, to_card);
	if (abs(along) < 1e-6) {
		return vec2(2.0);
	}
	float t = (range - dot(p, to_card)) / along;
	if (t <= 0.0) {
		return vec2(2.0);
	}
	vec3 q = (p + sun_dir * t) / range;
	vec3 right = normalize(cross(to_card, vec3(0.0, 1.0, 0.0)));
	vec3 up = cross(right, to_card);
	return vec2(dot(q, right), dot(q, up)) / half_size;
}

#endif
