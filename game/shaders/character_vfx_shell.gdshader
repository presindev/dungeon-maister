// Fresnel shell with a hex lattice, for wards (Shield, Mage Armor, Shield of Faith). Use on sphere/capsule meshes.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;

uniform vec4 color : source_color = vec4(0.4, 0.6, 1.0, 1.0);
uniform float energy = 3.0;
uniform float alpha = 1.0;
uniform float fresnel_power = 2.5;
uniform float hex_scale = 9.0;
uniform float hex_strength = 0.7;
uniform float base = 0.03;
uniform float sweep = 1.2;   // 0..1.2 reveal from the bottom up (1.2 = fully shown)
uniform float pulse = -1.0;  // 0..1: a bright band travelling up; <0 off

float hexd(vec2 p) { p = abs(p); return max(dot(p, normalize(vec2(1.0, 1.7320508))), p.x); }
float hash2(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	vec2 uv = UV * vec2(2.0 * hex_scale, hex_scale);
	vec2 rr = vec2(1.0, 1.7320508);
	vec2 hh = rr * 0.5;
	vec2 a = mod(uv, rr) - hh;
	vec2 b = mod(uv - hh, rr) - hh;
	vec2 gv = dot(a, a) < dot(b, b) ? a : b;
	vec2 id = uv - gv;
	float d = 0.5 - hexd(gv);
	float edge = smoothstep(0.07, 0.0, d);
	float flick = step(0.82, hash2(id + floor(TIME * 5.0))) * smoothstep(0.0, 0.3, d);
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), fresnel_power);
	float v = fres + hex_strength * (edge * (0.25 + fres) + flick * 0.35) + base;
	float up = 1.0 - UV.y;
	if (pulse >= 0.0) v += smoothstep(0.12, 0.0, abs(up - pulse)) * (0.6 + edge);
	v *= 1.0 - smoothstep(sweep - 0.15, sweep, up);
	ALBEDO = color.rgb * energy;
	ALPHA = clamp(v, 0.0, 1.0) * alpha;
}
