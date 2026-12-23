shader_type spatial;
render_mode cull_disabled, diffuse_burley;

// Curtains and loose pages. The vertex colour carries the cloth's colour; its alpha is how freely that point moves
// (0 at the rod and for paper at rest, 1 at the free hem).
uniform float clock = 0.0;
uniform float amp = 0.05;

void vertex() {
	float loose = COLOR.a;
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float phase = w.x * 1.7 + w.z * 1.3;
	VERTEX.x += loose * amp * sin(clock * 1.1 + phase);
	VERTEX.z += loose * amp * 0.8 * sin(clock * 0.8 + phase * 1.4 + 1.3);
}

void fragment() {
	ALBEDO = pow(COLOR.rgb, vec3(2.2));
	ROUGHNESS = 0.92;
	SPECULAR = 0.15;
}
