// Procedural grass blades, drawn from GrassGpuField's indirect MultiMeshes
// (see GrassField.cs). A compute pass culls the blades and works each
// survivor out once (grass_blade.gdshaderinc: terrain height, shape, colour,
// wind, LOD thinning); this shader unpacks the result and builds the blade.
shader_type spatial;
// NEAR_FADE_COVERAGE: GrassField.NearFadeCoverage compiles a second shader
// from this code with it defined (key 7). Writing ALPHA puts that variant in
// Godot's alpha pass; depth_prepass_alpha keeps its depth prepass and shadows
// (docs/perf/2026-10-16-blade-alpha-to-coverage). Keep both lists the same
// but for those two modes.
// BENCH_UNSHADED: GrassBench's breakdown draws the blades unshaded (their
// colour only, no lighting), leaving the geometry, depth prepass and raster.
// The BENCH_NO_* defines (here and in grass_shading.gdshaderinc) each drop
// one shading term for the breakdown; none of them is set in the game.
// BENCH_NO_RECEIVED_SHADOWS: the blades receive no shadows (they still cast).
// BENCH_NO_DISCARD: every blade drawn opaque, without the near fade (no dither
// discard, no MSAA coverage, so no alpha pass and no prepass alpha test): the
// most a discard-free draw for fully visible blades could save (docs/todo.md G-T1).
#ifdef BENCH_NO_DISCARD
#undef NEAR_FADE_COVERAGE
#endif
#ifdef BENCH_UNSHADED
#ifdef NEAR_FADE_COVERAGE
render_mode unshaded, cull_disabled, world_vertex_coords, alpha_to_coverage, depth_prepass_alpha;
#else
render_mode unshaded, cull_disabled, world_vertex_coords;
#endif
#else
#ifdef NEAR_FADE_COVERAGE
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx, alpha_to_coverage, depth_prepass_alpha;
#else
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx;
#endif
#endif
#ifdef BENCH_NO_RECEIVED_SHADOWS
render_mode shadows_disabled;
#endif

// The blade shading views show the blade's colour as it is: the compute pass
// writes the view's colour there (blade_view).
#define DEBUG_VIEW_BLADE_COLOR v_tip_color
// The glints view: the blade's glint factor, without the strength.
#define DEBUG_VIEW_GLINT (v_glint / max(glint_strength, 1e-6))
#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"
#include "res://shaders/grass_shading.gdshaderinc"
#include "res://shaders/grass_blade.gdshaderinc"
#include "res://shaders/haze.gdshaderinc"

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
// geometry's width axis turns: lean, wind and the shading keep the blade's own
// facing, so its lit side stays fixed in the world (and blades near edge-on
// glint at grazing angles, docs/perf/2026-10-17-blade-normal-own-facing).
uniform float view_thicken : hint_range(0.0, 1.0, 0.05) = 0.5;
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

group_uniforms blade_colour;
// A random dry_tip_share of the blades brown from partway up (dry_tip_start
// +- 0.12 of the height, over dry_tip_blend), dry_tips the strength. They fade
// out with the distance filter (v_far), before the blades end, so the far
// ground needs no matching tint. tall_dry is in grass_blade.gdshaderinc.
uniform float dry_tips : hint_range(0.0, 1.0, 0.05) = 0.0;
uniform float dry_tip_share : hint_range(0.0, 1.0, 0.05) = 0.3;
uniform float dry_tip_start : hint_range(0.2, 0.9, 0.01) = 0.7;
uniform float dry_tip_blend : hint_range(0.02, 0.5, 0.01) = 0.2;

group_uniforms blade_shading;
// Highlights stretched along the blade (parallel veins), as streaks.
uniform float blade_anisotropy : hint_range(-1.0, 1.0) = 0.6;

group_uniforms;

// Varyings are grouped into vectors (each varying takes a whole slot, and
// Metal allows 31; see CLAUDE.md) and named through the defines below.
varying vec4 v_root_color_height;
varying vec4 v_tip_color_sheen;
varying vec4 v_blade_normal_far;
varying vec4 v_flat_normal_dist;
varying vec4 v_field_normal_glint;
varying flat vec3 v_dither_keep_roll;
#define v_root_color v_root_color_height.xyz
#define v_height v_root_color_height.w
#define v_tip_color v_tip_color_sheen.xyz
#define v_sheen v_tip_color_sheen.w
#define v_blade_normal v_blade_normal_far.xyz
#define v_far v_blade_normal_far.w
// The flat blade's normal (front face): the back face mirrors v_blade_normal across the blade.
#define v_flat_normal v_flat_normal_dist.xyz
#define v_dist v_flat_normal_dist.w
#define v_field_normal v_field_normal_glint.xyz
// The sun's glints past the specular fade (glints.gdshaderinc), for light().
#define v_glint v_field_normal_glint.w
// Share of the blade's pixels drawn (near_fade_dither); 1 for most blades.
#define v_dither_keep v_dither_keep_roll.x
// The blade's random (GrassBlade.roll), for the dry tips.
#define v_roll v_dither_keep_roll.y
// The sun the clouds let through at the blade's root (cloud_sun), one read per
// blade: a cloud's shadow edge is metres wide, a blade centimetres.
#define v_blade_cloud_sun v_dither_keep_roll.z
varying vec4 v_depth_sun;
// Metres below the top of the surrounding grass (negative above it).
#define v_depth v_depth_sun.x
// The sun's specular (canopy_specular_terms) and forward scatter
// (canopy_forward_scatter), per vertex for light() (GRASS_LIGHT_SUN).
#define v_sun_shine v_depth_sun.yz
#define v_sun_scatter v_depth_sun.w

// The blade normal n facing the viewer: the back face negates only the flat
// part, so the rounding still tilts each edge outwards and the blade looks
// convex from both sides.
vec3 blade_face_normal(vec3 n, vec3 flat_normal, bool front) {
	vec3 f = normalize(flat_normal);
	return front ? n : n - 2.0 * dot(n, f) * f;
}

void vertex() {
	// GrassGpuField culled the blades and worked each survivor out once
	// (grass_blade, in a compute shader); the instance carries the result.
	GrassBlade b = grass_blade_unpack(MODEL_MATRIX, COLOR, INSTANCE_CUSTOM);
	float dist = length(b.root.xz - player_position.xz);
	v_dither_keep = b.dither_keep;
	v_roll = b.roll;
	v_blade_cloud_sun = cloud_sun(b.root);
	// Glints take over from the specular as it fades (glints.gdshaderinc).
	v_glint = 0.0;
#ifndef BENCH_NO_GLINTS
	float glint_share = smoothstep(specular_fade_start, specular_fade_end, dist) * b.dither_keep;
	if (glint_strength > 0.0 && glint_share > 0.0) {
		v_glint = glint_blade(b.roll, instance_density * density_fraction(dist), TIME) * glint_strength * glint_share;
	}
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
	// Shaded by its own facing (see view_thicken). The turned axis stays
	// on the own axis's side, so UV.x edges keep their tilt.
	vec3 flat_n = normalize(cross(own_side, along));
	vec3 blade_n = normalize(flat_n + own_side * (UV.x - 0.5) * 2.0 * normal_rounding);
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

	// The sun's strand shine and forward scatter, per vertex: smooth along
	// a blade (its long axis and the half vector) and nearly so across it
	// (the shine's narrow axis is the blade's flat width axis). Vertex work
	// doesn't grow with the MSAA invocations, as the lighting per sample does
	// (docs/perf/2026-10-22-strand-shine-per-vertex). As fragment() and
	// grass_shading, but at the vertex.
	v_sun_shine = vec2(0.0);
	v_sun_scatter = 1.0;
#ifndef BENCH_UNSHADED
	if (!shadow_pass) {
		vec3 view = normalize(CAMERA_POSITION_WORLD - VERTEX);
		// FRONT_FACING: the drawn blade (its turned width axis) faces the eye.
		bool front = dot(cross(side, along), view) > 0.0;
		vec3 plant_n = blade_face_normal(blade_n, flat_n, front);
		float far = v_far;
		vec3 n = normalize(mix(plant_n, b.field_normal, mix(ground_normal_blend, far_normal_blend, far)));
		float roughness = mix(blade_roughness, far_roughness, far);
#ifdef BENCH_NO_ANISOTROPY
		float anisotropy = 0.0;
#else
		float anisotropy = blade_anisotropy * (1.0 - far);
#endif
		if (roughness > 0.0) {
			v_sun_shine = canopy_specular_terms(n, sun_direction, view, roughness, vec3(0.0, 1.0, 0.0), flat_n, anisotropy);
		}
		v_sun_scatter = canopy_forward_scatter(view, sun_direction);
	}
#endif

	// Radius view (Ctrl+H, GrassGpuField marks it with a negative width): the blade is
	// drawn as an upright line from its root, as tall as its culling sphere's radius
	// (b.height), a few pixels wide at any distance.
	if (b.width < 0.0) {
		float view_depth = max(-(VIEW_MATRIX * vec4(b.root, 1.0)).z, 0.05);
		float line_width = 0.003 * view_depth + 0.004;
		VERTEX = b.root + vec3(0.0, t * b.height, 0.0) + INV_VIEW_MATRIX[0].xyz * (UV.x - 0.5) * line_width;
		NORMAL = INV_VIEW_MATRIX[2].xyz;
		v_blade_normal = NORMAL;
		v_flat_normal = NORMAL;
		v_depth = 0.0;
	}
}

void fragment() {
#ifdef NEAR_FADE_COVERAGE
	// The share of MSAA samples covered: a see-through blade (none without MSAA).
	ALPHA = v_dither_keep;
#elif !defined(BENCH_NO_DISCARD)
	// Interleaved gradient noise (Jimenez 2014): an even screen-space threshold in [0, 1).
	if (v_dither_keep < 1.0 && v_dither_keep <= fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))))) {
		discard;
	}
#endif
	float t = grass_height_fraction(v_height);
	vec3 col = grass_plant_gradient(v_root_color, v_tip_color, t);
	// Not in the blade shading views: they show the compute pass's colours.
	if (dry_tips > 0.0 && blade_view == 0) {
		// Whether the blade is dry, where its tip starts and its brightness: three draws from one roll.
		float start = dry_tip_start + 0.24 * (fract(v_roll * 13.0) - 0.5);
		float dry = step(1.0 - dry_tip_share, v_roll) * smoothstep(start, start + dry_tip_blend, t) * (1.0 - v_far);
		col = mix(col, MEADOW_DRY * (0.85 + 0.3 * fract(v_roll * 7.0)), dry * dry_tips);
	}
	col *= grass_sheen_factor(v_sheen, t);
#ifdef BENCH_UNSHADED
	ALBEDO = col;
#else

	vec3 bn = blade_face_normal(v_blade_normal, v_flat_normal, FRONT_FACING);
	vec3 view = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
	GrassShading s = grass_shading(grass_light_at_depth(v_depth), bn, v_field_normal, v_far, view, blade_roughness, vec3(1.0), v_dist);
	// A blade dithering in shines in step: a full-strength glint on a few
	// pixels made the fade obvious (f0 goes with SPECULAR squared).
	s.specular *= v_dither_keep;
	GRASS_SHADING_OUTPUT(s, col);
	v_cloud_sun = v_blade_cloud_sun;
#ifndef BENCH_NO_ANISOTROPY
	// Only for our light() (canopy_light, along the blade): Godot's ANISOTROPY
	// would add tangent interpolants and a bent-normal sky reflection, faint
	// at this f0 (docs/perf/2026-10-22-anisotropy-from-normal).
	v_light_anisotropy = blade_anisotropy * (1.0 - v_far);
#endif
#ifndef DEBUG_VIEW
	FOG = scene_haze(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD.y);
#endif
	DEBUG_VIEW_FRAGMENT(s.plant_normal);
#endif
}

void light() {
#ifdef BENCH_NO_GLINTS
	GRASS_LIGHT_SUN(grass_sun_through(v_depth), 0.0, v_flat_normal, true, v_sun_shine, v_sun_scatter);
#else
	GRASS_LIGHT_SUN(grass_sun_through(v_depth), v_glint, v_flat_normal, true, v_sun_shine, v_sun_scatter);
#endif
}
