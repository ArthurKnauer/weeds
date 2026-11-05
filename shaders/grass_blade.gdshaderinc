// The work done once per grass blade: where it stands, how tall and wide it
// grows, which way it faces and bends, its colours and its LOD thinning.
// The GPU-driven field (GrassGpuField.cs) runs it once per blade in a
// compute shader (grass_cull.glsl.gdshaderinc, which includes this file
// through GdShaderGlsl.cs) and hands the result to grass.gdshader in the
// instance data (grass_blade_pack / grass_blade_unpack). grass.gdshader
// includes it too, for the uniforms and the unpacking. Keep it free of
// stage built-ins other than TIME, so both can compile it.
// Requires world.gdshaderinc, world_data.gdshaderinc, meadow.gdshaderinc and
// grass_common.gdshaderinc first.
#ifndef GRASS_BLADE_GDSHADERINC
#define GRASS_BLADE_GDSHADERINC

#include "res://shaders/pitch.gdshaderinc"

group_uniforms blade;
// blade_height: a global in grass_canopy.gdshaderinc (the ground needs it too).
uniform float blade_height_variation : hint_range(0.0, 0.9) = 0.35;
uniform float blade_width = 0.035;
// Width follows the blade's height as (height / blade_height)^this: short
// blades are narrower, tall ones wider. 0 keeps every blade blade_width wide,
// 1 keeps the blade's shape whatever its height. The distance shrink before
// culling is left out: fading blades keep their width.
uniform float width_follows_height : hint_range(0.0, 1.0, 0.05) = 0.5;
uniform float blade_lean = 0.35;
// Postures: some blades stand upright, some flop over (grass_painter). The
// lean is scaled by 0.2 + 2.4 q^2 for a uniform random q: mean 1, so the
// field leans as much on average, but about 40 % of the blades get under
// 0.6x and 18 % over 1.8x. lean_spread blends from the even lean (0) to
// that; grass_bend clamps the flopped ones.
uniform float lean_spread : hint_range(0.0, 1.0, 0.05) = 0.5;
// Blades that only the near density boost adds fade out by dropping pixels
// (a screen-space dither, or MSAA coverage with NEAR_FADE_COVERAGE) at full
// height instead of shrinking, so nothing visibly grows as you walk. Other
// thinning still shrinks.
uniform bool near_fade_dither = true;
// In gusts blades turn their flat face into the wind, as real blades twist
// and fold over their face instead of bending edge-on (GodotGrass): patches
// turn alike and change brightness through the real normals. wind_twist is
// the share of the turn in a full gust (gust^2 x strength 0.6), following
// the slow travelling gusts, not the flutter, so blades don't spin back and
// forth; the target is the wind's axis, so each blade turns the same way
// every gust.
// view_thicken still turns edge-on blades' width toward the camera, from
// the turned facing, and the two fight: a blade the turn sweeps through
// edge-on flips its face (docs/visual/2026-10-18-wind-fold). Off by default
// (key 4); a shading-only fold was tried instead and dropped
// (docs/discarded.md).
uniform bool wind_turn = false;
uniform float wind_twist : hint_range(0.0, 1.0, 0.05) = 0.5;

group_uniforms clumping;
// Grass grows in tufts: the blades nearest one jittered point per cell of
// clump_size metres (a Voronoi cell, grass_tuft) share traits. Heights vary
// by up to +-40 % x clump_height per tuft; clump_facing turns blades to face
// out from the tuft's centre; clump_splay leans them outward; clump_color
// gives each tuft its own tip colour; clump_stiffness spreads how far the
// wind bends each tuft (1 +- clump_stiffness), so tufts sway as units (softer
// ones further and slower).
// Off: blades ignore tufts and skip the tuft lookup (GrassField.Tufts, key 9).
uniform bool tufts = true;
uniform float clump_size : hint_range(0.1, 3.0, 0.05) = 0.6;
uniform float clump_height : hint_range(0.0, 1.0, 0.05) = 0.5;
uniform float clump_facing : hint_range(0.0, 1.0, 0.05) = 0.6;
uniform float clump_splay : hint_range(0.0, 1.0, 0.05) = 0.25;
uniform float clump_color : hint_range(0.0, 1.0, 0.05) = 0.5;
uniform float clump_stiffness : hint_range(0.0, 0.9, 0.05) = 0.6;

group_uniforms blade_colour;
// The tallest blades are flowering stems gone to seed: paler, straw-coloured.
// A blade standing tall_dry_from times its canopy's height or more takes up
// to tall_dry of extra dryness in its tip colour (full by 0.35 above that),
// so the meadow palette and tone stay in charge. Tall tufts pale together.
// The dry tips per blade are in grass.gdshader.
uniform float tall_dry : hint_range(0.0, 1.0, 0.05) = 0.0;
uniform float tall_dry_from : hint_range(1.0, 1.6, 0.01) = 1.15;

group_uniforms;

// The blade shading views (ShadingView) set this to one of the BLADE_VIEW_*
// values, which give blades their view colour (grass_blade_view_color) as
// their colours; 0 is the scene.
uniform int blade_view = 0;
// blade_view's values: the order of ShadingView.BladeViewDefines, from 1.
const int BLADE_VIEW_TUFTS = 1;           // DEBUG_VIEW_TUFTS
const int BLADE_VIEW_TUFT_STIFFNESS = 2;  // DEBUG_VIEW_TUFT_STIFFNESS
const int BLADE_VIEW_SWAY_FREQUENCY = 3;  // DEBUG_VIEW_SWAY_FREQUENCY
const int BLADE_VIEW_BEND = 4;            // DEBUG_VIEW_BEND

// The tuft a blade at world_xz belongs to: xy the world position of its
// centre (the nearest of one jittered point per clump_size cell), z a random
// value per tuft; cell its grid cell. Searches only the 2 x 2 cells whose
// middles are nearest the blade, not all 3 x 3 around it: a centre jittered
// far into a farther cell is missed, which moves 0.9 % of blades, all on
// tuft borders, to the neighbouring tuft (invisible), for less than half
// the cost.
vec3 grass_tuft(vec2 world_xz, out ivec2 cell) {
	vec2 p = world_xz / clump_size;
	ivec2 first = ivec2(floor(p - 0.5));
	float best = 1e9;
	vec2 centre = p;
	ivec2 best_cell = first;
	for (int y = 0; y < 2; y++) {
		for (int x = 0; x < 2; x++) {
			ivec2 cell = first + ivec2(x, y);
			uint bits = world_hash_bits(cell + ivec2(5113, -771)); // 16 bits per axis
			vec2 q = vec2(cell) + vec2(float(bits & 65535u), float(bits >> 16u)) * (1.0 / 65536.0);
			float d = dot(q - p, q - p);
			if (d < best) {
				best = d;
				centre = q;
				best_cell = cell;
			}
		}
	}
	cell = best_cell;
	return vec3(centre * clump_size, world_hash(best_cell + ivec2(77, 1999)));
}

// How far the wind bends a tuft's blades (grass_bend's softness), from the
// tuft's random: 1 +- clump_stiffness. Not tuft_random itself: taller tufts
// would always be softer.
float grass_tuft_softness(float tuft_random) {
	return mix(1.0 - clump_stiffness, 1.0 + clump_stiffness, fract(tuft_random * 61.0));
}

// A blade view's colour (display values, 0..1). Tufts: a hue per tuft cell,
// 40 degrees apart, from (x mod 3, y mod 3) of its grid cell, so tufts from
// neighbouring cells never share one; grey without tufts. Tuft stiffness:
// the blade's stiffness on a fixed scale over clump_stiffness's whole range
// (softness 1.9 .. 0.1): black the softest possible, 0.5 grey as wind_bend
// alone (all blades at spread 0 or without tufts), white the stiffest. Sway
// frequency: the blade's over sway_frequency (frequency, log2 of it): black
// a quarter of it or less, 0.5 grey equal, white 4 x or more. Bend: the bend
// as drawn over GRASS_BEND_MAX, the room a stronger wind still has: black
// upright to white at 0.9 of it, pink at 0.95, red at the limit.
vec3 grass_blade_view_color(int view, ivec2 cell, float softness, bool tufted, float frequency, vec2 bend) {
	if (view == BLADE_VIEW_BEND) {
		float u = length(bend) / GRASS_BEND_MAX;
		if (u < 0.9) {
			return vec3(u / 0.9);
		}
		const vec3 PINK = vec3(1.0, 0.55, 0.7);
		float w = clamp((u - 0.9) / 0.1, 0.0, 1.0);
		return w < 0.5 ? mix(vec3(1.0), PINK, w * 2.0) : mix(PINK, vec3(1.0, 0.0, 0.0), w * 2.0 - 1.0);
	}
	if (view == BLADE_VIEW_SWAY_FREQUENCY) {
		return vec3(clamp(0.5 + log2(frequency) * 0.25, 0.0, 1.0));
	}
	if (view == BLADE_VIEW_TUFT_STIFFNESS) {
		return vec3(clamp(0.5 - (softness - 1.0) / 1.8, 0.0, 1.0));
	}
	if (!tufted) {
		return vec3(0.5);
	}
	ivec2 m = cell - 3 * ivec2(floor(vec2(cell) / 3.0)); // % is undefined for negative ints
	float hue = float(m.x + 3 * m.y) / 9.0;
	return clamp(abs(fract(hue + vec3(0.0, 2.0, 1.0) / 3.0) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
}

// Distance thinning of a blade with this rank at dist from the player: 1 for
// blades the LOD keeps, shrinking to 0 just before one is culled, and the
// survivors widen to keep the field looking full (grass_blade). dither_keep
// returns the share of its pixels drawn: below 1 only for blades that just the
// near density boost adds (near_fade_dither), which keep their full height.
float grass_blade_lod(float rank, float dist, out float dither_keep) {
	float frac = density_fraction(dist);
	float lod = lod_keep(rank, frac, dist);
	dither_keep = 1.0;
	// With the dither, the near boost changes no blade's height: blades the base
	// density keeps take their base height, the ones only the boost adds dither out.
	if (near_fade_dither && lod > 0.0) {
		float base_keep = lod_keep(rank, density_base(dist) / lod_near_multiplier, dist);
		if (base_keep > 0.0) {
			lod = base_keep;
		} else {
			// Its window ends at frac = 1 (lod_keep's does not for ranks above 0.7), so up
			// close every blade is solid; it still reaches 0 where the LOD may drop it.
			dither_keep = clamp((frac - rank) / max(min(frac * 0.3, 1.0 - rank), 1e-4), 0.0, 1.0);
			lod = 1.0;
		}
	}
	return lod;
}

// One blade, everything about it that does not depend on the vertex or the
// camera. In grass_blade_pack's order.
struct GrassBlade {
	vec3 root;          // scene position of the root, on the terrain
	float height;       // drawn height (m): grown x keep
	float width;        // full width at the root (m)
	vec2 facing;        // unit xz the blade faces (its width runs across it)
	vec2 bend;          // tip displacement in units of the height
	float canopy;       // height of the surrounding grass (m), for the canopy depth
	vec3 field_normal;  // smooth normal of the grass surface: the ground's
	float sheen;        // gust sheen around its mean (wind_sheen_term)
	vec3 tip_color;
	vec3 root_color;
	float dither_keep;  // share of its pixels drawn (grass_blade_lod)
	float roll;         // a random in [0, 1) for the pixel shader (dry tips), in 1/256 steps
	bool cut;           // cut by the scythe (GrassCutMap): stubble, flat on top (no taper)
};

// The soccer pitch is mown to 20-30 cm; leave meadow tufts outside it.
float pitch_grass_height(vec2 scene_xz, float grown, float random_height) {
    return pitch_mown_height(scene_xz + world_origin, grown, random_height);
}

// A blade's grown height (m): its canopy's, varied by its own random r0 and its
// tuft's (tuft_z, 0.5 neutral). Taller and shorter tufts stand out of the canopy.
float grass_grown(float canopy, float r0, float tuft_z) {
	return canopy * (1.0 + (r0 - 0.5) * 2.0 * blade_height_variation)
			* (1.0 + (tuft_z - 0.5) * 0.8 * clump_height);
}

// A blade's full width at the root (m), from its grown height and random r1.
// Widened against the base density only: the extra near blades stay thin.
float grass_width(float grown, float r1, float dist) {
	return blade_width * mix(0.7, 1.3, r1) * min(inversesqrt(density_base(dist)), max_widen)
			* pow(grown / max(blade_height, 1e-3), width_follows_height);
}

// A blade's grown height (m) without working it out, its tuft taken as the tallest
// (grass_blade_reach; the segment tier, grass_cull).
float grass_blade_grown(vec2 scene_xz, WorldSample world, ivec2 seed) {
	float canopy = blade_height * grass_height_noise(scene_xz, meadow_dryness_of(world.dryness_noise));
	return pitch_grass_height(scene_xz, grass_grown(canopy, grass_randoms(seed).x, tufts ? 1.0 : 0.5), grass_randoms(seed).x);
}

// grass_blade_reach from the blade's grass_blade_grown.
float grass_blade_reach_of(float grown, ivec2 seed, float keep, float dist) {
	return grown * keep + 0.5 * grass_width(grown, grass_randoms(seed).y, dist) + 0.02;
}

// Farthest any point of the blade grass_blade would build gets from its root (m),
// without working it out: the culling sphere's radius (grass_cull). The bend keeps
// the stem's length, so the stem stays within its height; the width adds half of
// itself. The tuft is taken as the tallest (its Voronoi search costs too much here).
float grass_blade_reach(vec2 scene_xz, WorldSample world, ivec2 seed, float keep, float dist) {
	return grass_blade_reach_of(grass_blade_grown(scene_xz, world, seed), seed, keep, dist);
}

// The blade standing at origin (scene xz after grass_scatter; y is replaced by
// the terrain height), seed its randoms, keep its thinning (grass_blade_lod,
// times 0 or 1 in shadow passes that drop it), dist its distance from the player.
GrassBlade grass_blade(vec3 origin, ivec2 seed, float keep, float dist, float dither_keep) {
	GrassBlade b;
	vec3 r = grass_randoms(seed);
	float r0 = r.x, r1 = r.y, r2 = r.z;
	WorldSample world = world_sample(origin.xz);
	origin.y = world.height;

	float dryness = meadow_dryness_of(world.dryness_noise);
	float clump = world.clump;
	// The surrounding blades' height: they share the patch and dryness factors.
	float canopy = blade_height * grass_height_noise(origin.xz, dryness);
	// Tufts: z the tuft's random, 0.5 is neutral. Nothing about them fades with
	// distance: fading their shape turned and leaned the blades as you walked.
	float tufted = tufts ? 1.0 : 0.0;
	vec3 tuft = vec3(0.0, 0.0, 0.5);
	vec2 out_dir = vec2(0.0);
	ivec2 tuft_cell = ivec2(0);
	if (tufts) {
		vec2 world_xz = origin.xz + world_origin;
		tuft = grass_tuft(world_xz, tuft_cell);
		vec2 from_centre = world_xz - tuft.xy;
		out_dir = from_centre / max(length(from_centre), 1e-4);
	}
	// The canopy height stays the patch's (grass_grown).
	float grown = pitch_grass_height(origin.xz, grass_grown(canopy, r0, tuft.z), r0);
	canopy = min(canopy, pitch_grass_height(origin.xz, canopy, 0.5));
	float width = grass_width(grown, r1, dist);

	// Facing out from the tuft's centre (either side: blades are double-sided).
	float angle = r2 * TAU;
	vec2 own = vec2(sin(angle), cos(angle));
	vec2 out_facing = (dot(own, out_dir) < 0.0 ? -out_dir : out_dir) + own * (1.0 - tufted);
	vec2 facing_xz = normalize(mix(own, out_facing, clump_facing) + vec2(1e-5, 0.0));

	float gust;
	// Posture random: a new hash, as r1 sets width and colour.
	float posture = fract(r1 * 73.0 + r0 * 19.0);
	float own_lean = (0.4 + r1) * mix(1.0, 0.2 + 2.4 * posture * posture, lean_spread);
	vec2 lean = facing_xz * blade_lean * own_lean + out_dir * clump_splay;
	float softness = tufts ? grass_tuft_softness(tuft.z) : 1.0;
	b.bend = grass_bend(origin.xz, origin.y, grown, lean, r0, r1, softness, gust);

	b.root = origin;
	b.height = grown * keep;
	b.width = width;
	b.facing = facing_xz;
	b.canopy = canopy;
	b.cut = false;
	b.field_normal = world_slope_normal(world.slope);
	b.sheen = wind_sheen_term(gust * gust, wind_wave_detail(dist));
	if (wind_turn) {
		// Toward the wind's axis, on the side nearer the blade's own facing
		// (blades are double-sided). Not toward the bend: its flutter across
		// the wind decided the side for blades standing across the wind and
		// flipped them between two turned facings several times a second.
		vec2 wdir = wind_dir();
		vec2 target = dot(wdir, facing_xz) < 0.0 ? -wdir : wdir;
		b.facing = normalize(mix(facing_xz, target, wind_twist * smoothstep(0.0, 0.6, gust * gust * wind_strength)) + vec2(1e-5, 0.0));
	}
	// Per plant, so the palette (hue shifts are costly) is worked out per blade.
	vec3 meadow = meadow_variation(origin.xz);
	float above = smoothstep(tall_dry_from, tall_dry_from + 0.35, grown / max(canopy, 1e-3));
	b.tip_color = meadow_tip_color(max(dryness, min(dryness + tall_dry * above, 1.0)), mix(r1, tuft.z, clump_color * tufted) * 0.6 + clump * 0.4, meadow);
	b.root_color = grass_far_root(meadow_root_color(meadow), b.tip_color, dist);
	// On the pitch's markings: white, the root a shade darker as in the canopy's shadow.
	float marked = pitch_marking(origin.xz + world_origin, 0.0);
	if (marked > 0.0) {
		b.tip_color = PITCH_WHITE;
		b.root_color = grass_far_root(0.6 * PITCH_WHITE, PITCH_WHITE, dist);
	}
	if (blade_view != 0) {
		b.tip_color = grass_blade_view_color(blade_view, tuft_cell, softness, tufts,
				grass_sway_frequency_factor(grown, r0, r1, softness), b.bend);
		b.root_color = b.tip_color;
	}
	b.dither_keep = dither_keep;
	// A new hash of the blade's randoms (posture uses r1 * 73 + r0 * 19).
	b.roll = fract(r0 * 41.0 + r1 * 89.0 + r2 * 23.0);
	return b;
}

// A blade as the GPU-driven field's instance data: five vec4s, in the order
// of Godot's MultiMesh buffer with colour and custom data (three rows of the
// 3x4 transform, then COLOR, then INSTANCE_CUSTOM). Only plain floats: the
// renderer multiplies the transform by the node's (identity) matrix and
// COLOR by the vertex colour (white), which a bit-packed value would not
// survive. The transform's origin column is the root, as for any instance.
// The pack is full, so custom.a carries two values in one float:
// dither_keep (0 to 1) plus twice the roll in 1/256 steps (0, 2, ... 510).
// Float32 keeps dither_keep to ~3e-5 there.
void grass_blade_pack(GrassBlade b, out vec4 row0, out vec4 row1, out vec4 row2, out vec4 color, out vec4 custom) {
	// A cut blade's canopy is stored negative (a canopy is never below 0).
	row0 = vec4(b.facing.x, b.bend.y, b.cut ? -max(b.canopy, 1e-4) : b.canopy, b.root.x);
	row1 = vec4(b.facing.y, b.height, b.field_normal.x, b.root.y);
	row2 = vec4(b.bend.x, b.width, b.field_normal.z, b.root.z);
	color = vec4(b.tip_color, b.sheen);
	custom = vec4(b.root_color, b.dither_keep + 2.0 * floor(b.roll * 256.0));
}

// grass_blade_pack undone, from MODEL_MATRIX (the transposed rows), COLOR and INSTANCE_CUSTOM.
GrassBlade grass_blade_unpack(mat4 model, vec4 color, vec4 custom) {
	GrassBlade b;
	b.facing = vec2(model[0].x, model[0].y);
	b.bend = vec2(model[0].z, model[1].x);
	b.height = model[1].y;
	b.width = model[1].z;
	b.canopy = abs(model[2].x);
	b.cut = model[2].x < 0.0;
	// A unit vector pointing up: y follows from x and z.
	b.field_normal = vec3(model[2].y, sqrt(max(1.0 - model[2].y * model[2].y - model[2].z * model[2].z, 0.0)), model[2].z);
	b.root = model[3].xyz;
	b.tip_color = color.rgb;
	b.sheen = color.a;
	b.root_color = custom.rgb;
	float step256 = floor(custom.a * 0.5);
	b.dither_keep = custom.a - 2.0 * step256;
	b.roll = (step256 + 0.5) / 256.0;
	return b;
}

#endif
