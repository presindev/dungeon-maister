// Heightfield ground for outdoor maps and caves: four splat layers (weights in COLOR) with height-blended,
// noise-broken transitions, a triplanar cliff/rock layer on steep or rock-marked areas, wetness and caustics
// near water, darkness falloff into the void (caves) and the same camera cutaway as surface.gdshader.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/inc/common.gdshaderinc"
#include "res://shaders/inc/rain.gdshaderinc"

uniform sampler2D albedo_0 : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_0 : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_0 : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D albedo_1 : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_1 : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_1 : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D albedo_2 : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_2 : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_2 : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D albedo_3 : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_3 : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_3 : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D albedo_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_c : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_c : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D noise_tex : hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D water_map : hint_default_black, filter_linear, repeat_disable;
uniform vec4 map_rect = vec4(0.0, 0.0, 1.0, 1.0);

uniform vec4 scales = vec4(0.25);
uniform float scale_c = 0.2;
uniform vec3 tint_0 : source_color = vec3(1.0);
uniform vec3 tint_1 : source_color = vec3(1.0);
uniform vec3 tint_2 : source_color = vec3(1.0);
uniform vec3 tint_3 : source_color = vec3(1.0);
uniform vec3 tint_c : source_color = vec3(1.0);
uniform vec4 wets = vec4(0.0);
uniform float normal_strength = 1.0;
uniform float macro_var = 0.25;
uniform float cliff_start = 0.8;
uniform float cave_floor = 0.0;   // drifts of clay and rubble off the walls, standing pools, mineral crusts

uniform vec2 cam_dir = vec2(0.0, -1.0);
uniform float cut_amount = 0.0;
uniform float cut_height = 0.9;
uniform vec4 cut_focus = vec4(0.0);

uniform float caustics = 0.0;
uniform vec3 caustic_color : source_color = vec3(0.55, 0.85, 1.0);
uniform float water_level = -0.2;

// Winter: a snow layer over everything that faces up. `snow_cover` is per splat layer (1 untouched ground,
// lower = trodden path: thinner, greyer, packed); `melt` are fire rings (xz, radius) that stay bare and wet.
uniform float snow = 0.0;
uniform sampler2D albedo_s : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_s : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_s : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float scale_s = 0.2;
uniform vec4 snow_cover = vec4(1.0);
uniform vec3 snow_tint : source_color = vec3(0.9, 0.93, 0.98);
uniform float snow_thin = 0.35;
uniform float sparkle = 0.4;
uniform sampler2D tread_map : filter_linear, repeat_disable;   // R: 0 untouched … 1 worn to the ground (paths, ruts, camp rings)
uniform float tread_on = 0.0;
uniform vec3 winter_ground : source_color = vec3(0.27, 0.235, 0.19);
uniform vec4 melt[8];
uniform int melt_count = 0;

varying vec3 wpos;
varying vec3 tri_w;
varying vec3 wnormal;

void vertex() {
	vec3 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wpos = p;
	if (cut_amount > 0.001) {
		float w = (cut_focus.w > 0.01 ? 0.0 : dm_cut_weight(CUSTOM0, cam_dir)) * cut_amount; // out of doors only masonry makes way, never the ground
		float lowered = min(VERTEX.y, cut_height + VERTEX.y * 0.07);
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
	tri_w = pow(abs(n), vec3(5.0));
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

	vec2 uv = wpos.xz;
	float n1 = texture(noise_tex, uv * 0.011).r;
	float n2 = texture(noise_tex, uv * 0.047 + vec2(0.37, 0.11)).b;
	float n3 = texture(noise_tex, uv * 0.19 + vec2(0.13, 0.57)).a;

	// Break up the vertex-interpolated weights with noise, then let texture height decide the seam.
	vec4 w = COLOR + (vec4(n2, n3, 1.0 - n2, 1.0 - n3) - 0.5) * 0.22 * step(0.02, COLOR) * (1.0 - step(0.98, COLOR));
	w = max(w, vec4(0.0));
	vec3 orm0 = texture(orm_0, uv * scales.x).rgb;
	vec3 orm1 = texture(orm_1, uv * scales.y).rgb;
	vec3 orm2 = texture(orm_2, uv * scales.z).rgb;
	vec3 orm3 = texture(orm_3, uv * scales.w).rgb;
	vec4 hb = vec4(orm0.b, orm1.b, orm2.b, orm3.b) * 0.6 + 0.2;
	w = w * w * (hb + w);
	w = pow(w, vec4(2.2));
	w /= max(dot(w, vec4(1.0)), 0.0001);

	vec3 albedo = vec3(0.0); vec3 nrm = vec3(0.0); vec3 orm = vec3(0.0); float wet = 0.0;
	if (w.x > 0.004) { albedo += texture(albedo_0, uv * scales.x).rgb * tint_0 * w.x; nrm += texture(normal_0, uv * scales.x).rgb * w.x; orm += orm0 * w.x; wet += wets.x * w.x; }
	if (w.y > 0.004) { albedo += texture(albedo_1, uv * scales.y).rgb * tint_1 * w.y; nrm += texture(normal_1, uv * scales.y).rgb * w.y; orm += orm1 * w.y; wet += wets.y * w.y; }
	if (w.z > 0.004) { albedo += texture(albedo_2, uv * scales.z).rgb * tint_2 * w.z; nrm += texture(normal_2, uv * scales.z).rgb * w.z; orm += orm2 * w.z; wet += wets.z * w.z; }
	if (w.w > 0.004) { albedo += texture(albedo_3, uv * scales.w).rgb * tint_3 * w.w; nrm += texture(normal_3, uv * scales.w).rgb * w.w; orm += orm3 * w.w; wet += wets.w * w.w; }

	// Rock on steep slopes and wherever the builder marked rock (UV.y).
	float cf = max(smoothstep(cliff_start, cliff_start - 0.22, wnormal.y), smoothstep(0.35, 0.7, UV.y + (n3 - 0.5) * 0.3));
	if (cf > 0.004) {
		vec3 pc = wpos * scale_c * vec3(1.0, -1.0, 1.0);
		vec3 ac = tri(albedo_c, tri_w, pc).rgb * tint_c;
		vec3 oc = tri(orm_c, tri_w, pc).rgb;
		cf = clamp(cf * (0.6 + oc.b) , 0.0, 1.0);
		albedo = mix(albedo, ac, cf);
		nrm = mix(nrm, tri(normal_c, tri_w, pc).rgb, cf);
		orm = mix(orm, oc, cf);
		wet *= 1.0 - cf;
	}

	float macro = (n1 * 0.65 + n2 * 0.35) * 2.0 - 1.0;
	albedo *= 1.0 + macro * macro_var;
	albedo = mix(albedo, albedo * vec3(1.07, 1.0, 0.9), clamp(macro, 0.0, 1.0) * macro_var * 1.6);
	albedo = mix(albedo, albedo * vec3(0.9, 0.98, 1.06), clamp(-macro, 0.0, 1.0) * macro_var * 1.6);

	float rough = orm.g;
	vec2 muv = (wpos.xz - map_rect.xy) / map_rect.zw;
	float wmap = texture(water_map, muv).r;

	float snow_amt = 0.0;
	float melted = 0.0;
	float glint = 0.0;
	if (snow > 0.001) {
		float cover = min(dot(w, snow_cover), 1.0);
		float sn = n2 * 0.55 + n3 * 0.45;
		// what people, oxen and sledges have done to it
		float tread = tread_on > 0.5 ? texture(tread_map, muv).r : 0.0;
		float fine = texture(noise_tex, uv * 0.83 + 0.31).g;
		float pock = texture(noise_tex, uv * 0.61 + 0.47).r * 0.6 + texture(noise_tex, uv * 1.37).a * 0.4;
		tread = clamp(tread * (0.75 + 0.6 * n3) + (fine - 0.5) * 0.3 * smoothstep(0.05, 0.3, tread), 0.0, 1.0);
		cover *= 1.0 - 0.35 * smoothstep(0.25, 0.8, tread);
		float base = snow * (0.5 + 0.5 * cover) - snow_thin * smoothstep(0.5, 0.8, n1 * 0.6 + n2 * 0.4) * (1.5 - cover);
		base -= smoothstep(0.7, 1.0, tread + (pock - 0.5) * 0.3) * 0.4;
		for (int i = 0; i < melt_count; i++) {
			float d = length(wpos.xz - melt[i].xy) / max(melt[i].z, 0.1) + (n3 - 0.5) * 0.35;
			melted = max(melted, 1.0 - smoothstep(0.45, 1.0, d));
		}
		base -= melted * 1.6;
		float slope = smoothstep(0.6, 0.84, wnormal.y + (n3 - 0.5) * 0.14);
		snow_amt = smoothstep(0.34, 0.6, base + (sn - 0.5) * 0.5 + (0.5 - orm.b) * 0.45) * slope;
		float trodden = clamp(max(1.0 - cover, tread), 0.0, 1.0);
		vec2 suv = uv * scale_s;
		// the ground under the snow is dead and frozen: brown stalks, grey earth
		float lum = dot(albedo, vec3(0.3, 0.55, 0.15));
		albedo = mix(albedo, winter_ground * (0.55 + lum * 2.2), 0.75 * snow);
		// wind-shaped drifts: broad crests catch the light warm, hollows sit a cold blue-grey
		float drift = texture(noise_tex, wpos.xz * 0.013 + 0.21).g * 0.6 + texture(noise_tex, vec2(wpos.x * 0.05 + wpos.z * 0.02, wpos.z * 0.021)).r * 0.4;
		float ripple = texture(noise_tex, vec2(wpos.x * 0.23 + wpos.z * 0.09, wpos.z * 0.06)).b;
		float crest = smoothstep(0.28, 0.72, drift + (ripple - 0.5) * 0.22);
		vec3 salb = texture(albedo_s, suv).rgb * snow_tint * mix(vec3(0.66, 0.75, 0.92), vec3(1.05, 1.02, 0.96), crest);
		// packed snow is grey and dull; footprints and hoof marks pock the soft edges of the trodden places
		salb = mix(salb, snow_tint * vec3(0.6, 0.62, 0.67) * (0.85 + 0.3 * fine), smoothstep(0.12, 0.6, trodden));
		float prints = smoothstep(0.56, 0.66, pock) * smoothstep(0.05, 0.25, tread) * (1.0 - smoothstep(0.5, 0.85, tread));
		salb *= 1.0 - 0.22 * prints;
		vec3 sorm = texture(orm_s, suv).rgb;
		albedo = mix(albedo, salb, snow_amt);
		nrm = mix(nrm, mix(texture(normal_s, suv).rgb, vec3(0.5, 0.5, 1.0), 0.35 - 0.2 * crest), snow_amt);
		orm = mix(orm, vec3(mix(sorm.r, 1.0, 0.6) * (1.0 - 0.35 * prints), mix(0.62, 0.8, sorm.g), sorm.b), snow_amt);
		rough = orm.g;
		wet *= 1.0 - snow_amt;
		float sp = texture(noise_tex, uv * 1.7 + VIEW.xy * 0.21).a * texture(noise_tex, uv * 4.3 - VIEW.xy * 0.37).r;
		glint = smoothstep(0.5, 0.62, sp) * snow_amt * (1.0 - trodden) * crest;
		rough = mix(rough, 0.12, glint * 0.8);
		// thawed and refrozen mud where the wear is heaviest
		wet = max(wet, (1.0 - snow_amt) * smoothstep(0.7, 1.0, tread) * 0.5);
	}
	float wetness = 0.0;
	float still_pool = 0.0;
	if (cave_floor > 0.001) {
		float flat_floor = smoothstep(0.88, 0.97, wnormal.y);
		// what has come down from the walls lies in long drifts, coarser at their edges
		float lie = n1 * 0.5 + n2 * 0.5 + (n3 - 0.5) * 0.24 + (orm.b - 0.5) * 0.2;
		float drift = smoothstep(0.5, 0.62, lie) * flat_floor * cave_floor * (1.0 - snow_amt);
		vec3 rubble = texture(albedo_c, uv * scale_c * 1.7).rgb * tint_c;
		vec3 clay = mix(rubble, vec3(dot(rubble, vec3(0.3, 0.55, 0.15))) * vec3(1.25, 1.0, 0.76), 0.6) * 0.8;
		albedo = mix(albedo, clay, drift * 0.8);
		nrm = mix(nrm, texture(normal_c, uv * scale_c * 1.7).rgb, drift * 0.8);
		rough = mix(rough, 0.92, drift * 0.7);
		// pools stand where it is lowest, away from the drifts, inside a pale crust that they have left behind
		float low = texture(noise_tex, uv * 0.031 + vec2(0.71, 0.19)).g * 0.86 + n3 * 0.14 + (0.5 - orm.b) * 0.025;
		float hollow = (1.0 - drift) * flat_floor * cave_floor;
		still_pool = smoothstep(0.585, 0.63, low) * hollow;
		float crust = smoothstep(0.545, 0.585, low) * hollow * (1.0 - still_pool);
		albedo = mix(albedo, albedo * vec3(1.5, 1.45, 1.3) + 0.012, crust * 0.65);
		wet = max(wet, smoothstep(0.5, 0.58, low) * hollow * 0.5);
	}
	if (wet > 0.001) {
		float wn = n2 * 0.7 + n3 * 0.3;
		wetness = smoothstep(0.62 - wet * 0.35, 0.8 - wet * 0.3, wn + (0.5 - orm.b) * 0.3) * wet * max(wnormal.y, 0.0);
	}
	wetness = max(wetness, smoothstep(0.05, 0.6, wmap) * (1.0 - smoothstep(water_level + 0.05, water_level + 0.55, wpos.y)) * (1.0 - snow));
	wetness = max(wetness, melted * 0.75 * (1.0 - snow_amt));
	albedo *= mix(1.0, 0.5, wetness);
	rough = mix(rough, 0.1, wetness * 0.9);
	nrm = mix(nrm, vec3(0.5, 0.5, 1.0), wetness * 0.5);
	if (still_pool > 0.001) {
		float flat_eye = 1.0 - clamp(dot(normalize(VIEW), normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)), 0.0, 1.0);
		albedo = mix(albedo, albedo * vec3(0.3, 0.36, 0.36) + vec3(0.02, 0.028, 0.029) * (0.15 + 0.85 * flat_eye * flat_eye), still_pool);
		rough = mix(rough, 0.03, still_pool);
		nrm = mix(nrm, vec3(0.5, 0.5, 1.0), still_pool * 0.97);
		float hush = sin(dot(wpos.xz, vec2(3.1, 2.3)) + TIME * 0.7) * sin(dot(wpos.xz, vec2(-2.2, 3.7)) - TIME * 0.5);
		nrm.xy += hush * 0.006 * still_pool;
	}
	if (rain > 0.001 && wet > 0.001) {
		float pool = dm_puddle(wpos.xz, 0.5 - orm.b, wnormal.y) * (1.0 - snow);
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

	float shade = UV.x * smoothstep(-8.0, -1.2, wpos.y);
	ALBEDO = albedo * shade;
	ROUGHNESS = clamp(rough, 0.03, 1.0);
	METALLIC = 0.0;
	SPECULAR = 0.4 * shade;
	AO = orm.r;
	AO_LIGHT_AFFECT = 0.3;
	NORMAL_MAP = nrm;
	NORMAL_MAP_DEPTH = normal_strength;
	if (snow_amt > 0.001) {
		// light bleeding through the snow pack: shadowed sides of drifts pick up a cold blue
		BACKLIGHT = vec3(0.1, 0.17, 0.3) * snow_amt * shade;
		EMISSION = vec3(0.8, 0.9, 1.0) * glint * sparkle * 0.6 * shade;
	}

	if (caustics > 0.001 && wmap > 0.02) {
		float below = 1.0 - smoothstep(water_level - 0.02, water_level + 0.1, wpos.y);
		float above = (1.0 - below) * (1.0 - smoothstep(water_level, water_level + 2.2, wpos.y)) * 0.3 * (1.0 - smoothstep(0.25, 0.65, abs(wnormal.y)));
		vec2 cuv = mix(wpos.xz, wpos.xy + wpos.zy * vec2(0.7, 0.3), 1.0 - abs(wnormal.y)) * 0.23;
		float c = dm_caustic(cuv, TIME * 0.55);
		float c2 = dm_caustic(cuv * 1.37 + 0.31, TIME * 0.43 + 4.0);
		float k = min(c, c2) * 1.6 + c * 0.35;
		EMISSION = caustic_color * k * caustics * smoothstep(0.02, 0.5, wmap) * (below + above) * shade;
	}
}
