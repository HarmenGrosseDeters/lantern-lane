// The same layer for BouncedLight.cs: its colour as it is lit, and in alpha how much it is in the way.
shader_type canvas_item;
render_mode unshaded, blend_disabled;
#define FOR_BOUNCE
#include "res://Side2D/Shaders/layer.gdshaderinc"
