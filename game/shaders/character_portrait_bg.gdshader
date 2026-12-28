// Painted vignette backdrop for bust portraits (PortraitStudio).
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 tint : source_color = vec3(0.25, 0.3, 0.4);
uniform float seed = 0.0;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { float a = 0.5; float s = 0.0; for (int i = 0; i < 5; i++) { s += a * noise(p); p = p * 2.03 + 17.0; a *= 0.5; } return s; }

void fragment() {
	vec2 uv = UV - 0.5;
	// brush strokes: stretched noise along a slanted direction
	vec2 q = vec2(uv.x * 0.9 + uv.y * 0.5, uv.y * 3.2 - uv.x * 1.4) * 4.0 + seed;
	float strokes = fbm(q) * 0.6 + fbm(q * 2.7 + 9.0) * 0.4;
	float glow = smoothstep(0.75, 0.0, length(uv - vec2(0.06, 0.08)));
	float vig = smoothstep(0.78, 0.25, length(uv));
	vec3 col = tint * (0.25 + 0.95 * glow) * (0.72 + 0.56 * strokes);
	col = mix(col, col * vec3(1.15, 1.05, 0.9), strokes * glow);
	col *= mix(0.22, 1.0, vig);
	ALBEDO = col;
}
