// Energy beam / light column on an uncapped CylinderMesh of height 1 (Y = along the beam).
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;

uniform vec4 color : source_color = vec4(0.5, 0.8, 1.0, 1.0);
uniform vec4 core : source_color = vec4(1.0);
uniform float energy = 4.0;
uniform float alpha = 1.0;
uniform float scroll = 3.0;
uniform float noise_scale = 6.0;
uniform float fade_start = 0.1;
uniform float fade_end = 0.1;
uniform float sharp = 2.0;
varying float h;
varying float ang;

float hash2(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash2(i), hash2(i + vec2(1.0, 0.0)), f.x), mix(hash2(i + vec2(0.0, 1.0)), hash2(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	h = VERTEX.y + 0.5;
	ang = atan(VERTEX.z, VERTEX.x);
}

void fragment() {
	float f = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float n = noise(vec2(ang * 2.0, h * noise_scale - TIME * scroll));
	float n2 = noise(vec2(ang * 5.0 + 3.0, h * noise_scale * 2.3 - TIME * scroll * 1.7));
	float a = pow(f, sharp) * (0.45 + 1.6 * n * n2);
	a *= smoothstep(0.0, fade_start + 0.0001, h) * smoothstep(1.0, 1.0 - fade_end - 0.0001, h);
	vec3 c = mix(color.rgb, core.rgb, pow(f, sharp * 3.0));
	ALBEDO = c * energy;
	ALPHA = clamp(a, 0.0, 1.0) * alpha;
}
