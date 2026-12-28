// Spectral solid (Spiritual Weapon): tinted body, bright fresnel rim, rising scan shimmer.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;

uniform vec4 color : source_color = vec4(0.4, 0.8, 1.0, 1.0);
uniform vec4 rim : source_color = vec4(1.0, 0.95, 0.7, 1.0);
uniform float energy = 3.0;
uniform float alpha = 1.0;
varying float wy;

void vertex() { wy = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y; }

void fragment() {
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0);
	float scan = 0.5 + 0.5 * sin(wy * 22.0 - TIME * 5.0);
	ALBEDO = (color.rgb * (0.45 + 0.25 * scan) + rim.rgb * fres * 1.6) * energy;
	ALPHA = clamp(0.5 + fres, 0.0, 1.0) * alpha;
}
