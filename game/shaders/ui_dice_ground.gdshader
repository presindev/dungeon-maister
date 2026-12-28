// Ground decals under a die: a soft contact shadow (mode 0) or a glowing ring (mode 1). Alpha-blended so they
// survive a transparent SubViewport.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;

uniform int mode = 0;
uniform vec4 color : source_color = vec4(0.0, 0.0, 0.0, 0.6);
uniform float strength = 1.0;

void fragment() {
	float d = length(UV - vec2(0.5)) * 2.0;
	float a;
	if (mode == 0) {
		a = smoothstep(1.0, 0.3, d);
	} else {
		float ring = smoothstep(0.70, 0.76, d) * (1.0 - smoothstep(0.79, 0.86, d));
		float halo = smoothstep(0.45, 0.76, d) * (1.0 - smoothstep(0.80, 1.0, d)) * 0.28;
		float haze = ring + halo;
		ring = 0.0;
		a = clamp(ring + haze, 0.0, 1.0);
	}
	ALBEDO = color.rgb;
	ALPHA = a * color.a * strength;
}
