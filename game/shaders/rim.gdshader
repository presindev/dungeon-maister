// Hover / selection highlight used as a material overlay: fresnel rim light plus a faint pulsing fill.
shader_type spatial;
render_mode blend_add, unshaded, depth_draw_never, cull_back, shadows_disabled;

uniform vec3 color : source_color = vec3(1.0, 0.85, 0.5);
uniform float power = 2.6;
uniform float energy = 2.2;
uniform float fill = 0.06;
uniform float pulse = 0.25;

void fragment() {
	float f = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), power);
	float p = 1.0 + pulse * sin(TIME * 4.0);
	ALBEDO = color * (f * energy * p + fill);
	ALPHA = 1.0;
}
