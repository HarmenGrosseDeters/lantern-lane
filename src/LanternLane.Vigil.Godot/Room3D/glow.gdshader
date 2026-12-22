shader_type spatial;
render_mode unshaded, cull_disabled;

uniform float strength = 1.0;

void fragment() {
	ALBEDO = COLOR.rgb * strength;
}
