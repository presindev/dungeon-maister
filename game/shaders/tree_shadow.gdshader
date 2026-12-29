// What a tree throws its shadow with: trunk and leaf cards as plain solid triangles (LevelBuilder.TreeShadow.cs).
// No alpha test and no discard on purpose: either one stops the GPU from skipping hidden pixels, and a wood fills
// the shadow map many times over. UV.x is 1 on leaves; they sway exactly as foliage.gdshader does.
shader_type spatial;
render_mode cull_disabled, unshaded;

uniform vec2 wind_dir = vec2(0.8, 0.6);
uniform float wind_strength = 0.16;
uniform float wind_speed = 1.3;
uniform float sway_scale = 0.3;

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 origin = MODEL_MATRIX[3].xyz;
	float h = clamp(VERTEX.y * sway_scale, 0.0, 1.0);
	h *= h;
	float t = TIME * wind_speed;
	float ph = origin.x * 0.31 + origin.z * 0.23;
	float sway = sin(t + ph) * 0.6 + sin(t * 2.3 + ph * 1.7 + 1.3) * 0.28
		+ sin(t * 5.1 + wp.x * 2.1 + wp.z * 1.7 + wp.y * 1.3) * 0.1;
	vec3 offs = vec3(wind_dir.x, 0.0, wind_dir.y) * sway * wind_strength * h * UV.x;
	offs.y = -abs(sway) * wind_strength * h * 0.25 * UV.x;
	float s2 = dot(MODEL_MATRIX[0].xyz, MODEL_MATRIX[0].xyz);
	VERTEX += (vec4(offs, 0.0) * MODEL_MATRIX).xyz / max(s2, 0.0001);
}

void fragment() { ALBEDO = vec3(0.0); }
