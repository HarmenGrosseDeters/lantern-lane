shader_type spatial;
render_mode cull_disabled, blend_mix, depth_draw_never, diffuse_burley;

// Window panes and cobwebs: the colour and the see-through amount are in the vertex colour.
void fragment() {
	ALBEDO = pow(COLOR.rgb, vec3(2.2));
	ALPHA = COLOR.a;
	ROUGHNESS = 0.25;
}
