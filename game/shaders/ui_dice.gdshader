// The d20 of the dice overlay: body + inlaid numerals from a 5x4 atlas, three looks (bone, brass, gem) by uniforms.
shader_type spatial;
render_mode cull_back, depth_draw_opaque;

uniform sampler2D atlas : filter_linear_mipmap_anisotropic, repeat_disable, hint_default_black;
uniform vec3 body_color : source_color = vec3(0.86, 0.8, 0.66);
uniform vec3 body_color2 : source_color = vec3(0.7, 0.62, 0.48);
uniform vec3 numeral_color : source_color = vec3(0.12, 0.09, 0.06);
uniform float body_metallic = 0.0;
uniform float body_roughness = 0.45;
uniform float numeral_metallic = 0.0;
uniform float numeral_roughness = 0.6;
uniform float marble = 0.5;        // strength of the body's veining / patina
uniform float gem = 0.0;           // 0 = solid, 1 = faceted gem (inner glow, facet variation)
uniform float rim_amount = 0.0;
uniform vec3 glow_color : source_color = vec3(1.0, 0.8, 0.35);
uniform float numeral_glow = 0.0;  // emissive numerals (natural 20 / natural 1)
uniform float dim = 0.0;
uniform float top_light = 0.0;     // 0..1: shade every face but the one facing up (the result)           // dropped die: fades towards a dull shade

varying vec3 opos;

float hash(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float noise(vec3 x) {
	vec3 i = floor(x), f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void vertex() { opos = VERTEX; }

void fragment() {
	vec2 l = UV;
	float inside = step(0.0, l.x) * step(l.x, 1.0) * step(0.0, l.y) * step(l.y, 1.0) * step(-0.5, UV2.x);
	vec2 auv = (max(UV2, vec2(0.0)) + clamp(l, 0.002, 0.998)) / vec2(5.0, 4.0);
	float m = smoothstep(0.35, 0.65, texture(atlas, auv).r) * inside;
	float bevel = 1.0 - step(-0.5, UV2.x);

	float n = noise(opos * 3.1) * 0.6 + noise(opos * 9.0 + 4.0) * 0.3 + noise(opos * 27.0) * 0.1;
	float vein = smoothstep(0.35, 0.75, n);
	vec3 body = mix(body_color, body_color2, vein * marble);
	float facet = COLOR.r;
	body *= mix(1.0, 0.72 + facet * 0.5, gem);
	body *= 1.0 - bevel * 0.12 * (1.0 - gem);
	vec3 wn = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
	float top = smoothstep(0.90, 0.98, wn.y);
	float shade = mix(1.0, 0.62, top_light * (1.0 - top));
	body *= shade;

	float ndv = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	vec3 albedo = mix(body, numeral_color * mix(1.0, 0.75, top_light * (1.0 - top)), m);
	float metallic = mix(body_metallic, numeral_metallic, m);
	float rough = mix(body_roughness + (n - 0.5) * 0.12 * marble, numeral_roughness, m);
	rough = mix(rough, max(0.03, rough * 0.6), bevel);

	vec3 emission = vec3(0.0);
	// gem: light seems to come from inside, strongest face-on, with facets catching differently
	emission += gem * body_color * (0.10 + 0.55 * facet) * pow(ndv, 1.6) * (1.0 - m) * shade;
	emission += gem * body_color * pow(1.0 - ndv, 3.0) * 0.9;
	emission += glow_color * numeral_glow * m * 2.4;
	emission += glow_color * numeral_glow * 0.10 * (1.0 - m);

	float grey = dot(albedo, vec3(0.33));
	albedo = mix(albedo, vec3(grey) * 0.28, dim * 0.9);
	emission *= 1.0 - dim * 0.85;

	ALBEDO = albedo;
	METALLIC = metallic;
	ROUGHNESS = clamp(rough, 0.03, 1.0);
	SPECULAR = mix(0.5, 0.9, gem);
	RIM = rim_amount * (1.0 - dim);
	RIM_TINT = 0.5;
	EMISSION = emission;
	CLEARCOAT = gem * 0.8;
	CLEARCOAT_ROUGHNESS = 0.05;
}
