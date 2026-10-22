// Six-way relightable cloud cards (docs/six-way-cloud-cards.md). The texture
// layout is tools/pack_six_way.py's; scripts/SixWayCard.cs mirrors these
// functions on the CPU (parity test: tests/six_way_parity.gdshader).
//
//   pos: R = right (+x), G = top (+y),    B = back (-z),  A = alpha
//   neg: R = left (-x),  G = bottom (-y), B = front (+z), A = sky (six_way_sky)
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
// pack's `scale`, by the axis the light comes along: x from the side, y from
// above or below, z from the front (sun.z > 0) or behind. Each is the
// lightmap on the sun's side weighted by that squared component of the sun
// direction (they sum to 1).
vec3 six_way_light_axes(vec4 pos, vec4 neg, vec3 sun) {
	vec3 w = sun * sun;
	// pos holds +x, +y and -z (back): its blue map lights from behind the card.
	vec3 lit = mix(neg.rgb, pos.rgb, step(vec3(0.0), sun * vec3(1.0, 1.0, -1.0)));
	return w * lit;
}

// The card's premultiplied radiance per unit sun irradiance, in units of the
// pack's `scale`: the light from all three axes.
float six_way_light(vec4 pos, vec4 neg, vec3 sun) {
	vec3 axes = six_way_light_axes(pos, neg, sun);
	return axes.x + axes.y + axes.z;
}

// The bake's radiance per unit irradiance follows Cycles: a white Lambertian
// surface under a sun of strength 1 renders 1/pi. Godot lights it to 1 per
// unit of light energy (its lights carry the pi), so the lightmaps gain pi.
const float SIX_WAY_TO_LIGHT_ENERGY = 3.14159265;

// The card's premultiplied radiance per unit of sun light energy.
float six_way_radiance(vec4 pos, vec4 neg, vec3 sun, float scale) {
	return six_way_light(pos, neg, sun) * scale * SIX_WAY_TO_LIGHT_ENERGY;
}

// Skylight from the sky-only render the pack keeps in neg.a: the card's
// premultiplied radiance under a sky of radiance 1 above the horizon and the
// bake's `sky_down` (0.2, the meadow) below, per unit sky radiance, over the
// pack's `sky_scale`. Radiance in, radiance out (no light-energy pi). The
// sky as six lights from the axes lit each limb at grazing incidence from
// exactly the side: an outline on every lobe (docs/six-way-cloud-cards.md,
// "Dark edges").
vec3 six_way_sky(vec4 neg, vec3 sky, float sky_scale) {
	return sky * (neg.a * sky_scale);
}

// Cloud-on-cloud shadows (scripts/CardShadow.cs, mirrored by CardShadow.Hit):
// where the ray from point p (metres from the eye) towards the sun passes the
// card at to_card (unit direction to its centre, `range` metres away, half
// size `half_size` as tangents, x < 0 mirrored) turned towards the sun (the
// shortest rotation from facing the viewer: the sun sees it face-on), in that
// card's local coordinates (inside: both within +-1), and in z how far
// towards the sun the card's centre is (m); vec3(2.0, 2.0, 0.0) if it is not.
vec3 six_way_shadow_hit(vec3 p, vec3 sun_dir, vec3 to_card, float range, vec2 half_size) {
	vec3 centre = to_card * range;
	float t = dot(centre - p, sun_dir);
	if (t <= 0.0) {
		return vec3(2.0, 2.0, 0.0);
	}
	vec3 offset = p + sun_dir * t - centre;
	// Back onto the card's own plane: the shortest rotation from +-sun to to_card.
	vec3 facing = dot(sun_dir, to_card) >= 0.0 ? sun_dir : -sun_dir;
	float c = dot(facing, to_card);
	vec3 v = cross(facing, to_card);
	vec3 on_card = offset * c + cross(v, offset) + v * (dot(v, offset) / (1.0 + c));
	vec3 right = normalize(cross(to_card, vec3(0.0, 1.0, 0.0)));
	vec3 up = cross(right, to_card);
	return vec3(vec2(dot(on_card, right), dot(on_card, up)) / (half_size * range), t);
}

#endif
