// Dungeon mAIster — translucent fresnel body: shadows/ghouls-as-shades, invisibility, deep stealth.
shader_type spatial;
render_mode blend_mix, depth_prepass_alpha, cull_back, shadows_disabled, specular_disabled, ambient_light_disabled;

uniform sampler2D albedo_tex : source_color, hint_default_white, filter_linear_mipmap;
uniform vec3 body_color : source_color = vec3(0.02, 0.02, 0.04);
uniform vec3 edge_color : source_color = vec3(0.45, 0.3, 0.9);
uniform float body_alpha = 0.55;
uniform float edge_energy = 2.5;
uniform float edge_power = 2.0;
uniform float texture_mix = 0.0;   // how much of the original albedo shows through
uniform float wobble = 0.0;        // vertex shimmer
instance uniform vec4 rim_color : source_color = vec4(0.0);
instance uniform vec4 overlay : source_color = vec4(0.0);
instance uniform float fade = 1.0;
instance uniform float dissolve = 0.0;
instance uniform vec4 dissolve_edge : source_color = vec4(1.0, 0.55, 0.15, 1.0);

varying vec3 v_local;

void vertex() {
	v_local = VERTEX;
	if (wobble > 0.0) {
		VERTEX += NORMAL * wobble * sin(TIME * 2.3 + VERTEX.y * 9.0 + VERTEX.x * 5.0);
	}
}

void fragment() {
	float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fres = pow(1.0 - ndv, edge_power);
	vec3 tex = texture(albedo_tex, UV).rgb;
	float flow = 0.5 + 0.5 * sin(v_local.y * 7.0 - TIME * 1.7 + sin(v_local.x * 11.0 + TIME));
	ALBEDO = mix(body_color, tex, texture_mix);
	EMISSION = edge_color * edge_energy * fres * (0.7 + 0.3 * flow)
		+ rim_color.rgb * rim_color.a * pow(1.0 - ndv, 2.2) * 2.2 + overlay.rgb * overlay.a * 0.5;
	float a = clamp(body_alpha * (0.75 + 0.25 * flow) + fres, 0.0, 1.0) * fade;
	a *= 1.0 - smoothstep(0.0, 1.0, dissolve * 1.2 - (0.5 + 0.5 * sin(v_local.y * 13.0 + v_local.x * 7.0)) * 0.2);
	ALPHA = a;
}
