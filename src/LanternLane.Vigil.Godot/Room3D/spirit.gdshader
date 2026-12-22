shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_always, blend_mix;

uniform vec4 deep : source_color = vec4(0.06, 0.20, 0.42, 1.0);
uniform vec4 light : source_color = vec4(0.45, 0.92, 1.0, 1.0);
uniform float glow = 1.0;

void fragment() {
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	float rim = pow(1.0 - facing, 1.6);
	float slope = 0.5 + 0.5 * normalize(NORMAL).y;
	ALBEDO = mix(deep.rgb, light.rgb, clamp(rim * 0.95 + slope * slope * 0.34, 0.0, 1.0)) * glow * COLOR.rgb;
	ALPHA = COLOR.a * mix(0.93, 1.0, rim);
}
