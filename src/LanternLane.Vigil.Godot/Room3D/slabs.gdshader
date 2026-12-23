shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// The floor. Its mesh carries the middle of each slab in UV. That needs a shader of its own: with meshes of two formats on one shader,
// Godot 4.8 (Forward+) hung while it prepared the pipelines.
#define FLOOR_SLABS
#include "stone.gdshaderinc"
