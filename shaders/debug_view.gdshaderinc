// Shading debug views (key P, ShadingView.cs): one part of the shading at a
// time, on the plants and the ground. Each view is a variant of the shader
// compiled with one DEBUG_VIEW_* define (ShaderVariants); without one the
// macros below are empty, so the scene's own shaders are unchanged and cost
// nothing extra.
//
// Data views write their value as EMISSION and switch everything else off
// (no albedo, specular, rim, transmission or direct light), so Godot's lit
// result is the value alone; ShadingView's environment draws it as is (linear
// tonemap, no fog or glow). Light views keep part of the lighting: albedo
// white for the diffuse and the light through plants, black for the specular.
//
// Every shader that includes this ends fragment() with
// DEBUG_VIEW_FRAGMENT(plant normal) and passes its direct light through
// DEBUG_VIEW_LIGHT in light().
#ifndef DEBUG_VIEW_GDSHADERINC
#define DEBUG_VIEW_GDSHADERINC

#if defined(DEBUG_VIEW_ALBEDO) || defined(DEBUG_VIEW_NORMAL) || defined(DEBUG_VIEW_PLANT_NORMAL) || defined(DEBUG_VIEW_ROUGHNESS) || defined(DEBUG_VIEW_SPECULAR) || defined(DEBUG_VIEW_AO) || defined(DEBUG_VIEW_EMISSION) || defined(DEBUG_VIEW_GLINTS) || defined(DEBUG_VIEW_TUFTS) || defined(DEBUG_VIEW_TUFT_STIFFNESS) || defined(DEBUG_VIEW_SWAY_FREQUENCY) || defined(DEBUG_VIEW_BEND) || defined(DEBUG_VIEW_CLOUD_LIGHT) || defined(DEBUG_VIEW_CLOUD_SHADOW_DEPTH)
#define DEBUG_VIEW_DATA
#endif

#if defined(DEBUG_VIEW_DATA) || defined(DEBUG_VIEW_DIFFUSE_LIGHT) || defined(DEBUG_VIEW_SPECULAR_LIGHT) || defined(DEBUG_VIEW_TRANSMISSION)
#define DEBUG_VIEW
#endif

#ifdef DEBUG_VIEW_DATA
// A value in 0..1 as the same value on screen: Godot encodes the linear
// output as sRGB, so the value goes in decoded.
vec3 debug_view_raw(vec3 value) {
	vec3 c = clamp(value, 0.0, 1.0);
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

// A direction as colour: x red, y green, z blue, 0.5 for 0.
vec3 debug_view_direction(vec3 n) {
	return debug_view_raw(0.5 + 0.5 * normalize(n));
}
#endif

// The value a data view shows, from the fragment's outputs; plant_n: the
// plant's own world normal (the ground passes its normal).
#if defined(DEBUG_VIEW_ALBEDO)
#define DEBUG_VIEW_VALUE(plant_n) clamp(ALBEDO, 0.0, 1.0)
#elif defined(DEBUG_VIEW_NORMAL)
#define DEBUG_VIEW_VALUE(plant_n) debug_view_direction((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz)
#elif defined(DEBUG_VIEW_PLANT_NORMAL)
#define DEBUG_VIEW_VALUE(plant_n) debug_view_direction(plant_n)
#elif defined(DEBUG_VIEW_ROUGHNESS)
#define DEBUG_VIEW_VALUE(plant_n) debug_view_raw(vec3(ROUGHNESS))
#elif defined(DEBUG_VIEW_SPECULAR)
#define DEBUG_VIEW_VALUE(plant_n) debug_view_raw(vec3(SPECULAR))
#elif defined(DEBUG_VIEW_AO)
#define DEBUG_VIEW_VALUE(plant_n) debug_view_raw(vec3(AO))
#elif defined(DEBUG_VIEW_EMISSION)
#define DEBUG_VIEW_VALUE(plant_n) EMISSION
#elif defined(DEBUG_VIEW_GLINTS)
// Shaders with glints define DEBUG_VIEW_GLINT (their factor, mean 1); the rest black.
#ifndef DEBUG_VIEW_GLINT
#define DEBUG_VIEW_GLINT 0.0
#endif
#define DEBUG_VIEW_VALUE(plant_n) debug_view_raw(vec3(0.25 * (DEBUG_VIEW_GLINT)))
#elif defined(DEBUG_VIEW_TUFTS) || defined(DEBUG_VIEW_TUFT_STIFFNESS) || defined(DEBUG_VIEW_SWAY_FREQUENCY) || defined(DEBUG_VIEW_BEND)
// The grass defines DEBUG_VIEW_BLADE_COLOR (its blade view colours,
// grass_blade_view_color). The rest is dark grey, or dark blue in the grey
// scale views, where grey is a value.
#ifndef DEBUG_VIEW_BLADE_COLOR
#ifdef DEBUG_VIEW_TUFTS
#define DEBUG_VIEW_BLADE_COLOR vec3(0.2)
#else
#define DEBUG_VIEW_BLADE_COLOR vec3(0.05, 0.1, 0.3)
#endif
#endif
#define DEBUG_VIEW_VALUE(plant_n) debug_view_raw(DEBUG_VIEW_BLADE_COLOR)
#elif defined(DEBUG_VIEW_CLOUD_LIGHT) || defined(DEBUG_VIEW_CLOUD_SHADOW_DEPTH)
// The view is the sky's (sky.gdshader): the plants and the ground dark grey.
#define DEBUG_VIEW_VALUE(plant_n) debug_view_raw(vec3(0.12))
#endif

// The end of fragment(). Specular 0 also takes the sky's reflection (Godot's
// f0 and f90 are both 0 then); AO 0 with no light affect takes the ambient.
#if defined(DEBUG_VIEW_DATA)
#define DEBUG_VIEW_FRAGMENT(plant_n) \
	{ \
		vec3 debug_value = DEBUG_VIEW_VALUE(plant_n); \
		ALBEDO = vec3(0.0); \
		SPECULAR = 0.0; \
		RIM = 0.0; \
		BACKLIGHT = vec3(0.0); \
		AO = 1.0; \
		AO_LIGHT_AFFECT = 0.0; \
		EMISSION = debug_value; \
	}
#elif defined(DEBUG_VIEW_DIFFUSE_LIGHT)
#define DEBUG_VIEW_FRAGMENT(plant_n) \
	ALBEDO = vec3(1.0); \
	SPECULAR = 0.0; \
	EMISSION = vec3(0.0)
#elif defined(DEBUG_VIEW_SPECULAR_LIGHT)
#define DEBUG_VIEW_FRAGMENT(plant_n) \
	ALBEDO = vec3(0.0); \
	EMISSION = vec3(0.0)
#elif defined(DEBUG_VIEW_TRANSMISSION)
#define DEBUG_VIEW_FRAGMENT(plant_n) \
	ALBEDO = vec3(1.0); \
	SPECULAR = 0.0; \
	AO = 0.0; \
	AO_LIGHT_AFFECT = 0.0; \
	EMISSION = vec3(0.0)
#else
#define DEBUG_VIEW_FRAGMENT(plant_n)
#endif

// In light(), before writing DIFFUSE_LIGHT and SPECULAR_LIGHT: diffuse and
// specular (the light so far plus this light's) keep the part the view shows.
// diffuse_in, specular_in: the light so far; through: this light's share
// that passes through the plant (in diffuse already).
#if defined(DEBUG_VIEW_DATA)
#define DEBUG_VIEW_LIGHT(diffuse_in, specular_in, through, diffuse, specular) \
	diffuse = diffuse_in; \
	specular = specular_in
#elif defined(DEBUG_VIEW_DIFFUSE_LIGHT)
#define DEBUG_VIEW_LIGHT(diffuse_in, specular_in, through, diffuse, specular) \
	specular = specular_in
#elif defined(DEBUG_VIEW_SPECULAR_LIGHT)
#define DEBUG_VIEW_LIGHT(diffuse_in, specular_in, through, diffuse, specular) \
	diffuse = diffuse_in
#elif defined(DEBUG_VIEW_TRANSMISSION)
#define DEBUG_VIEW_LIGHT(diffuse_in, specular_in, through, diffuse, specular) \
	diffuse = diffuse_in + (through); \
	specular = specular_in
#else
#define DEBUG_VIEW_LIGHT(diffuse_in, specular_in, through, diffuse, specular)
#endif

#endif
