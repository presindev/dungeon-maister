// Shared by everything tall that can stand between the camera and the party (tree crowns, trunks, margin
// forest): fragments inside a cone from the camera to the focus are cut away, so the party is never hidden.
// The cut is a clean circle on screen; only a rim a few pixels wide is dithered to soften the edge.
// LevelView feeds the uniforms every frame (LevelBuilder.OccludeMaterials).
uniform vec3 occ_cam = vec3(0.0, 50.0, 0.0);
uniform vec3 occ_focus = vec3(0.0);
uniform float occ_on = 0.0;        // 0 = never cut
uniform float occ_radius = 0.2;    // cone slope: clear radius per metre from the camera

float occ_fade(vec3 wp) {
	if (occ_on < 0.001) return 0.0;
	vec3 target = occ_focus + vec3(0.0, 0.9, 0.0);
	vec3 ab = target - occ_cam;
	float len = length(ab);
	vec3 dir = ab / max(len, 0.001);
	float t = dot(wp - occ_cam, dir);
	if (t <= 0.5 || t > len + 4.0) return 0.0;
	float d = length(wp - occ_cam - dir * t);
	float r = occ_radius * t;
	float k = 1.0 - smoothstep(r * 0.965, r, d);
	// only what rises above the party: the ground, grass and people's feet stay
	k *= step(occ_focus.y + 1.7, wp.y);
	// behind the party plane the cut closes quickly, so the tree the party stands against keeps its trunk
	k *= 1.0 - smoothstep(len + 0.5, len + 4.0, t) * step(wp.y, occ_focus.y + 3.0);
	return k * occ_on;
}

// A whole tree standing close to the lens goes at once, crown and trunk together: judged by its foot, so nothing is
// left hanging in the air at the edge of the picture. `origin` is the plant's own foot (MODEL_MATRIX[3]).
float occ_tree(vec3 origin, vec3 wp) {
	if (occ_on < 0.001) return 0.0;
	float full = length((occ_focus - occ_cam).xz);
	float k = 1.0 - smoothstep(full * 0.56, full * 0.62, length((origin - occ_cam).xz));
	return k * step(occ_focus.y + 1.7, wp.y) * occ_on;
}

float occ_dither(vec2 frag) {
	return fract(52.9829189 * fract(dot(floor(frag), vec2(0.06711056, 0.00583715))));
}
