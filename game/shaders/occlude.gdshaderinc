// Shared by everything tall that can stand between the camera and the party (tree crowns, trunks, margin
// forest): fragments inside a cone from the camera to the focus dissolve with a screen-door dither, so the
// party is never hidden. LevelView feeds the three uniforms every frame (LevelBuilder.OccludeMaterials).
uniform vec3 occ_cam = vec3(0.0, 50.0, 0.0);
uniform vec3 occ_focus = vec3(0.0);
uniform float occ_on = 0.0;        // 0 = never fade
uniform float occ_radius = 0.17;   // cone slope: clear radius per metre from the camera
uniform float occ_clear = 6.5;     // metres round the focus where anything overhead opens up

float occ_fade(vec3 wp) {
	if (occ_on < 0.001) return 0.0;
	vec3 target = occ_focus + vec3(0.0, 0.9, 0.0);
	vec3 ab = target - occ_cam;
	float len = length(ab);
	vec3 dir = ab / max(len, 0.001);
	float t = dot(wp - occ_cam, dir);
	if (t <= 0.5) return 0.0;
	float d = length(wp - occ_cam - dir * t);
	float r = occ_radius * t + 0.3;
	float k = 1.0 - smoothstep(r * 0.62, r, d);
	// only what is in front of the party, and only what rises above it
	k *= clamp((len - 0.6 - t) / 1.6, 0.0, 1.0);
	k *= smoothstep(occ_focus.y + 0.5, occ_focus.y + 1.5, wp.y);
	// a crown right over the party opens up as a whole, so the people standing with it show too
	float over = 1.0 - smoothstep(occ_clear * 0.6, occ_clear, length(wp.xz - occ_focus.xz));
	over *= smoothstep(occ_focus.y + 1.9, occ_focus.y + 3.2, wp.y) * step(t, len);
	return max(k, over) * occ_on;
}

float occ_dither(vec2 frag) {
	return fract(52.9829189 * fract(dot(floor(frag), vec2(0.06711056, 0.00583715))));
}
