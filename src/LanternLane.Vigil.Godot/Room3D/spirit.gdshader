shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_always, blend_mix;

uniform vec4 deep : source_color = vec4(0.06, 0.20, 0.42, 1.0);
uniform vec4 light : source_color = vec4(0.45, 0.92, 1.0, 1.0);
uniform float glow = 1.0;
uniform float breath = 1.0;
uniform vec3 seen_through = vec3(0.0, -100.0, 0.0);

void fragment() {
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	float rim = pow(1.0 - facing, 1.6);
	float slope = 0.5 + 0.5 * normalize(NORMAL).y;
	ALBEDO = mix(deep.rgb, light.rgb, clamp(rim * 0.95 + slope * slope * 0.34, 0.0, 1.0)) * glow * COLOR.rgb;
	ALPHA = COLOR.a * mix(0.93, 1.0, rim) * breath;
	if (seen_through.y > -50.0) {
		// a ghost between the camera and the hunter turns thin where it would hide them
		vec3 f = (VIEW_MATRIX * vec4(seen_through, 1.0)).xyz;
		if (VERTEX.z > f.z + 0.35) {
			ALPHA *= mix(0.22, 1.0, smoothstep(0.35, 0.80, distance(VERTEX.xy * (f.z / VERTEX.z), f.xy)));
		}
	}
}
