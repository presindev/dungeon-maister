// Floors, walls, cave rock and procedural stonework: world-space triplanar PBR with a noise-masked second
// layer (moss / dirt / damp), macro colour variation against tiling, wetness, water caustics and the
// BG3-style wall cutaway (vertex lowering driven by CUSTOM0 and the camera direction).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/surface.gdshaderinc"
