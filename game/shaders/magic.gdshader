// Emissive magic surfaces. mode 0: a rune circle on a horizontal plane (procedural rings, glyph ticks,
// rotating star). mode 1: a swirling portal veil on a vertical quad.
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

uniform vec3 color : source_color = vec3(0.55, 0.65, 1.0);
uniform float mode = 0.0;
uniform float energy = 4.5;
uniform float seed = 0.0;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;

float ring(float r, float at, float w) { return smoothstep(w, 0.0, abs(r - at)); }

float glyphs(float a, float r, float at, float count, float s) {
	float seg = a / 6.28318 * count;
	float id = floor(seg);
	float f = fract(seg) - 0.5;
	float h = fract(sin(id * 127.1 + s * 31.7) * 43758.5453);
	float h2 = fract(sin(id * 269.5 + s * 17.3) * 43758.5453);
	float rr = (r - at) / 0.035;
	float bar = step(abs(f), 0.08 + 0.25 * h) * step(abs(rr), 1.0);
	float dot_ = step(length(vec2(f * 2.5, rr - (h2 - 0.5))), 0.35 * h2 + 0.1);
	float cross = step(abs(rr - f * 4.0 * (h - 0.5)), 0.22) * step(abs(f), 0.32);
	return clamp(mix(bar, cross, step(0.5, h2)) + dot_ * step(0.3, h), 0.0, 1.0) * step(abs(rr), 1.2);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float a = atan(p.y, p.x) + 3.14159;
	float v = 0.0;
	if (mode < 0.5) {
		float t = TIME * 0.25;
		v += ring(r, 0.93, 0.032) + ring(r, 0.78, 0.02) + ring(r, 0.5, 0.018) + ring(r, 0.2, 0.018);
		v += glyphs(mod(a + t, 6.28318), r, 0.855, 22.0, seed) * 0.9;
		v += glyphs(mod(a - t * 1.7, 6.28318), r, 0.35, 9.0, seed + 3.0) * 0.8;
		// two counter-rotating triangles between the rings
		for (int k = 0; k < 2; k++) {
			float rot = (k == 0 ? t : -t) * 0.8 + float(k) * 1.0472;
			float aa = mod(a + rot, 2.0944) - 1.0472;
			float d = r * cos(aa);
			v += smoothstep(0.022, 0.0, abs(d - 0.39)) * step(r, 0.78);
		}
		float pulse = 0.75 + 0.25 * sin(TIME * 1.7 + seed);
		float haze = smoothstep(1.0, 0.0, r) * 0.22 * (0.6 + 0.4 * texture(noise_tex, UV * 0.6 + TIME * 0.02).r);
		v = (v * pulse + haze) * smoothstep(1.0, 0.96, r);
	} else {
		float t = TIME * 0.35;
		float sw = texture(noise_tex, vec2(a / 6.28318 * 2.0 + r * 0.9 - t, r * 0.7 - t * 0.6)).g;
		float sw2 = texture(noise_tex, vec2(a / 6.28318 * 3.0 - r * 1.3 + t * 1.3, r * 1.1 + t * 0.4)).b;
		vec2 q = UV * 2.0 - 1.0;
		float arch = smoothstep(1.0, 0.75, max(abs(q.x), length(vec2(q.x, max(-q.y - 0.1, 0.0) * 1.1))));
		v = (0.25 + sw * sw2 * 2.6 + smoothstep(0.5, 0.0, r) * 0.5) * arch;
	}
	ALBEDO = color * v * energy;
	ALPHA = clamp(v, 0.0, 1.0);
}
