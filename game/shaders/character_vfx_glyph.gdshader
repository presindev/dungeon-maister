// Procedural status glyphs: 0 crescent moon, 1 four-point star, 2 padlock sigil, 3 heater shield. Billboarded unless billboard=false.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 color : source_color = vec4(0.7, 0.6, 1.0, 1.0);
uniform float energy = 4.0;
uniform float alpha = 1.0;
uniform int glyph = 0;
uniform bool billboard = true;

void vertex() {
	if (billboard) {
	vec3 sc = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * sc.x, INV_VIEW_MATRIX[1] * sc.y, INV_VIEW_MATRIX[2] * sc.z, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	}
}

void fragment() {
	vec2 p = (UV - 0.5) * 2.0;
	p.y = -p.y;
	float v = 0.0;
	if (glyph == 0) {
		float d1 = length(p) - 0.62;
		float d2 = length(p - vec2(0.30, 0.16)) - 0.54;
		float m = smoothstep(0.03, -0.03, d1) * smoothstep(-0.03, 0.03, d2);
		v = m + 0.25 * smoothstep(0.95, 0.2, length(p));
	} else if (glyph == 1) {
		vec2 q = abs(p);
		float s = smoothstep(0.02, 0.0, q.x * q.y - 0.012) * smoothstep(0.9, 0.3, length(p));
		v = s + 0.5 * smoothstep(0.35, 0.0, length(p));
	} else if (glyph == 3) {
		float hw = 0.62 * (p.y > -0.1 ? 1.0 : sqrt(max(0.0, 1.0 - pow((p.y + 0.1) / 0.85, 2.0))));
		float d = max(abs(p.x) - hw, p.y - 0.75);
		float inside = smoothstep(0.02, -0.02, d);
		float edge = inside * smoothstep(-0.13, -0.05, d);
		float cross = step(abs(p.x), 0.07) * step(abs(p.y + 0.05), 0.5) + step(abs(p.y - 0.15), 0.07) * step(abs(p.x), 0.36);
		v = edge + inside * (0.18 + 0.6 * clamp(cross, 0.0, 1.0));
	} else {
		float ring = smoothstep(0.06, 0.0, abs(length(p - vec2(0.0, 0.25)) - 0.3)) * step(0.2, p.y);
		vec2 b = abs(p - vec2(0.0, -0.2)) - vec2(0.42, 0.3);
		float box = smoothstep(0.03, -0.03, max(b.x, b.y));
		float key = smoothstep(0.1, 0.07, length(p - vec2(0.0, -0.15)));
		v = ring + box * (1.0 - key) + 0.2 * smoothstep(1.0, 0.2, length(p));
	}
	ALBEDO = color.rgb * energy;
	ALPHA = clamp(v, 0.0, 1.0) * alpha;
}
