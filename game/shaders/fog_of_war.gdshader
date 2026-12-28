// Fog of war: a full-screen pass that multiplies the lit scene towards a cool, desaturated dark wherever the
// world position (reconstructed from depth) is unexplored or not currently visible. Driven by a small texture
// (R = explored, G = visible; one texel per grid cell, bilinear) that FogOfWar.cs animates.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D state_tex : filter_linear, repeat_disable;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec4 map_rect = vec4(0.0, 0.0, 1.0, 1.0); // origin xz, size xz (metres)
uniform vec3 unexplored_color : source_color = vec3(0.012, 0.016, 0.026);
uniform float remembered_light = 0.36;   // brightness of explored-but-not-visible ground
uniform float remembered_desat = 0.75;
uniform float outside = 1.0;             // 1: world outside the map counts as visible (outdoor margin); 0: unexplored
uniform float strength = 1.0;

void vertex() { POSITION = vec4(VERTEX.xy, 1.0, 1.0); }

void fragment() {
	float depth = texture(depth_tex, SCREEN_UV).r;
	vec4 ndc = vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	vec4 view = INV_PROJECTION_MATRIX * ndc;
	view.xyz /= view.w;
	vec3 world = (INV_VIEW_MATRIX * vec4(view.xyz, 1.0)).xyz;
	vec3 scene = texture(screen_tex, SCREEN_UV).rgb;

	// Soft, slightly wobbly edge so the fog boundary never shows the grid.
	vec2 wob = (texture(noise_tex, world.xz * 0.045 + TIME * 0.008).rg - 0.5) * 1.3;
	vec2 uv = (world.xz + wob - map_rect.xy) / map_rect.zw;
	vec2 st = texture(state_tex, uv).rg;
	float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
	st = mix(vec2(outside), st, inside);
	float explored = smoothstep(0.25, 0.75, st.r);
	float visible = smoothstep(0.25, 0.75, st.g);
	// Sky/void pixels (far plane) stay untouched outdoors.
	float far = step(depth, 0.000001);

	float luma = dot(scene, vec3(0.2126, 0.7152, 0.0722));
	vec3 remembered = mix(scene, vec3(luma) * vec3(0.82, 0.9, 1.08), remembered_desat) * remembered_light;
	float drift = texture(noise_tex, world.xz * 0.02 + vec2(TIME * 0.006, -TIME * 0.004)).b;
	vec3 unexplored = unexplored_color * (0.7 + 0.6 * drift);
	vec3 c = mix(unexplored, mix(remembered, scene, visible), explored);
	float amount = strength * (1.0 - far * outside);
	ALBEDO = c;
	ALPHA = amount * (1.0 - visible * explored);
}
