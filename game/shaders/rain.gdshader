shader_type spatial;
// Falling rain: an upright streak per particle. Drops stop where a building stands open to the camera: its roof is
// hidden for the player to look in, not gone.
render_mode unshaded, blend_mix, cull_disabled, shadows_disabled, depth_draw_never;

uniform sampler2D streak : source_color, filter_linear_mipmap;
uniform vec4 dry = vec4(0.0); // x0, z0, x1, z1 of the open building

varying vec3 world;

void vertex() {
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[2].xyz));
	vec3 out_dir = normalize(cross(side, vec3(0.0, 1.0, 0.0)));
	float s = length(MODEL_MATRIX[1].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(side * s, 0.0), vec4(0.0, s, 0.0, 0.0), vec4(out_dir * s, 0.0), MODEL_MATRIX[3]);
	world = MODEL_MATRIX[3].xyz;
}

void fragment() {
	if (world.x > dry.x && world.x < dry.z && world.z > dry.y && world.z < dry.w) discard;
	vec4 t = texture(streak, UV);
	ALBEDO = COLOR.rgb * t.rgb;
	ALPHA = COLOR.a * t.a;
}
