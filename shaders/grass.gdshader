// Procedural grass blades, instanced via MultiMesh chunks (see GrassField.cs).
//
// Each instance only carries its XZ position and a density rank; everything
// else (terrain height, shape, colour, wind, LOD thinning) is derived here,
// the world data mostly fetched (world_data.gdshaderinc).
// GPU_DRIVEN: GrassField.GpuDriven compiles a variant with it defined
// (ShaderVariants) that draws GrassGpuField's instances instead: the
// per-blade work (grass_blade.gdshaderinc) already done once per blade.
shader_type spatial;
// NEAR_FADE_COVERAGE: GrassField.NearFadeCoverage compiles a second shader
// from this code with it defined (key 7). Writing ALPHA puts that variant in
// Godot's alpha pass; depth_prepass_alpha keeps its depth prepass and shadows
// (docs/perf/2026-10-16-blade-alpha-to-coverage). Keep both lists the same
// but for those two modes.
#ifdef NEAR_FADE_COVERAGE
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx, alpha_to_coverage, depth_prepass_alpha;
#else
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx;
#endif

// Split shading: light() takes the diffuse N.L from the blade's own normal
// (v_diffuse_normal), the rest from the turned one (NORMAL).
#define GRASS_DIFFUSE_NORMAL (blade_shading == 2 ? v_diffuse_normal : NORMAL)

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"
#include "res://shaders/grass_shading.gdshaderinc"
#include "res://shaders/grass_blade.gdshaderinc"

group_uniforms blade;
// More blade uniforms (height, width, lean, near fade) and the clumping ones
// are in grass_blade.gdshaderinc: the per-blade work there needs them.
// Width profile (1 - t)^blade_taper from root (t = 0) to tip (t = 1):
// below 1 keeps the blade full through the middle, 1 is a straight
// triangle, above 1 a needle.
uniform float blade_taper : hint_range(0.1, 3.0) = 0.4;
uniform float normal_rounding = 0.6;
// Blades seen edge-on turn their width toward the camera by up to this share
// (view-space thickening), so they never go paper-thin and shimmer. Only the
// width axis turns: lean and wind keep the blade's own facing.
uniform float view_thicken : hint_range(0.0, 1.0, 0.05) = 0.5;
// Which facing the blade is shaded by. turned: the normal turns with the
// geometry, so the lit side follows the camera. own: the blade's own facing,
// lit and dark sides fixed in the world, and edge-on blades glint (fuzz, rim,
// specular at grazing angles over the widened blade). split: lit and dark
// (diffuse N.L, light through) by its own facing, the view-dependent terms
// (fuzz, rim, specular) by the turned surface.
uniform int blade_shading : hint_enum("turned", "own", "split") = 0;
// Blades narrower on screen than quad_width_px pixels lose their taper and
// become strips of the same area (Jahrmann & Wimmer's width correction), so
// far blades never end in sub-pixel tips that flicker; fully a strip below
// quad_width_px, untouched above quad_width_px + quad_width_span.
// Off by default: in a first test it added flicker after view_thicken
// (docs/visual/2026-10-14-pixel-width-strips); on for a second look.
// The blade mesh ends in a single tip vertex (GrassBladeMesh), so strips
// keep a pointed last segment.
uniform bool width_strips = false;
uniform float quad_width_px : hint_range(0.0, 8.0, 0.1) = 1.0;
uniform float quad_width_span : hint_range(0.1, 8.0, 0.1) = 2.0;

group_uniforms blade_shading;
// Highlights stretched along the blade (parallel veins), as streaks.
uniform float blade_anisotropy : hint_range(-1.0, 1.0) = 0.6;

group_uniforms;

varying float v_height;
varying vec3 v_root_color;
varying vec3 v_tip_color;
varying float v_sheen;
varying vec3 v_blade_normal;
// The flat blade's normal (front face): the back face mirrors v_blade_normal across the blade.
varying vec3 v_flat_normal;
// Split shading, fragment to light(): the diffuse normal (view space).
varying vec3 v_diffuse_normal;
varying vec3 v_field_normal;
varying float v_far;
varying float v_dist;
// Metres below the top of the surrounding grass (negative above it).
varying float v_depth;
// Share of the blade's pixels drawn (near_fade_dither); 1 for most blades.
varying flat float v_dither_keep;

#ifndef GPU_DRIVEN
// World cell of this chunk, set per chunk by GrassField.cs.
instance uniform ivec2 chunk_cell;
#endif

void vertex() {
#ifdef GPU_DRIVEN
	// GrassGpuField culled the blades and worked each survivor out once
	// (grass_blade, in a compute shader); the instance carries the result.
	GrassBlade b = grass_blade_unpack(MODEL_MATRIX, COLOR, INSTANCE_CUSTOM);
	float dist = length(b.root.xz - player_position.xz);
	v_dither_keep = b.dither_keep;
	{
#else
	vec3 origin = MODEL_MATRIX[3].xyz;
	ivec2 seed = grass_seed(chunk_cell, int(INSTANCE_CUSTOM.g));
	float rank = INSTANCE_CUSTOM.r;

	origin.xz += grass_scatter(seed, rank);
	float dist = length(origin.xz - player_position.xz);

	// A thinned-out blade collapses to a point (zero-area triangles, nothing
	// rasterised) before any of the costly work in grass_blade. ('return' is
	// not allowed in vertex().)
	float dither_keep;
	float lod = grass_blade_lod(rank, dist, dither_keep);
	v_dither_keep = dither_keep;
	float keep = lod * grass_shadow_keep(seed, dist, PROJECTION_MATRIX);
	if (keep <= 0.0) {
		VERTEX = origin;
	} else {
		GrassBlade b = grass_blade(origin, seed, keep, dist, dither_keep);
#endif
		vec3 facing = vec3(b.facing.x, 0.0, b.facing.y);
		vec3 side = vec3(facing.z, 0.0, -facing.x);
		// The blade's own width axis, before view_thicken turns it.
		vec3 own_side = side;

		// Not in shadow passes: shadows keep the real blade.
		bool shadow_pass = is_shadow_pass(PROJECTION_MATRIX);
		if (!shadow_pass) {
			vec2 to_eye = normalize(CAMERA_POSITION_WORLD.xz - b.root.xz + vec2(1e-5, 0.0));
			float edge_on = abs(dot(side.xz, to_eye));
			vec2 across = vec2(-to_eye.y, to_eye.x);
			across *= dot(across, side.xz) < 0.0 ? -1.0 : 1.0;
			side.xz = normalize(mix(side.xz, across, view_thicken * smoothstep(0.5, 1.0, edge_on)));
		}

		float t = UV.y;
		float taper = pow(1.0 - t, blade_taper);
		if (width_strips && !shadow_pass) {
			float view_depth = max(-(VIEW_MATRIX * vec4(b.root, 1.0)).z, 0.05);
			// abs: the projection flips y on some backends.
			float pixels = b.width * abs(PROJECTION_MATRIX[1][1]) * 0.5 * VIEWPORT_SIZE.y / view_depth;
			float strip = 1.0 - clamp((pixels - quad_width_px) / quad_width_span, 0.0, 1.0);
			// The mean of (1 - t)^taper over the blade: the strip keeps the area
			// (bar the pointed last segment: the mesh has one tip vertex).
			taper = mix(taper, 1.0 / (blade_taper + 1.0), strip);
		}
		VERTEX = grass_bent_point(b.root, b.height, b.bend, t) + side * (UV.x - 0.5) * b.width * taper;

		vec3 along = normalize(grass_bent_tangent(b.bend, t));
		// Lit and dark by light_side, the view-dependent terms by view_side
		// (see blade_shading). The turned axis stays on the own axis's side,
		// so UV.x edges keep their tilt either way.
		vec3 light_side = blade_shading == 0 ? side : own_side;
		vec3 view_side = blade_shading == 1 ? own_side : side;
		vec3 flat_n = normalize(cross(light_side, along));
		TANGENT = along;
		BINORMAL = view_side;
		vec3 blade_n = normalize(flat_n + light_side * (UV.x - 0.5) * 2.0 * normal_rounding);
		v_blade_normal = blade_n;
		v_flat_normal = flat_n;
		v_field_normal = b.field_normal;
		v_far = grass_far(dist);
		v_dist = dist;
		NORMAL = blade_n;

		v_tip_color = b.tip_color;
		v_root_color = b.root_color;
		v_height = t;
		v_depth = b.canopy - t * b.height;
		v_sheen = b.sheen;
	}
}

// The blade normal n facing the viewer: the back face negates only the flat
// part, so the rounding still tilts each edge outwards and the blade looks
// convex from both sides.
vec3 blade_face_normal(vec3 n, vec3 flat_normal, bool front) {
	vec3 f = normalize(flat_normal);
	return front ? n : n - 2.0 * dot(n, f) * f;
}

void fragment() {
#ifdef NEAR_FADE_COVERAGE
	// The share of MSAA samples covered: a see-through blade (none without MSAA).
	ALPHA = v_dither_keep;
#else
	// Interleaved gradient noise (Jimenez 2014): an even screen-space threshold in [0, 1).
	if (v_dither_keep < 1.0 && v_dither_keep <= fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))))) {
		discard;
	}
#endif
	float t = grass_height_fraction(v_height);
	vec3 col = mix(v_root_color, v_tip_color, smoothstep(-0.15, 0.7, t));
	// Gusts flatten blades and expose their lighter sides: visible waves.
	col *= 1.0 + v_sheen * wind_sheen * t;

	vec3 bn = blade_face_normal(v_blade_normal, v_flat_normal, FRONT_FACING);
	vec3 view = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
	GrassLight light = grass_light_at_depth(v_depth);
	GrassShading s = grass_shading(light, bn, v_field_normal, v_far, view, blade_roughness, vec3(1.0), v_dist);
	if (blade_shading == 2) {
		// Lit and dark (and the light through, by s.plant_normal) by the own
		// facing; NORMAL and the fuzz by the turned surface.
		// The turned blade's normal, rebuilt from its frame (BINORMAL is
		// view_side, all varyings are taken).
		vec3 view_flat = (INV_VIEW_MATRIX * vec4(normalize(cross(BINORMAL, TANGENT)), 0.0)).xyz;
		vec3 view_bn = (INV_VIEW_MATRIX * vec4(normalize(BINORMAL), 0.0)).xyz;
		vec3 vn = normalize(view_flat + view_bn * (UV.x - 0.5) * 2.0 * normal_rounding);
		vn = blade_face_normal(vn, view_flat, FRONT_FACING);
		GrassShading seen = grass_shading(light, vn, v_field_normal, v_far, view, blade_roughness, vec3(1.0), v_dist);
		v_diffuse_normal = normalize((VIEW_MATRIX * vec4(s.normal, 0.0)).xyz);
		s.normal = seen.normal;
		s.emission = seen.emission;
	}
	// A blade dithering in shines in step: a full-strength glint on a few
	// pixels made the fade obvious (f0 goes with SPECULAR squared).
	s.specular *= v_dither_keep;
	GRASS_SHADING_OUTPUT(s, col);
	ANISOTROPY = blade_anisotropy * (1.0 - v_far);
	// For light(): Godot's anisotropy frame (the default flow) and amount.
	v_aniso_tangent = normalize(TANGENT);
	v_aniso_binormal = normalize(BINORMAL);
	v_light.z = ANISOTROPY;
	DEBUG_VIEW_FRAGMENT(s.plant_normal);
}

void light() {
	GRASS_LIGHT(grass_sun_through(v_depth));
}
