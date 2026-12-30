// Falling water and the foam it raises. UV.x runs across (-1..1), UV.y along the way down in metres.
// COLOR.r = how white (0 smooth lip, 1 broken water), COLOR.a = cover. frozen = 1 stands still as ice.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec3 water_color : source_color = vec3(0.3, 0.55, 0.58);
uniform vec3 foam_color : source_color = vec3(0.93, 0.97, 0.98);
uniform float speed = 1.0;
uniform float frozen = 0.0;
uniform float seed = 0.0;
uniform float churn = 0.0;   // 1 = foam lying on the pool: broken patches that boil instead of threads that fall
uniform vec2 stretch = vec2(0.42, 0.07);

varying vec3 wpos;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float t = TIME * speed * (1.0 - frozen);
	vec2 p = vec2(UV.x * 1.6 + seed, UV.y);
	// long threads, finer threads, and lumps that come down with them
	float a = texture(noise_tex, vec2(p.x * stretch.x, p.y * stretch.y - t * 0.55)).a;
	float b = texture(noise_tex, vec2(p.x * stretch.x * 2.7 + 0.31, p.y * stretch.y * 1.7 - t * 0.83)).b;
	float c = texture(noise_tex, vec2(p.x * 0.9 + 0.7, p.y * mix(0.23, 0.05, frozen) - t * 1.25)).a;
	if (churn > 0.5) {
		vec2 w = wpos.xz;
		a = texture(noise_tex, w * 0.21 + vec2(t * 0.09, -t * 0.05)).a;
		b = texture(noise_tex, w * 0.37 - vec2(t * 0.12, t * 0.07)).b;
		c = texture(noise_tex, w * 0.83 + vec2(-t * 0.16, t * 0.21)).a;
	}
	float threads = a * 0.5 + b * 0.3 + c * 0.2;
	float white = smoothstep(0.62 - COLOR.r * 0.34, 0.74 - COLOR.r * 0.12, threads);
	float side = 1.0 - smoothstep(0.55, 1.0, abs(UV.x) + (a - 0.5) * 0.7);
	float body = churn > 0.5 ? 0.0 : mix(0.5, 0.72, COLOR.r);
	float ridge = smoothstep(0.42, 0.72, threads);
	vec3 ice = mix(vec3(0.2, 0.36, 0.46), vec3(0.66, 0.78, 0.85), ridge);
	ALBEDO = mix(mix(water_color, foam_color, white), ice, frozen);
	ALPHA = clamp(mix(body + white * mix(0.5, 0.95, churn), 0.94, frozen) * side * COLOR.a, 0.0, 1.0);
	ROUGHNESS = mix(mix(0.12, 0.65, white), 0.2 + ridge * 0.35, frozen);
	SPECULAR = 0.5;
	vec3 n = normalize(vec3((a - 0.5) * 1.4 + (c - 0.5) * 0.5, (b - 0.5) * 0.35, 1.0));
	NORMAL = normalize(TANGENT * n.x + BINORMAL * n.y + NORMAL * n.z);
	BACKLIGHT = vec3(0.25, 0.32, 0.34) * (1.0 - white * 0.4) * (1.0 - frozen * 0.7);
}
