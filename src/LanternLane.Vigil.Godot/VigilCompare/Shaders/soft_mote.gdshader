shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Soft circular glowing firefly / lantern dust mote billboard shader (zero square quad edges!).

uniform vec3 mote_color : source_color = vec3(1.0, 0.88, 0.56);
uniform float intensity : hint_range(0.0, 2.0) = 0.85;

void vertex() {
	// Camera-facing billboard preserving scale
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(normalize(cross(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[2].xyz)), 0.0),
		vec4(0.0, 1.0, 0.0, 0.0),
		vec4(normalize(INV_VIEW_MATRIX[2].xyz), 0.0),
		MODEL_MATRIX[3]
	);
}

void fragment() {
	float d = length(UV * 2.0 - 1.0);
	float core = smoothstep(0.45, 0.0, d);
	float halo = pow(max(0.0, 1.0 - d), 2.8) * 0.55;
	float a = (core * 0.75 + halo) * intensity;
	if (a < 0.005) {
		discard;
	}
	ALBEDO = mote_color * a;
	ALPHA = a;
}
