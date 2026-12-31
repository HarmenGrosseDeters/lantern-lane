shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// drawn sheets that lie or hang about: a cell of one picture on every sheet; what is black in the picture is not there
uniform sampler2D paint : source_color, filter_linear_mipmap_anisotropic, repeat_disable;

void fragment() {
	vec3 c = texture(paint, UV).rgb;
	if (max(c.r, max(c.g, c.b)) < 0.035) discard;
	// both sides of a sheet are lit
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
	ALBEDO = c * COLOR.rgb;
	ROUGHNESS = 0.92;
	SPECULAR = 0.2;
}
