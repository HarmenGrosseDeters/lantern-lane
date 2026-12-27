shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Soft Volumetric Moonlight God-Ray & Streetlamp Cone Shader (shared atmosphere layer for Mode A & Mode B).
// Smooth edge fade + soft-knee alpha cap prevents harsh quad edges or white clipping!

uniform vec3 ray_color : source_color = vec3(0.76, 0.88, 0.62);
uniform float intensity : hint_range(0.0, 1.5) = 0.24;
uniform float radial_mode = 0.0; // 0 = vertical tapered light shaft, 1 = soft radial lantern bloom

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float a = 0.0;
	if (radial_mode > 0.5) {
		float d = length(UV * 2.0 - 1.0);
		float g = pow(max(0.0, 1.0 - d), 2.4);
		float pulse = 0.92 + 0.08 * sin(TIME * 4.8 + d * 3.0);
		a = g * intensity * pulse;
	} else {
		float side = smoothstep(0.0, 0.32, UV.x) * smoothstep(1.0, 0.68, UV.x);
		float top_fade = smoothstep(0.0, 0.14, UV.y);
		float bot_fade = smoothstep(1.0, 0.08, UV.y);
		float dust = 0.78 + 0.22 * sin(v_world.x * 1.9 + v_world.y * 1.3 - TIME * 0.65)
		                         * cos(v_world.y * 2.4 - v_world.z * 1.2 + TIME * 0.45);
		a = side * top_fade * bot_fade * dust * intensity * COLOR.a;
	}
	// Soft knee cap keeps beams luminous and ethereal without washing out shadow detail
	a = a / (1.0 + a * 1.4);
	if (a < 0.002) {
		discard;
	}
	ALBEDO = ray_color * a;
	ALPHA = a;
}
