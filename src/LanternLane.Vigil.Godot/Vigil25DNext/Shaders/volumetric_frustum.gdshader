shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Additive 3D Volumetric Light & Soft-Penumbra Shadow Frustum Shader (VolumetricShadowFrustum3d).
// Softly caps additive peak opacity so overlapping shafts stay translucent & atmospheric (never blown-out solid white!).

uniform vec3 tint_color : source_color = vec3(1.0, 0.72, 0.30);
uniform float intensity = 0.34;
uniform float mist_strength = 0.26;
uniform float max_alpha : hint_range(0.05, 0.85) = 0.36;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float wisp = 1.0 - mist_strength * 0.5
		+ mist_strength * 0.5 * sin(v_world.x * 1.4 + v_world.y * 0.9 - TIME * 0.7)
		                      * cos(v_world.z * 1.8 - v_world.y * 1.1 + TIME * 0.5);
	float raw = clamp(COLOR.a, 0.0, 1.0) * intensity * wisp;
	// Soft knee compression prevents overlapping additive volumetric wedges from clipping to white #FFFFFF
	float a = raw / (1.0 + raw * 1.25);
	a = min(a, max_alpha);
	if (a < 0.003) {
		discard;
	}
	ALBEDO = COLOR.rgb * tint_color * a;
	ALPHA = a;
}
