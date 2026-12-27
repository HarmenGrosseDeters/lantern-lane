shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

// Rain-slick puddle & flooded-crypt planar reflection surface with concentric rain ripples,
// eerie yellow-green moonlit sky mirror sheen, and shimmering warm amber lantern reflection!

uniform vec3 sky_reflect_color : source_color = vec3(0.52, 0.60, 0.42);
uniform vec3 deep_water_color : source_color = vec3(0.08, 0.07, 0.13);
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.2;
uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// Procedural concentric raindrop ripples across the wet stone floor
	vec2 p = v_world.xz;
	float r1 = sin(length(fract(p * 0.45) - 0.5) * 28.0 - TIME * 7.5);
	float r2 = sin(length(fract(p * 0.62 + vec2(0.37, 0.19)) - 0.5) * 32.0 - TIME * 8.8);
	float ripple = 0.5 + 0.25 * r1 + 0.25 * r2;

	// Puddle mask (organic patches of standing water on wet flagstones)
	float patch_mask = smoothstep(0.28, 0.72, 0.5 + 0.35 * sin(p.x * 0.55) * cos(p.y * 1.15) + 0.2 * sin(p.x * 1.3 + p.y * 0.9));

	// Reflected warm amber lantern streak stretched along the wet puddle surface
	vec3 delta = v_world - lantern_pos;
	float dist_x = abs(delta.x);
	float dist_y = abs(delta.y);
	float lantern_ref = exp(-dist_x * 0.32) * smoothstep(5.0, 0.15, dist_y) * (0.72 + 0.28 * ripple);

	vec3 sky_col = mix(sky_reflect_color, vec3(0.88, 0.96, 0.72), lightning_flash * 0.85);
	vec3 col = mix(deep_water_color, sky_col * (0.48 + 0.24 * ripple), 0.55);
	col += vec3(1.0, 0.74, 0.34) * lantern_ref * 1.25 * lantern_energy;

	float alpha = (0.34 + 0.36 * patch_mask + 0.25 * lantern_ref) * COLOR.a;
	ALBEDO = col;
	ALPHA = clamp(alpha, 0.0, 0.82);
}
