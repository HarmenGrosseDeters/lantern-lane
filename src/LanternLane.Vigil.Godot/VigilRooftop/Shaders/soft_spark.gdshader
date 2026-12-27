shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, fog_disabled;

// Soft glowing witch broom magical sparks / petals & warm lantern halo (zero harsh quad edges!).

uniform vec3 spark_color : source_color = vec3(0.84, 0.96, 0.46);
uniform float intensity : hint_range(0.0, 2.5) = 1.1;
uniform float mode_diamond : hint_range(0.0, 1.0) = 1.0; // 1 = diamond magical spark, 0 = soft radial orb halo

void vertex() {
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(normalize(cross(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[2].xyz)), 0.0),
		vec4(0.0, 1.0, 0.0, 0.0),
		vec4(normalize(INV_VIEW_MATRIX[2].xyz), 0.0),
		MODEL_MATRIX[3]
	);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float a = 0.0;
	if (mode_diamond > 0.5) {
		float d = abs(p.x) * 1.15 + abs(p.y) * 0.85;
		float core = smoothstep(0.55, 0.0, d);
		float glow = pow(max(0.0, 1.0 - length(p)), 2.2) * 0.45;
		a = (core * 0.9 + glow) * intensity;
	} else {
		float d = length(p);
		a = pow(max(0.0, 1.0 - d), 2.5) * intensity;
	}
	a = a / (1.0 + a * 0.8);
	if (a < 0.004) {
		discard;
	}
	ALBEDO = spark_color * a;
	ALPHA = a;
}
