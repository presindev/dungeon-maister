// Leaves, grass, flowers, reeds: alpha-scissored cards with wind sway, softened normals and
// back-lit translucency (light passing through thin leaves).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tint : source_color = vec3(1.0);
uniform float recolor = 0.0;          // 1: only the light and dark of the texture is kept, the colour is leaf_color
uniform vec3 leaf_color : source_color = vec3(0.45, 0.52, 0.27);
uniform vec3 leaf_color_b : source_color = vec3(0.45, 0.52, 0.27);   // each plant falls somewhere between the two
uniform float alpha_cut = 0.45;
uniform float use_vertex_color = 0.0;
uniform vec2 wind_dir = vec2(0.8, 0.6);
uniform float wind_strength = 0.12;
uniform float wind_speed = 1.3;
uniform float sway_scale = 0.3;      // 1 / height at which the sway is full
uniform float flutter = 1.0;
uniform vec3 backlight : source_color = vec3(0.45, 0.55, 0.15);
uniform float normal_soften = 0.55;
uniform float roughness = 0.8;
uniform float hue_var = 0.12;
uniform float snow = 0.0;            // winter: snow lying on whatever faces up
#include "res://shaders/occlude.gdshaderinc"

varying vec3 wpos_f;
varying vec3 wnrm_f;
varying flat vec3 foot;

varying float tone;

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 origin = MODEL_MATRIX[3].xyz;
	float h = clamp(VERTEX.y * sway_scale, 0.0, 1.0);
	h *= h;
	float t = TIME * wind_speed;
	float ph = origin.x * 0.31 + origin.z * 0.23;
	float sway = sin(t + ph) * 0.6 + sin(t * 2.3 + ph * 1.7 + 1.3) * 0.28
		+ sin(t * 5.1 + wp.x * 2.1 + wp.z * 1.7 + wp.y * 1.3) * 0.1 * flutter;
	vec3 offs = vec3(wind_dir.x, 0.0, wind_dir.y) * sway * wind_strength * h;
	offs.y = -abs(sway) * wind_strength * h * 0.25;
	float s2 = dot(MODEL_MATRIX[0].xyz, MODEL_MATRIX[0].xyz);
	VERTEX += (vec4(offs, 0.0) * MODEL_MATRIX).xyz / max(s2, 0.0001);
	tone = fract(sin(dot(origin.xz, vec2(12.9898, 78.233))) * 43758.5453);
	wpos_f = wp;
	foot = origin;
	wnrm_f = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float snow_hash(vec3 p) { return fract(sin(dot(p, vec3(12.9898, 78.233, 37.719))) * 43758.5453); }
float snow_noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(snow_hash(i), snow_hash(i + vec3(1, 0, 0)), f.x), mix(snow_hash(i + vec3(0, 1, 0)), snow_hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(snow_hash(i + vec3(0, 0, 1)), snow_hash(i + vec3(1, 0, 1)), f.x), mix(snow_hash(i + vec3(0, 1, 1)), snow_hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void fragment() {
	float occ = max(occ_fade(wpos_f), occ_tree(foot, wpos_f));
	if (occ > 0.0 && occ > occ_dither(FRAGCOORD.xy) * 0.96 + 0.02) discard;
	vec4 t = texture(albedo_tex, UV);
	vec3 c = mix(t.rgb, mix(leaf_color, leaf_color_b, tone) * max(t.r, max(t.g, t.b)) * 1.3, recolor) * tint;
	c *= mix(vec3(1.0), COLOR.rgb, use_vertex_color);
	c *= mix(vec3(1.0 - hue_var, 1.0 - hue_var * 0.5, 1.0 - hue_var), vec3(1.0 + hue_var, 1.0 + hue_var * 0.6, 1.0 - hue_var * 0.5), tone);
	c = mix(vec3(dot(c, vec3(0.299, 0.587, 0.114))), c, 0.8) * 0.9;
	float sn = 0.0;
	if (snow > 0.001) {
		float h = snow_noise(wpos_f * 2.6);
		float big = snow_noise(wpos_f * 0.7 + 7.3);
		sn = smoothstep(0.6, 0.9, abs(wnrm_f.y) * 0.75 + h * 0.3 + big * 0.25) * snow;
		vec3 snow_c = mix(vec3(0.36, 0.43, 0.58), vec3(0.62, 0.67, 0.76), smoothstep(0.25, 0.8, h * 0.45 + big * 0.55));   // blue hollows, lit pads
		c = mix(c * mix(1.0, 0.7, snow), snow_c, sn * 0.9);   // kept well below white: lit crowns near the camera must not clip
	}
	ALBEDO = c;
	ALPHA = t.a;
	ALPHA_SCISSOR_THRESHOLD = alpha_cut;
	ROUGHNESS = roughness;
	SPECULAR = 0.25;
	vec3 up = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
	NORMAL = normalize(mix(n, up, normal_soften));
	BACKLIGHT = mix(backlight * c * 2.0, vec3(0.1, 0.16, 0.28), sn);
}
