// Floors, walls, cave rock and procedural stonework: world-space triplanar PBR with a noise-masked second
// layer (moss / dirt / damp), macro colour variation against tiling, wetness, water caustics and the
// BG3-style wall cutaway (vertex lowering driven by CUSTOM0 and the camera direction).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/inc/common.gdshaderinc"
#include "res://shaders/inc/rain.gdshaderinc"

uniform sampler2D albedo_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_a : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_a : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D albedo_b : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_b : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_b : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D noise_tex : hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D water_map : hint_default_black, filter_linear, repeat_disable;
uniform vec4 map_rect = vec4(0.0, 0.0, 1.0, 1.0);

uniform float scale_a = 0.25;
uniform float scale_b = 0.3;
uniform vec3 tint_a : source_color = vec3(1.0);
uniform vec3 tint_b : source_color = vec3(1.0);
uniform float normal_strength = 1.0;
uniform float rough_mul = 1.0;
uniform float ao_strength = 1.0;
uniform float blend_amount = 0.0;
uniform float blend_scale = 0.07;
uniform float blend_up = 0.0;
uniform float blend_low = 0.0;
uniform float wet = 0.0;
uniform float macro_var = 0.22;
uniform float sharpness = 6.0;
uniform float overlay = 0.0; // 1: COLOR.a is a coverage weight; the surface is cut out with a noisy edge

uniform vec2 cam_dir = vec2(0.0, -1.0);
uniform float cut_amount = 0.0;
uniform float cut_height = 0.9;

uniform float caustics = 0.0;
uniform vec3 caustic_color : source_color = vec3(0.55, 0.85, 1.0);
uniform float water_level = -0.2;
uniform vec3 emission_tint : source_color = vec3(0.0);
uniform float emission_energy = 0.0;

varying vec3 wpos;
varying vec3 tri_w;
varying vec3 wnormal;

void vertex() {
	vec3 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wpos = p;
	if (cut_amount > 0.001) {
		float w = dm_cut_weight(CUSTOM0, cam_dir) * cut_amount;
		float lowered = min(VERTEX.y, cut_height + VERTEX.y * 0.04);
		VERTEX.y = mix(VERTEX.y, lowered, w);
	}
	vec3 n = normalize(MODEL_NORMAL_MATRIX * NORMAL);
	wnormal = n;
	TANGENT = vec3(0.0, 0.0, -1.0) * abs(n.x);
	TANGENT += vec3(1.0, 0.0, 0.0) * abs(n.y);
	TANGENT += vec3(1.0, 0.0, 0.0) * abs(n.z);
	TANGENT = inverse(MODEL_NORMAL_MATRIX) * normalize(TANGENT);
	BINORMAL = vec3(0.0, 1.0, 0.0) * abs(n.x);
	BINORMAL += vec3(0.0, 0.0, -1.0) * abs(n.y);
	BINORMAL += vec3(0.0, 1.0, 0.0) * abs(n.z);
	BINORMAL = inverse(MODEL_NORMAL_MATRIX) * normalize(BINORMAL);
	tri_w = pow(abs(n), vec3(sharpness));
	tri_w /= dot(tri_w, vec3(1.0));
}

vec4 tri(sampler2D s, vec3 w, vec3 p) {
	vec4 c = vec4(0.0);
	if (w.z > 0.01) c += texture(s, p.xy) * w.z;
	if (w.y > 0.01) c += texture(s, p.xz) * w.y;
	if (w.x > 0.01) c += texture(s, p.zy * vec2(-1.0, 1.0)) * w.x;
	return c / max(dot(step(vec3(0.01), w), w), 0.0001);
}

void fragment() {
	if (CAMERA_POSITION_WORLD.y < water_level - 0.01 && wpos.y < water_level) discard; // planar reflection pass
	float edge_fade = 1.0;
	if (overlay > 0.5) {
		float on = texture(noise_tex, wpos.xz * 0.11).g * 0.5 + texture(noise_tex, wpos.xz * 0.37 + 0.3).a * 0.3 + texture(noise_tex, wpos.xz * 1.3 + 0.7).r * 0.2;
		float cover = COLOR.a * 1.25 + (on - 0.5) * 1.1;
		if (cover < 0.5) discard;
		edge_fade = smoothstep(0.5, 0.72, cover);
	}
	vec3 pa = wpos * scale_a * vec3(1.0, -1.0, 1.0);
	vec4 alb = tri(albedo_a, tri_w, pa);
	vec3 nrm = tri(normal_a, tri_w, pa).rgb;
	vec3 orm = tri(orm_a, tri_w, pa).rgb;
	vec3 albedo = alb.rgb * tint_a;

	// Large-scale variation so the tiling does not read.
	float n1 = texture(noise_tex, wpos.xz * 0.011 + wpos.y * 0.007).r;
	float n2 = texture(noise_tex, wpos.xz * 0.043 + vec2(0.37, 0.11) + wpos.y * 0.02).b;
	float macro = (n1 * 0.65 + n2 * 0.35) * 2.0 - 1.0;
	albedo *= 1.0 + macro * macro_var;
	albedo = mix(albedo, albedo * vec3(1.06, 1.0, 0.92), clamp(macro, 0.0, 1.0) * macro_var * 1.5);
	albedo = mix(albedo, albedo * vec3(0.92, 0.98, 1.07), clamp(-macro, 0.0, 1.0) * macro_var * 1.5);

	float rough = orm.g * rough_mul;
	float ao = orm.r;

	if (blend_amount > 0.001) {
		vec3 pb = wpos * scale_b * vec3(1.0, -1.0, 1.0);
		vec2 nuv = wpos.xz * blend_scale + wpos.y * blend_scale * 0.6;
		float m = texture(noise_tex, nuv).g * 0.6 + texture(noise_tex, nuv * 3.7 + 0.21).a * 0.4;
		m += blend_up * (wnormal.y - 0.3) * 0.5;
		m += blend_low * (1.0 - smoothstep(0.0, 1.6, wpos.y)) * 0.45;
		m += (0.5 - orm.b) * 0.5; // settle into the crevices of layer A
		float mask = smoothstep(1.0 - blend_amount - 0.09, 1.0 - blend_amount + 0.09, m);
		if (mask > 0.003) {
			vec3 alb_b = tri(albedo_b, tri_w, pb).rgb * tint_b;
			vec3 nrm_b = tri(normal_b, tri_w, pb).rgb;
			vec3 orm_bv = tri(orm_b, tri_w, pb).rgb;
			albedo = mix(albedo, alb_b, mask);
			nrm = mix(nrm, nrm_b, mask);
			rough = mix(rough, orm_bv.g, mask);
			ao = mix(ao, orm_bv.r, mask);
		}
	}

	// Water proximity: shore wetness and caustics.
	vec2 muv = (wpos.xz - map_rect.xy) / map_rect.zw;
	float wmap = texture(water_map, muv).r;
	float wetness = 0.0;
	if (wet > 0.001) {
		float wn = texture(noise_tex, wpos.xz * 0.06 + 0.5).r * 0.7 + texture(noise_tex, wpos.xz * 0.21).b * 0.3;
		wetness = smoothstep(0.62 - wet * 0.35, 0.8 - wet * 0.3, wn + (0.5 - orm.b) * 0.25) * wet * max(wnormal.y, 0.0);
	}
	wetness = max(wetness, smoothstep(0.05, 0.6, wmap) * (1.0 - smoothstep(water_level + 0.05, water_level + 0.7, wpos.y)));
	albedo *= mix(1.0, 0.62, wetness);
	rough = mix(rough, 0.08, wetness * 0.9);
	nrm = mix(nrm, vec3(0.5, 0.5, 1.0), wetness * 0.5);
	if (rain > 0.001 && wet > 0.001) {
		float pool = dm_puddle(wpos.xz, 0.5 - orm.b, wnormal.y);
		albedo *= mix(1.0, 0.6, pool);
		rough = mix(rough, 0.04, pool);
		nrm = mix(nrm, vec3(0.5, 0.5, 1.0), pool * 0.94);
		vec3 drops = dm_rain_rings(wpos.xz, TIME) * pool;
		nrm.xy += drops.xy * 0.3;
		// The overcast sky lying in the pool: more of it the flatter the eye looks, broken up by the rings.
		float graze = 1.0 - clamp(dot(normalize(VIEW), normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)), 0.0, 1.0);
		float sky = pool * clamp(0.10 + 0.60 * graze * graze + (drops.x + drops.y) * 0.35, 0.0, 0.7);
		albedo = mix(albedo, vec3(0.30, 0.34, 0.38), sky) + drops.z * 0.3;
	}

	ALBEDO = albedo * COLOR.rgb * mix(0.7, 1.0, edge_fade);
	ROUGHNESS = clamp(rough, 0.03, 1.0);
	METALLIC = 0.0;
	SPECULAR = 0.45;
	AO = mix(1.0, ao, ao_strength);
	AO_LIGHT_AFFECT = 0.35;
	NORMAL_MAP = nrm;
	NORMAL_MAP_DEPTH = normal_strength;
	if (emission_energy > 0.0) EMISSION = emission_tint * emission_energy * alb.rgb;

	if (caustics > 0.001 && wmap > 0.02) {
		float below = 1.0 - smoothstep(water_level - 0.02, water_level + 0.12, wpos.y);
		// above the surface only walls catch the rippling light, and only faintly
		float above = (1.0 - below) * (1.0 - smoothstep(water_level, water_level + 2.2, wpos.y)) * 0.3 * (1.0 - smoothstep(0.2, 0.6, abs(wnormal.y)));
		vec2 cuv = mix(wpos.xz, wpos.xy + wpos.zy * vec2(0.7, 0.3), 1.0 - abs(wnormal.y)) * 0.23;
		float c = dm_caustic(cuv, TIME * 0.55);
		float c2 = dm_caustic(cuv * 1.37 + 0.31, TIME * 0.43 + 4.0);
		float k = min(c, c2) * 1.6 + c * 0.35;
		EMISSION += caustic_color * k * caustics * smoothstep(0.02, 0.5, wmap) * (below + above) * COLOR.rgb;
	}
}
