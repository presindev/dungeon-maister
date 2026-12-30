// Patches of moss, grass, leaves or dirt lying on a paved floor. Blended in their own pass: cutting them out of the
// opaque pass left their full outline in the depth prepass, and the floor under the cut-away part was never drawn.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_burley, specular_schlick_ggx;
#define OVERLAY
#include "res://shaders/surface.gdshaderinc"
