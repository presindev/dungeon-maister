// Flat procedural ring / arcane circle. Put on a Y-facing quad; radius and width are in 0..1 of the half-size.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 color : source_color = vec4(1.0);
uniform float energy = 3.0;
uniform float alpha = 1.0;
uniform float radius = 0.8;
uniform float width = 0.08;
uniform float fill = 0.0;      // soft glow inside the ring
uniform float runes = 0.0;     // rune band + inscribed hexagram
uniform float spin = 0.0;      // rad/s
uniform float segments = 0.0;  // >0: dashed ring

float hash1(float n) { return fract(sin(n * 127.1) * 43758.5453); }

float poly(float a, float r, float n, float rad, float w) {
	float seg = 6.2831853 / n;
	float d = cos(3.14159265 / n) / cos(mod(a, seg) - seg * 0.5) * rad;
	return smoothstep(w, 0.0, abs(r - d));
}

void fragment() {
	vec2 p = (UV - 0.5) * 2.0;
	float r = length(p);
	float a = atan(p.y, p.x) + spin * TIME + 3.14159265;
	float band = smoothstep(width, 0.0, abs(r - radius)) + 0.3 * smoothstep(width * 3.5, 0.0, abs(r - radius));
	if (segments > 0.5) {
		float s = fract(a / 6.2831853 * segments);
		band *= smoothstep(0.0, 0.12, s) * smoothstep(1.0, 0.7, s);
	}
	float v = band;
	if (runes > 0.001) {
		float rr = radius * 0.82;
		float bw = radius * 0.085;
		float t = a / 6.2831853 * 28.0;
		float h = hash1(floor(t));
		float fa = fract(t);
		float inband = smoothstep(bw, bw * 0.7, abs(r - rr));
		float gy = (r - rr) / bw;
		float stroke = step(abs(fa - 0.5), 0.07 + 0.28 * h) * step(abs(gy - (h - 0.5) * 1.2), 0.22);
		stroke += step(abs(fa - 0.25 - 0.5 * hash1(floor(t) + 9.0)), 0.07) * step(abs(gy), 0.8);
		v += runes * inband * clamp(stroke, 0.0, 1.0);
		v += runes * 0.9 * smoothstep(width * 0.5, 0.0, abs(r - radius * 0.70));
		float pw = width * 0.35;
		float a2 = atan(p.y, p.x) - spin * TIME * 0.6 + 3.14159265;
		float star = poly(a2, r, 3.0, radius * 0.70, pw) + poly(a2 + 3.14159265, r, 3.0, radius * 0.70, pw);
		v += runes * 0.8 * star * step(r, radius * 0.70);
		v += runes * 0.7 * smoothstep(width * 0.4, 0.0, abs(r - radius * 0.32));
	}
	v += fill * smoothstep(radius, 0.0, r);
	v *= smoothstep(1.0, 0.94, r);
	ALBEDO = color.rgb * energy;
	ALPHA = clamp(v, 0.0, 1.0) * alpha * color.a;
}
