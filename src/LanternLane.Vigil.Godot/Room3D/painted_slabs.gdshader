shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// the same for a floor whose mesh carries the middle of each slab, see slabs.gdshader
#define FLOOR_SLABS
#define PAINTED
#include "stone.gdshaderinc"
