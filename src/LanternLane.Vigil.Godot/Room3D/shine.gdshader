shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, shadows_disabled, fog_disabled;

// Forward+ adds light before the picture is brightened for the screen, where the same amount shows much more
uniform float weight = 1.0;

void fragment() {
	ALBEDO = COLOR.rgb * COLOR.a * weight;
	ALPHA = 1.0;
}
