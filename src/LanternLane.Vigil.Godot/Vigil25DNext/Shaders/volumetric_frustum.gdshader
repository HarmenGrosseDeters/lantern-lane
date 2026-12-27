shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Additive 3D Volumetric Light & Soft-Penumbra Shadow Frustum Shader (VolumetricShadowFrustum3d).
// Consumes exact 2D/3D visibility + soft penumbra alpha in COLOR.a and tint in COLOR.rgb.

uniform vec3 tint_color : source_color = vec3(1.0, 0.72, 0.30);
uniform float intensity = 0.38;
uniform float mist_strength = 0.26;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float wisp = 1.0 - mist_strength * 0.5
		+ mist_strength * 0.5 * sin(v_world.x * 1.4 + v_world.y * 0.9 - TIME * 0.7)
		                      * cos(v_world.z * 1.8 - v_world.y * 1.1 + TIME * 0.5);
	float a = clamp(COLOR.a, 0.0, 1.0) * intensity * wisp;
	if (a < 0.003) {
		discard;
	}
	ALBEDO = COLOR.rgb * tint_color * a;
	ALPHA = a;
}
