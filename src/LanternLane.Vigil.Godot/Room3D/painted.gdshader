shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// stone, wood, iron with a painted skin, see Surfaces.cs
#define PAINTED
#include "stone.gdshaderinc"
