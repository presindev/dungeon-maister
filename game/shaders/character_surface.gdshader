// Dungeon mAIster — character surface shader (skin, cloth, hair, metal, props, creatures).
// Opaque pipeline only (so subsurface scattering, SSAO and shadows all work); stealth fade and
// dissolve are done with screen-door / noise discards instead of alpha blending.
shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_tex : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 base_color : source_color = vec4(1.0);
uniform float normal_strength = 1.0;
// 0: roughness/metallic uniforms only   1: ORM texture (r=ao g=rough b=metal)   2: roughness texture (g)
uniform int orm_mode = 0;
uniform float roughness : hint_range(0.0, 1.0) = 0.7;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float roughness_scale = 1.0;

// Recolouring. 0 none · 1 skin (ratio against skin_ref) · 2 hue-key (keyed hue → tint_a, rest → tint_b)
// 3 light-key (pale low-sat → tint_a, rest → tint_b) · 4 mono (luma × tint_a) · 5 armour (everything → metal)
uniform int recolor_mode = 0;
uniform vec3 tint_a : source_color = vec3(1.0);
uniform vec3 tint_b : source_color = vec3(1.0);
uniform vec3 tint_metal : source_color = vec3(1.0);
uniform vec3 skin_ref : source_color = vec3(0.76, 0.50, 0.37);
uniform float key_hue = 0.30;
uniform float key_width = 0.14;
uniform float ref_a = 0.25;   // typical luma of the keyed area in the source texture
uniform float ref_b = 0.12;   // typical luma of the remaining area
uniform float grime = 0.0;    // darkens + desaturates (zombies, bandits, crude gear)

uniform float sss : hint_range(0.0, 1.0) = 0.0;
uniform vec3 emission_color : source_color = vec3(0.0);
uniform float emission_energy = 0.0;
uniform float fuzz = 0.0;     // cloth/fur sheen at grazing angles
uniform int hide_mask = 0;    // bit per body region (vertex COLOR.r * 255 = region id)
uniform bool use_regions = false;

// Per-actor state (set with GeometryInstance3D.SetInstanceShaderParameter)
instance uniform vec4 rim_color : source_color = vec4(0.0);     // rgb colour, a strength
instance uniform vec4 overlay : source_color = vec4(0.0);       // rgb colour, a amount (hit flash, poison…)
instance uniform float fade = 1.0;                              // 1 opaque … 0 gone (screen-door)
instance uniform float dissolve = 0.0;                          // 0 … 1 burn-away
instance uniform vec4 dissolve_edge : source_color = vec4(1.0, 0.55, 0.15, 1.0);

varying float v_region;
varying vec3 v_local;

vec3 rgb2hsv(vec3 c) {
	vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	float e = 1.0e-10;
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}
float hash13(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}
float vnoise(vec3 p) {
	vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash13(i), hash13(i + vec3(1,0,0)), f.x), mix(hash13(i + vec3(0,1,0)), hash13(i + vec3(1,1,0)), f.x), f.y),
	           mix(mix(hash13(i + vec3(0,0,1)), hash13(i + vec3(1,0,1)), f.x), mix(hash13(i + vec3(0,1,1)), hash13(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float luma(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }

void vertex() {
	v_region = COLOR.r * 255.0;
	v_local = VERTEX;
}

void fragment() {
	if (use_regions) {
		int r = int(v_region + 0.5);
		if (((hide_mask >> r) & 1) == 1) discard;
	}
	// screen-door fade (interleaved gradient noise)
	if (fade < 0.999) {
		float ign = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		if (ign > fade) discard;
	}
	float dn = 0.0;
	if (dissolve > 0.001) {
		dn = vnoise(v_local * 14.0) * 0.6 + vnoise(v_local * 37.0) * 0.4;
		if (dn < dissolve) discard;
	}

	vec4 tex = texture(albedo_tex, UV);
	vec3 col = tex.rgb * base_color.rgb;
	vec3 orm = texture(orm_tex, UV).rgb;
	float rough = roughness; float metal = metallic; float ao = 1.0;
	if (orm_mode == 1) { ao = orm.r; rough = orm.g; metal = orm.b; }
	else if (orm_mode == 2) { rough = orm.g; }

	if (recolor_mode == 1) {
		col = col / max(skin_ref, vec3(0.02)) * tint_a;
	} else if (recolor_mode == 2 || recolor_mode == 3) {
		vec3 hsv = rgb2hsv(col);
		float wa;
		if (recolor_mode == 2) {
			float dh = abs(fract(hsv.x - key_hue + 0.5) - 0.5);
			wa = (1.0 - smoothstep(key_width * 0.6, key_width, dh)) * smoothstep(0.12, 0.3, hsv.y);
		} else {
			wa = smoothstep(0.18, 0.34, hsv.z) * (1.0 - smoothstep(0.45, 0.7, hsv.y));
		}
		float l = luma(col);
		vec3 ca = tint_a * (l / ref_a);
		vec3 cb = tint_b * (l / ref_b);
		vec3 rec = mix(cb, ca, wa);
		// keep a little of the painted colour variation
		col = mix(rec, col * (luma(rec) / max(l, 0.001)), 0.12);
		float wm = smoothstep(0.35, 0.65, metal);
		col = mix(col, tint_metal * (l / 0.45), wm);
	} else if (recolor_mode == 4) {
		col = tint_a * clamp(luma(col) / ref_a, 0.0, 1.6);
	} else if (recolor_mode == 5) {
		float l = luma(col);
		col = tint_metal * clamp(l / ref_b, 0.25, 1.6) * 0.55;
		metal = 0.92;
		rough = clamp(rough * 0.55 + 0.12, 0.18, 0.6);
	}
	if (grime > 0.0) {
		float g = vnoise(v_local * 9.0) * 0.6 + vnoise(v_local * 31.0) * 0.4;
		col = mix(col, vec3(luma(col)) * vec3(0.8, 0.76, 0.66), grime * 0.5);
		col *= 1.0 - grime * 0.35 * smoothstep(0.35, 0.75, g);
		rough = mix(rough, 0.95, grime * 0.5);
	}
	col = clamp(col, vec3(0.0), vec3(1.0));
	col = mix(col, overlay.rgb, overlay.a * 0.6);

	ALBEDO = col;
	ROUGHNESS = clamp(rough * roughness_scale, 0.04, 1.0);
	METALLIC = metal;
	AO = ao;
	AO_LIGHT_AFFECT = 0.35;
	NORMAL_MAP = texture(normal_tex, UV).rgb;
	NORMAL_MAP_DEPTH = normal_strength;
	if (sss > 0.0) {
		SSS_STRENGTH = sss;
	}
	float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fres = pow(1.0 - ndv, 3.0);
	vec3 em = emission_color * emission_energy;
	em += col * fuzz * fres * 0.6;
	em += rim_color.rgb * rim_color.a * pow(1.0 - ndv, 2.2) * 2.2;
	em += overlay.rgb * overlay.a * overlay.a * (0.6 + 2.0 * fres); // quadratic: faint condition tints stay tints, hit flashes still pop
	if (dissolve > 0.001) {
		em += dissolve_edge.rgb * dissolve_edge.a * 6.0 * (1.0 - smoothstep(dissolve, dissolve + 0.07, dn));
	}
	EMISSION = em;
}
