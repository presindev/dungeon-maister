// Tactical ground overlays (unshaded, drawn over the floor with a soft depth fade).
// mode 0: cell area  - UV = position inside the cell, COLOR.rgba = 1 where the N/E/S/W edge is a border.
// mode 1: path ribbon - UV.x = distance along the path (m), UV.y = 0..1 across.
// mode 2: ring        - UV = 0..1 quad; animated selection / target ring.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform int mode = 0;
uniform vec4 tint : source_color = vec4(0.3, 0.7, 1.0, 1.0);
uniform float fill = 0.16;
uniform float edge = 0.9;
uniform float energy = 1.6;
uniform float speed = 1.0;
uniform float dashed = 0.0;
uniform float total_length = 100.0;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;

varying vec3 world_pos;

void vertex() { world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	float a = 0.0;
	float glow = 1.0;
	if (mode == 0) {
		vec2 uv = UV;
		float w = 0.07;
		float n = COLOR.r * smoothstep(w, 0.0, uv.y);
		float e = COLOR.g * smoothstep(1.0 - w, 1.0, uv.x);
		float s = COLOR.b * smoothstep(1.0 - w, 1.0, uv.y);
		float wst = COLOR.a * smoothstep(w, 0.0, uv.x);
		float border = max(max(n, e), max(s, wst));
		// inner glow fading from borders
		float w2 = 0.5;
		float soft = max(max(COLOR.r * (1.0 - uv.y / w2), COLOR.g * (1.0 - (1.0 - uv.x) / w2)), max(COLOR.b * (1.0 - (1.0 - uv.y) / w2), COLOR.a * (1.0 - uv.x / w2)));
		soft = clamp(soft, 0.0, 1.0);
		// faint cell grid dots at corners
		vec2 g = abs(uv - 0.5) * 2.0;
		float corner = smoothstep(0.9, 1.0, g.x) * smoothstep(0.9, 1.0, g.y) * 0.35;
		float breathe = 0.85 + 0.15 * sin(TIME * 2.0 * speed + (world_pos.x + world_pos.z) * 0.35);
		a = (fill + soft * soft * fill * 1.7) * breathe + border * edge + corner * fill * 2.0;
		glow = 1.0 + border * 1.2;
	} else if (mode == 1) {
		float across = abs(UV.y - 0.5) * 2.0;
		float body = smoothstep(1.0, 0.72, across);
		float core = smoothstep(0.55, 0.0, across);
		float along = UV.x * 1.6 - TIME * 1.6 * speed;
		float chev = fract(along + across * 0.45);
		float pattern = mix(1.0, smoothstep(0.0, 0.12, chev) * smoothstep(0.62, 0.5, chev), max(dashed, 0.55));
		float head = smoothstep(0.0, 0.35, UV.x) * 1.0;
		a = body * (0.3 + 0.7 * pattern) * head;
		glow = 1.0 + core * 0.9;
	} else {
		vec2 p = UV * 2.0 - 1.0;
		float r = length(p);
		float ang = atan(p.y, p.x);
		float ring = smoothstep(0.08, 0.0, abs(r - 0.86));
		float inner = smoothstep(0.035, 0.0, abs(r - 0.7)) * 0.6 * step(0.0, sin(ang * 6.0 + TIME * 1.5 * speed));
		float haze = smoothstep(1.0, 0.3, r) * fill;
		float pulse = 0.85 + 0.15 * sin(TIME * 3.0 * speed);
		a = (ring * pulse + inner + haze) * step(r, 1.0);
		glow = 1.0 + ring;
	}
	// soften where the overlay dips into geometry
	float d = texture(depth_tex, SCREEN_UV).r;
	vec4 v = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, d, 1.0);
	float scene_z = -v.z / v.w;
	float fade = clamp((scene_z + VERTEX.z) * 6.0 + 1.0, 0.0, 1.0);
	ALBEDO = tint.rgb * energy * glow;
	ALPHA = clamp(a, 0.0, 1.0) * tint.a * fade;
}
