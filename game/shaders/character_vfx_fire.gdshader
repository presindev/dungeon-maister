// Boiling fire ball for explosions: noise-displaced sphere that burns away as progress goes 0→1.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;

uniform vec4 tint : source_color = vec4(1.0, 0.45, 0.1, 1.0);
uniform float energy = 6.0;
uniform float progress = 0.0;
varying vec3 lp;

float hash3(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
float noise3(vec3 p) {
	vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash3(i), hash3(i + vec3(1, 0, 0)), f.x), mix(hash3(i + vec3(0, 1, 0)), hash3(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash3(i + vec3(0, 0, 1)), hash3(i + vec3(1, 0, 1)), f.x), mix(hash3(i + vec3(0, 1, 1)), hash3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
float fbm(vec3 p) { return 0.55 * noise3(p) + 0.3 * noise3(p * 2.1 + 5.0) + 0.15 * noise3(p * 4.3 + 11.0); }

void vertex() {
	lp = VERTEX;
	float n = fbm(VERTEX * 5.0 + vec3(0.0, -TIME * 1.2, 0.0));
	float n2 = fbm(VERTEX * 11.0 + vec3(3.0, -TIME * 2.0, 0.0));
	VERTEX += NORMAL * ((n - 0.45) * 0.2 + (n2 - 0.5) * 0.08);
}

void fragment() {
	float n = fbm(lp * 7.0 + vec3(0.0, -TIME * 2.0, TIME * 0.6));
	float heat = n * 1.3 + 0.3 - progress * 1.75;
	float f = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	vec3 c = mix(tint.rgb * vec3(0.7, 0.25, 0.2), tint.rgb, smoothstep(0.0, 0.5, heat));
	c = mix(c, vec3(1.0, 0.85, 0.5), 0.7 * smoothstep(0.6, 1.3, heat));
	ALBEDO = c * energy;
	ALPHA = smoothstep(0.0, 0.3, heat) * (0.25 + 0.75 * f) * smoothstep(1.0, 0.8, progress);
}
