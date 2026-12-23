shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, shadows_disabled;

void fragment() {
	ALBEDO = COLOR.rgb * COLOR.a;
	ALPHA = 1.0;
}
