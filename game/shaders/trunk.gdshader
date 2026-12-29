// Trunks and bare branches of trees: the kit's bark material plus the two things a standard material cannot
// do here: dissolve when they stand between the camera and the party, and carry snow on what faces up.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tint = vec3(1.0);
uniform float use_vertex_color = 0.0;
uniform float normal_scale = 0.0;
uniform float roughness = 0.9;
uniform float pale = 0.0;            // birch: the bark keeps only its light and dark, on white, with dark bands
uniform vec3 pale_color : source_color = vec3(0.86, 0.85, 0.8);
uniform float snow = 0.0;
#include "res://shaders/occlude.gdshaderinc"

varying vec3 wpos_f;
varying vec3 wnrm_f;
varying flat vec3 foot;

void vertex() {
	wpos_f = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	foot = MODEL_MATRIX[3].xyz;
	wnrm_f = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	float occ = max(occ_fade(wpos_f), occ_tree(foot, wpos_f));
	if (occ > 0.0 && occ > occ_dither(FRAGCOORD.xy) * 0.96 + 0.02) discard;
	vec3 c = texture(albedo_tex, UV).rgb * tint * mix(vec3(1.0), COLOR.rgb, use_vertex_color);
	if (pale > 0.001) {
		float l = clamp(dot(texture(albedo_tex, UV).rgb, vec3(0.5, 0.4, 0.1)) * 2.4, 0.35, 1.0);
		float row = floor(wpos_f.y * 5.0);
		float pick = fract(sin(row * 91.7 + floor(wpos_f.x * 2.0 + wpos_f.z * 2.0) * 17.3) * 43758.5453);
		float band = step(0.62, pick) * smoothstep(0.42, 0.2, abs(fract(wpos_f.y * 5.0) - 0.5));
		c = mix(c, pale_color * l * mix(1.0, 0.22, band), pale);
	}
	float sn = 0.0;
	if (snow > 0.001) {
		float h = fract(sin(dot(floor(wpos_f.xz * 5.0), vec2(12.9898, 78.233))) * 43758.5453);
		sn = smoothstep(0.35, 0.7, wnrm_f.y + (h - 0.5) * 0.3) * snow;
		c = mix(c, vec3(0.84, 0.88, 0.94), sn);
	}
	ALBEDO = c;
	ROUGHNESS = mix(roughness, 0.8, sn);
	SPECULAR = 0.3;
	if (normal_scale > 0.001) { NORMAL_MAP = texture(normal_tex, UV).rgb; NORMAL_MAP_DEPTH = normal_scale * (1.0 - sn); }
	BACKLIGHT = vec3(0.1, 0.16, 0.28) * sn;
}
