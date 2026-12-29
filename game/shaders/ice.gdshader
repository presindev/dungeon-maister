shader_type spatial;
// Frozen water: cloudy grey ice with cracks and trapped bubbles over the shallows, dark clear "black ice" over
// deep water, wind-blown snow drifting in from the banks. Opaque; reads the same water map as the terrain.
render_mode blend_mix, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D water_map : filter_linear, repeat_disable;   // R water presence (blurred), G deep
uniform vec4 map_rect = vec4(0.0, 0.0, 64.0, 64.0);
uniform vec3 shallow_color : source_color = vec3(0.67, 0.73, 0.75);
uniform vec3 deep_color : source_color = vec3(0.11, 0.17, 0.2);
uniform vec3 snow_color : source_color = vec3(0.68, 0.72, 0.79);
uniform float snow_drift = 0.55;
uniform float crack_scale = 0.24;

varying vec3 wpos;

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453);
}

// distance to the nearest Voronoi cell border: thin lines = cracks
float crack(vec2 p) {
	vec2 n = floor(p), f = fract(p);
	vec2 mg = vec2(0.0), mr = vec2(0.0);
	float md = 8.0;
	for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
		vec2 g = vec2(float(i), float(j));
		vec2 r = g + hash2(n + g) - f;
		float d = dot(r, r);
		if (d < md) { md = d; mr = r; mg = g; }
	}
	md = 8.0;
	for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) {
		vec2 g = mg + vec2(float(i), float(j));
		vec2 r = g + hash2(n + g) - f;
		if (dot(mr - r, mr - r) > 0.00001) md = min(md, dot(0.5 * (mr + r), normalize(r - mr)));
	}
	return md;
}

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 uv = wpos.xz;
	vec2 muv = (uv - map_rect.xy) / map_rect.zw;
	vec2 wm = texture(water_map, muv).rg;
	float n1 = texture(noise_tex, uv * 0.031).r;
	float n2 = texture(noise_tex, uv * 0.11 + 0.37).g;
	float n3 = texture(noise_tex, uv * 0.47 + 0.11).b;
	float deep = smoothstep(0.2, 0.7, wm.g + (n1 - 0.5) * 0.5);
	// cloudy patches: white, bubbly ice
	float cloudy = smoothstep(0.42, 0.7, n1 * 0.6 + n2 * 0.4) * (1.0 - deep * 0.75);
	vec3 col = mix(shallow_color * vec3(0.5, 0.58, 0.64), deep_color, deep);   // thin ice over a stream bed is grey-blue, darker than the snow beside it
	col = mix(col, vec3(0.56, 0.64, 0.7), cloudy * 0.5);
	// cracks at two scales; brighter in dark ice, where they catch the light inside
	vec2 warp = (vec2(n1, texture(noise_tex, uv * 0.043 + 0.61).g) - 0.5) * 0.5;
	float c1 = crack(uv * crack_scale + warp);
	float c2 = crack(uv * crack_scale * 3.1 + warp * 2.0 + 13.0);
	float line = (1.0 - smoothstep(0.003, 0.016, c1)) * 0.6 + (1.0 - smoothstep(0.003, 0.03, c2)) * 0.28 * smoothstep(0.4, 0.6, n2);
	float halo = (1.0 - smoothstep(0.0, 0.12, c1)) * 0.07;
	col = mix(col, vec3(0.74, 0.82, 0.87), clamp(line + halo * (0.4 + deep), 0.0, 1.0) * (0.55 + 0.45 * deep));
	// snow: drifts from the banks inward plus wind streaks across the middle
	float bank = 1.0 - smoothstep(0.55, 0.98, wm.r);
	float streak = smoothstep(0.6, 0.8, texture(noise_tex, vec2(uv.x * 0.02 + uv.y * 0.006, uv.y * 0.07)).r * 0.75 + n1 * 0.25);
	float snow = clamp(smoothstep(0.55, 0.95, bank + (n1 - 0.5) * 0.9) * 0.85 + streak * snow_drift * (1.0 - deep * 0.5), 0.0, 1.0);
	col = mix(col, snow_color * (0.92 + 0.1 * n3), snow);
	ALBEDO = col;
	ROUGHNESS = mix(mix(0.5, 0.38, deep) + cloudy * 0.25 + line * 0.3, 0.85, snow);   // wind-scoured, not a mirror: a low sun must not blow out the canal
	METALLIC = 0.0;
	SPECULAR = mix(0.4, 0.3, snow);
	// light scattered inside the ice: a cold glow from below, strongest in clear ice
	BACKLIGHT = vec3(0.08, 0.2, 0.26) * (1.0 - snow);
	SSS_STRENGTH = 0.0;
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 4.0);
	EMISSION = vec3(0.35, 0.5, 0.6) * fres * 0.04 * (1.0 - snow);
}
