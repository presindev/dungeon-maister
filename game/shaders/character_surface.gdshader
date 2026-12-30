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
// Undershirt painted over skin: where COLOR.g (baked "below the neckline" flag) is set and the region bit is in
// cover_mask, the skin renders as cloth of cover_color (modest female peasant top).
uniform int cover_mask = 0;
uniform vec3 cover_color : source_color = vec3(0.82, 0.78, 0.68);
// Sculpted procedural meshes (Sculpt.cs): COLOR.rgb is the paint, 1 - COLOR.a glows, rest position is in UV/UV2.
uniform bool vertex_paint = false;
uniform float paint_glow = 3.0;
uniform float fur = 0.0;      // streaky albedo breakup for fur and hide
uniform float fur_scale = 60.0;
uniform float cloth_weave = 0.0;    // hanging cloth: UV in metres, UV2 = (0 top … 1 hem, 0 valley … 1 ridge of a fold)
uniform float bone_wear = 0.0; // pitted, stained old bone
uniform float forged = 0.0;    // worked steel: hammer marks, whetstone scratches, dark pits (untextured weapon metal)

// Scene-wide actor rim light (rgb colour, a strength), registered at runtime by CharMaterials and set through
// ActorView.SceneRimColor / SceneRimStrength so the level can tint it per environment.
global uniform vec4 actor_scene_rim;

// Per-actor state (set with GeometryInstance3D.SetInstanceShaderParameter)
instance uniform vec4 rim_color : source_color = vec4(0.0);     // rgb colour, a strength
instance uniform vec4 overlay : source_color = vec4(0.0);       // rgb colour, a amount (hit flash, poison…)
instance uniform float fade = 1.0;                              // 1 opaque … 0 gone (screen-door)
instance uniform float dissolve = 0.0;                          // 0 … 1 burn-away
instance uniform vec4 dissolve_edge : source_color = vec4(1.0, 0.55, 0.15, 1.0);

// flat: a number blended from head (0) to neck (8) passes through every region between and cuts strips out of the throat
varying flat float v_region;
varying vec3 v_local;
varying vec4 v_paint;
varying vec3 v_wnormal;
varying vec3 v_metres;   // model position at its real size, whatever units the mesh came in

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
	v_paint = COLOR;
	// Mesh colours arrive as stored (sRGB); uniforms marked source_color are converted for us, these are not.
	if (vertex_paint) v_paint.rgb = mix(COLOR.rgb / 12.92, pow((COLOR.rgb + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), COLOR.rgb));
	v_local = vertex_paint ? vec3(UV, UV2.x) : VERTEX;
	v_wnormal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
	v_metres = VERTEX * length(MODEL_MATRIX[1].xyz);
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

	bool covered = false;
	if (vertex_paint) {
		col *= v_paint.rgb;
		if (fur > 0.0) {
			vec3 q = v_local * fur_scale;
			float n = vnoise(q * vec3(1.0, 0.35, 1.0)) * 0.6 + vnoise(q * vec3(2.7, 0.9, 2.7) + 3.1) * 0.4;
			col *= mix(1.0, 0.62 + 0.75 * n, fur);
		}
		if (bone_wear > 0.0) {
			float n = vnoise(v_local * 55.0) * 0.5 + vnoise(v_local * 140.0) * 0.5;
			col *= mix(1.0, 0.72 + 0.5 * n, bone_wear);
			col = mix(col, col * vec3(0.78, 0.66, 0.46), bone_wear * smoothstep(0.45, 0.8, vnoise(v_local * 17.0 + 9.0)));
			rough = mix(rough, 0.55 + 0.4 * n, bone_wear);
		}
	}
	if (use_regions && cover_mask != 0) {
		covered = v_paint.g > 0.5;
	}
	if (covered) {
		float weave = vnoise(v_local * vec3(260.0, 260.0, 260.0));
		col = cover_color * (0.9 + 0.14 * weave) * (0.72 + 0.28 * luma(tex.rgb) / 0.45);
		rough = 0.92;
	} else if (recolor_mode == 1) {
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
	vec3 hammer = vec3(0.0);
	if (forged > 0.0) {
		vec3 p = v_metres;
		float close_up = clamp(1.3 - 220.0 * length(fwidth(p)), 0.0, 1.0);
		float broad = vnoise(p * 9.0) * 0.6 + vnoise(p * 23.0 + 4.0) * 0.4;
		float pits = smoothstep(0.68, 0.9, vnoise(p * 70.0 + 11.0) * 0.55 + broad * 0.45);
		float scratch = mix(0.5, vnoise(vec3(p.x + p.y, p.y - p.x, p.z) * vec3(620.0, 26.0, 60.0)), close_up);
		col *= mix(1.0, (0.8 + 0.28 * broad) * (0.84 + 0.32 * scratch) * (1.0 - 0.5 * pits), forged);
		col = mix(col, col * vec3(0.92, 0.72, 0.52), forged * pits * 0.7);
		rough = clamp(mix(rough, 0.26 + 0.2 * broad + 0.16 * scratch + 0.4 * pits, forged), 0.18, 1.0);
		metal = mix(metal, 0.95 - 0.5 * pits, forged);
		hammer = (vec3(vnoise(p * 62.0), vnoise(p * 62.0 + 17.0), vnoise(p * 62.0 + 31.0)) - 0.5) * 0.3 * forged * (0.4 + 0.6 * close_up);
	}
	vec2 thread_bump = vec2(0.0);
	if (cloth_weave > 0.0) {
		// twill: diagonal ridges over crossed threads, gone before they are finer than a pixel
		vec2 p = UV * 520.0;
		float close_up = clamp(1.2 - 0.55 * max(fwidth(p.x), fwidth(p.y)), 0.0, 1.0);
		float ridge = sin(p.x + p.y) * 0.6 + sin(p.x * 2.0 - p.y) * 0.4;
		float slub = vnoise(vec3(UV.x * 160.0, UV.y * 14.0, 3.0));           // thicker threads running down
		float worn = vnoise(vec3(UV * 7.0, 1.0)) * 0.6 + vnoise(vec3(UV * 23.0, 5.0)) * 0.4;
		col *= mix(1.0, (0.88 + 0.12 * ridge * close_up) * (0.86 + 0.28 * slub) * (0.8 + 0.4 * worn), cloth_weave);
		col *= mix(1.0, 0.62 + 0.42 * smoothstep(0.0, 0.8, UV2.y), cloth_weave * smoothstep(0.05, 0.6, UV2.x));   // folds hold shadow
		float hem = smoothstep(0.78, 1.0, UV2.x + (worn - 0.5) * 0.28);
		col = mix(col, vec3(0.05, 0.036, 0.024) + col * 0.35, hem * 0.55 * cloth_weave);
		rough = min(1.0, rough + 0.05 * hem);
		thread_bump = vec2(cos(p.x + p.y), slub - 0.5) * close_up * 0.22 * cloth_weave;
	}
	if (grime > 0.0) {
		float g = vnoise(v_local * 9.0) * 0.6 + vnoise(v_local * 31.0) * 0.4;
		col = mix(col, vec3(luma(col)) * vec3(0.8, 0.76, 0.66), grime * 0.5);
		col *= 1.0 - grime * 0.35 * smoothstep(0.35, 0.75, g);
		rough = mix(rough, 0.95, grime * 0.5);
	}
	// no cloth or hair reflects more than fresh snow: anything brighter is a glowing blot in sunlight
	col = max(col, vec3(0.0));
	col *= min(1.0, 0.78 / max(max(col.r, max(col.g, col.b)), 0.001));
	col = mix(col, overlay.rgb, overlay.a * 0.45);

	ALBEDO = col;
	ROUGHNESS = clamp(rough * roughness_scale, 0.04, 1.0);
	METALLIC = metal;
	AO = ao;
	AO_LIGHT_AFFECT = 0.35;
	if (!vertex_paint) {
		NORMAL_MAP = texture(normal_tex, UV).rgb;
		NORMAL_MAP_DEPTH = covered ? normal_strength * 0.35 : normal_strength;
	}
	if (cloth_weave > 0.0) NORMAL = normalize(NORMAL + vec3(thread_bump, 0.0));
	if (forged > 0.0) { NORMAL = normalize(NORMAL + hammer); NORMAL_MAP_DEPTH = 0.0; }
	if (sss > 0.0 && !covered) {
		SSS_STRENGTH = sss;
	}
	float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fres = pow(1.0 - ndv, 3.0);
	vec3 em = emission_color * emission_energy;
	if (vertex_paint) em += v_paint.rgb * (1.0 - v_paint.a) * paint_glow;
	// cloth / fur sheen: lit rim (follows the lights, so it does not glow in the dark)
	float fz = covered ? 0.5 : fuzz;
	RIM = clamp(fz * 0.55, 0.0, 1.0);
	RIM_TINT = 0.85;
	// scene rim light: a soft sky-side edge so actors separate from dark floors; negligible in daylight
	float up = smoothstep(-0.35, 0.55, normalize(v_wnormal).y);
	em += actor_scene_rim.rgb * actor_scene_rim.a * pow(1.0 - ndv, 3.2) * (0.25 + 0.75 * up) * (0.35 + 0.65 * luma(col) * 2.0);
	em += rim_color.rgb * rim_color.a * pow(1.0 - ndv, 2.2) * 2.2;
	em += overlay.rgb * overlay.a * overlay.a * (0.35 + 1.6 * fres); // quadratic: faint condition tints stay tints; flashes read as a rim
	if (dissolve > 0.001) {
		em += dissolve_edge.rgb * dissolve_edge.a * 6.0 * (1.0 - smoothstep(dissolve, dissolve + 0.07, dn));
	}
	EMISSION = em;
}
