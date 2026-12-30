// Water: depth-based absorption and colour, screen-space refraction, three scrolling ripple normals,
// fresnel, planar reflection (when a mirrored viewport is supplied; sky/probe/SSR radiance otherwise),
// shoreline foam from the depth edge. Caustics are drawn by the surface/terrain shaders on the bed.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_burley, specular_schlick_ggx, shadows_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
uniform sampler2D ripple_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D reflection_tex : source_color, filter_linear, repeat_disable;
uniform float reflection_on = 0.0;
uniform float reflection_strength = 1.0;

uniform vec3 shallow_color : source_color = vec3(0.25, 0.56, 0.54);
uniform vec3 deep_color : source_color = vec3(0.05, 0.18, 0.24);
uniform vec3 foam_color : source_color = vec3(0.91, 0.96, 0.95);
uniform float clarity = 2.4;
uniform float murk = 0.15;
uniform float foam_amount = 0.6;
uniform float wave = 1.0;
uniform vec2 flow = vec2(0.12, 0.05);
uniform float refraction = 0.05;
#include "res://shaders/inc/rain.gdshaderinc"

varying vec3 wpos;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

vec3 view_pos(vec2 uv, float depth, mat4 inv_proj) {
	vec4 p = inv_proj * vec4(uv * 2.0 - 1.0, depth, 1.0);
	return p.xyz / p.w;
}

void fragment() {
	vec2 uv = wpos.xz;
	vec2 f = flow * TIME;
	vec3 r1 = texture(ripple_tex, uv * 0.13 + f).xyz * 2.0 - 1.0;
	vec3 r2 = texture(ripple_tex, uv * 0.29 - f * 1.31 + vec2(0.37, 0.11)).xyz * 2.0 - 1.0;
	vec3 r3 = texture(ripple_tex, uv * 0.051 + f * 0.43 + vec2(0.71, 0.53)).xyz * 2.0 - 1.0;
	vec2 slope = (r1.xy + r2.xy * 0.7 + r3.xy * 0.8) * 0.33 * wave;
	vec3 drops = rain > 0.001 ? dm_rain_rings(uv, TIME) : vec3(0.0);
	slope += drops.xy * 0.5;
	vec3 wn = normalize(vec3(slope.x, 1.0, slope.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(wn, 0.0)).xyz);

	float surf_dist = -VERTEX.z;
	vec3 scene_v = view_pos(SCREEN_UV, texture(depth_tex, SCREEN_UV).r, INV_PROJECTION_MATRIX);
	vec3 scene_w = (INV_VIEW_MATRIX * vec4(scene_v, 1.0)).xyz;
	float vdepth = max(wpos.y - scene_w.y, 0.0);

	// Refraction: offset grows with depth, and never samples things in front of the surface.
	vec2 ruv = SCREEN_UV + slope * refraction * clamp(vdepth * 1.5, 0.0, 1.0) / max(surf_dist * 0.12, 1.0);
	vec3 scene_v2 = view_pos(ruv, texture(depth_tex, ruv).r, INV_PROJECTION_MATRIX);
	if (-scene_v2.z < surf_dist) { ruv = SCREEN_UV; scene_v2 = scene_v; }
	vec3 scene_w2 = (INV_VIEW_MATRIX * vec4(scene_v2, 1.0)).xyz;
	float vdepth2 = max(wpos.y - scene_w2.y, 0.0);
	vec3 scene = texture(screen_tex, ruv).rgb;

	// Absorption: the bed fades into the body colour with depth.
	float t = 1.0 - exp(-vdepth2 / max(clarity, 0.05) * 2.2);
	float opacity = clamp(t * (0.8 + murk * 0.6) + murk * 0.35, 0.0, 0.97);
	vec3 body = mix(shallow_color, deep_color, smoothstep(0.0, 1.0, t));
	vec3 through = scene * mix(vec3(1.0), shallow_color * 1.7, clamp(t * 1.4 + murk, 0.0, 1.0));

	// Fresnel
	vec3 vdir = normalize((INV_VIEW_MATRIX * vec4(normalize(-VERTEX), 0.0)).xyz);
	float ndv = clamp(dot(wn, vdir), 0.0, 1.0);
	float fres = 0.04 + 0.96 * pow(1.0 - ndv, 5.0);

	// Foam along the shore and around anything standing in the water.
	float fn = texture(noise_tex, uv * 0.35 + f * 2.0).a * 0.6 + texture(noise_tex, uv * 0.9 - f * 3.1).b * 0.4;
	float edge = 1.0 - smoothstep(0.0, 0.32 * foam_amount + 0.02, vdepth);
	float foam = smoothstep(0.62 - edge * 0.55, 0.78 - edge * 0.45, fn) * edge * step(0.001, foam_amount);
	foam = clamp(foam + (1.0 - smoothstep(0.0, 0.035, vdepth)) * 0.5 * step(0.001, foam_amount), 0.0, 1.0);
	foam *= clamp(foam_amount * 1.7, 0.0, 1.0);
	foam = clamp(foam + drops.z * 0.7, 0.0, 1.0);

	ALBEDO = mix(body * opacity, foam_color, foam);
	ROUGHNESS = mix(0.07, 0.7, foam);
	SPECULAR = 0.5;
	METALLIC = 0.0;
	vec3 emission = through * (1.0 - opacity) * (1.0 - foam);
	if (reflection_on > 0.5) {
		vec2 quv = vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y) + slope * 0.045;
		vec3 refl = texture(reflection_tex, clamp(quv, vec2(0.002), vec2(0.998))).rgb;
		// Seen from above, a bright overcast sky must not bleach dark or murky water into milk.
		float lum = dot(refl, vec3(0.2126, 0.7152, 0.0722));
		refl *= 1.0 / (1.0 + lum * mix(0.35, 3.0, murk));
		float k = clamp((mix(0.1, 0.06, murk) + 0.9 * pow(1.0 - ndv, 3.0)) * reflection_strength, 0.0, 1.0) * (1.0 - foam);
		emission = mix(emission, refl, k);
	}
	EMISSION = emission;
	ALPHA = smoothstep(0.0, 0.03, vdepth);
}

// As the engine lights a surface, but the highlight levels off: a lens that looks straight into the sun's mirror image
// sees a bright path with its ripples, not a white sheet that blooms over the bank.
void light() {
	float nl = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	DIFFUSE_LIGHT += nl * ATTENUATION * LIGHT_COLOR / PI;
	vec3 h = normalize(VIEW + LIGHT);
	float nh = clamp(dot(NORMAL, h), 0.0, 1.0), vh = clamp(dot(VIEW, h), 0.0, 1.0);
	float a = max(ROUGHNESS * ROUGHNESS, 0.004), a2 = a * a, q = nh * nh * (a2 - 1.0) + 1.0;
	float s = nl * 0.25 * (a2 / (PI * q * q)) * (0.04 + 0.96 * pow(1.0 - vh, 5.0)) / max(clamp(dot(NORMAL, VIEW), 0.0, 1.0), 0.2);
	s *= SPECULAR_AMOUNT;
	SPECULAR_LIGHT += s / (1.0 + s * 5.0) * ATTENUATION * LIGHT_COLOR;
}
