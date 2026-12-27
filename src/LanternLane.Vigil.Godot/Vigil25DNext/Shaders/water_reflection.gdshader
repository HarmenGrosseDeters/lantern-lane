shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

// Organic rain-slick puddles nestled on wet plum-slate flagstones:
// clear dark mirror pools with subtle concentric rain ripples, chartreuse moonlit sky sheen,
// and shimmering stretched warm-amber lantern & streetlamp reflections!

uniform vec3 sky_reflect_color : source_color = vec3(0.56, 0.64, 0.44);
uniform vec3 deep_water_color : source_color = vec3(0.07, 0.06, 0.11);
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.2;
uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = v_world.xz;
	// Organic discontinuous puddle pools so wet cobblestones breathe clearly around the water!
	float noise = 0.50
		+ 0.28 * sin(p.x * 0.58 + 0.4) * cos(p.y * 1.15 - 0.3)
		+ 0.18 * sin(p.x * 1.25 - p.y * 0.85)
		+ 0.10 * cos(p.x * 2.4 + p.y * 1.9);
	float pool = smoothstep(0.42, 0.72, noise);
	if (pool < 0.02) {
		discard;
	}

	// Fine concentric raindrop ripples across standing water
	float r1 = sin(length(fract(p * 0.52) - 0.5) * 32.0 - TIME * 7.2);
	float r2 = sin(length(fract(p * 0.74 + vec2(0.37, 0.19)) - 0.5) * 36.0 - TIME * 8.6);
	float ripple = 0.5 + 0.25 * r1 + 0.25 * r2;

	// Reflected warm amber Hunter lantern streak + rhythmic streetlamp reflections along the lane
	vec3 delta = v_world - lantern_pos;
	float dist_x = abs(delta.x);
	float dist_y = abs(delta.y);
	float lantern_ref = exp(-dist_x * 0.38) * smoothstep(4.5, 0.15, dist_y) * (0.72 + 0.28 * ripple);
	float lamp_glint = pow(max(0.0, cos(v_world.x * 0.42)), 8.0) * 0.28 * (0.75 + 0.25 * ripple);

	vec3 sky_col = mix(sky_reflect_color, vec3(0.88, 0.96, 0.72), lightning_flash * 0.85);
	vec3 col = mix(deep_water_color, sky_col * (0.42 + 0.22 * ripple), 0.46);
	col += vec3(1.0, 0.72, 0.30) * (lantern_ref * 1.05 * lantern_energy + lamp_glint);

	float alpha = pool * (0.28 + 0.28 * ripple * 0.5 + 0.30 * lantern_ref + 0.15 * lamp_glint) * COLOR.a;
	ALBEDO = col;
	ALPHA = clamp(alpha, 0.0, 0.74);
}
