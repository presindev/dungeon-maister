// Sweeping crescent for melee swings. Quad local +X (UV.x→1) is the swing's forward direction.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 color : source_color = vec4(1.0, 0.95, 0.8, 1.0);
uniform float energy = 5.0;
uniform float alpha = 1.0;
uniform float progress = 0.0;
uniform bool wall = false;      // true on the upright cylinder band that gives the arc height
uniform float wall_half = 0.15;
varying vec3 lv;

void vertex() { lv = VERTEX; }

void fragment() {
	vec2 p = (UV - 0.5) * 2.0;
	float r = length(p);
	float a = atan(p.y, p.x);
	float head = mix(-1.1, 1.7, progress);
	float along = head - a;
	float m = smoothstep(0.0, 0.12, along) * smoothstep(1.9, 0.0, along);
	float w = 0.24 * smoothstep(1.9, 0.2, along) + 0.02;
	float rr = 0.80 - along * 0.03;
	float band = smoothstep(w, 0.0, rr - r) * step(r, rr) + smoothstep(0.03, 0.0, r - rr) * step(rr, r);
	float hot = smoothstep(0.05, 0.0, abs(r - rr));
	if (wall) {
		a = atan(lv.z, lv.x);
		along = head - a;
		m = smoothstep(0.0, 0.12, along) * smoothstep(1.9, 0.0, along);
		float across = abs(lv.y) / wall_half;
		float wn = smoothstep(1.9, 0.2, along) + 0.06;
		band = smoothstep(wn, 0.0, across) * 0.8;
		hot = smoothstep(0.25, 0.0, across);
	}
	ALBEDO = mix(color.rgb, vec3(1.0), hot * 0.8) * energy;
	ALPHA = clamp(band * m, 0.0, 1.0) * alpha;
}
