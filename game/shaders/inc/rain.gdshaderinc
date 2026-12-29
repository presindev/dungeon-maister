// Raindrops on standing water: rings that open and die, one drop per cell and beat, in three offset layers.
// Returns a slope to add to a surface normal (xz) and, in z, how bright the splash itself is.
uniform float rain = 0.0;

float dm_rain_hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

vec3 dm_rain_rings(vec2 p, float time) {
	vec3 sum = vec3(0.0);
	for (int layer = 0; layer < 3; layer++) {
		float size = 0.55 + 0.17 * float(layer);
		vec2 q = p / size + vec2(float(layer) * 7.31, float(layer) * 3.77);
		vec2 cell = floor(q);
		float beat = time * (1.15 + 0.2 * float(layer)) + dm_rain_hash(cell + 9.7) * 5.0;
		float turn = floor(beat), age = fract(beat);
		float pick = dm_rain_hash(cell + turn * 0.618);
		if (pick > rain) continue;
		vec2 centre = 0.3 + 0.4 * vec2(dm_rain_hash(cell + turn * 1.7), dm_rain_hash(cell * 1.3 + turn * 2.3));
		vec2 d = fract(q) - centre;
		float r = length(d);
		float front = age * 0.3;
		float w = (r - front) * 34.0;
		float ring = sin(w) * exp(-w * w * 0.12) * (1.0 - age) * (1.0 - age);
		sum.xy += (r > 0.001 ? d / r : vec2(0.0)) * ring;
		sum.z += exp(-r * r * 900.0) * step(age, 0.12);
	}
	return sum;
}

float dm_rain_noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(dm_rain_hash(i), dm_rain_hash(i + vec2(1.0, 0.0)), f.x), mix(dm_rain_hash(i + vec2(0.0, 1.0)), dm_rain_hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

// Standing water while it rains, 0..1: broad shallow pools on level ground that fill the joints and hollows first.
float dm_puddle(vec2 p, float hollow, float up) {
	float n = dm_rain_noise(p * 0.45) * 0.62 + dm_rain_noise(p * 1.3 + 17.0) * 0.28 + dm_rain_noise(p * 4.1) * 0.10;
	return smoothstep(0.55, 0.63, n + hollow * 0.22 + (rain - 0.55) * 0.12) * smoothstep(0.93, 0.985, up);
}
