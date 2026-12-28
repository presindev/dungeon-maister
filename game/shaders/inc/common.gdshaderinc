// Shared helpers for the level shaders.

// Animated water caustics (iterative sine warp; tileable in uv, period 1).
float dm_caustic(vec2 uv, float t) {
	vec2 p = mod(uv * 6.28318530718, 6.28318530718) - 250.0;
	vec2 i = p;
	float c = 1.0;
	const float inten = 0.005;
	for (int n = 0; n < 4; n++) {
		float tt = t * (1.0 - (3.5 / float(n + 1)));
		i = p + vec2(cos(tt - i.x) + sin(tt + i.y), sin(tt - i.y) + cos(tt + i.x));
		c += 1.0 / length(vec2(p.x / (sin(i.x + tt) / inten), p.y / (cos(i.y + tt) / inten)));
	}
	c /= 4.0;
	c = 1.17 - pow(c, 1.4);
	return pow(abs(c), 8.0);
}

float dm_luma(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }

// Cutaway weight for wall vertices: `sides` holds "there is playable floor to the N/E/S/W of this wall",
// `cam` is the camera's horizontal view direction (x east, y south).
float dm_cut_weight(vec4 sides, vec2 cam) {
	float w = max(-cam.y, 0.0) * sides.x + max(cam.x, 0.0) * sides.y + max(cam.y, 0.0) * sides.z + max(-cam.x, 0.0) * sides.w;
	return smoothstep(0.3, 0.62, w);
}
