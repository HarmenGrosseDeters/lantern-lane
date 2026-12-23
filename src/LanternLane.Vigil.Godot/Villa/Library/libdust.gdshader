shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

// Dust in the moonlight. Every mote is a quad whose four corners sit on its centre; UV is the corner (-1 .. 1), UV2 is
// (phase, size). The corners are spread across the screen here, and the centre drifts with the clock.
uniform float clock = 0.0;

void vertex() {
	float ph = UV2.x;
	vec3 c = VERTEX;
	c.x += 0.35 * sin(clock * 0.31 + ph * 6.2831);
	c.z += 0.30 * cos(clock * 0.27 + ph * 9.1);
	c.y += 0.22 * sin(clock * 0.23 + ph * 12.7) - 0.05 * mod(clock * 0.6 + ph * 7.0, 2.0);
	vec3 right = INV_VIEW_MATRIX[0].xyz;
	vec3 up = INV_VIEW_MATRIX[1].xyz;
	VERTEX = c + (right * UV.x + up * UV.y) * UV2.y;
}

void fragment() {
	float d = length(UV);
	float twinkle = 0.65 + 0.35 * sin(clock * 1.7 + UV2.x * 40.0);
	ALBEDO = COLOR.rgb;
	ALPHA = COLOR.a * twinkle * (1.0 - smoothstep(0.35, 1.0, d));
}
