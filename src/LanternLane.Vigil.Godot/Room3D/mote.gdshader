shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, fog_disabled, specular_disabled;

// a speck in the air: nothing in the dark, a glint in the light of the lantern. COLOR.a is how strong.
void vertex() {
	float size = length(MODEL_MATRIX[0].xyz);
	vec3 world = MODEL_MATRIX[3].xyz + (INV_VIEW_MATRIX[0].xyz * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * size;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
	NORMAL = vec3(0.0, 1.0, 0.0);
	// turning over it flashes now and then
	COLOR.a *= 0.45 + 0.55 * sin(TIME * (1.3 + 1.7 * fract(COLOR.r * 91.7)) + COLOR.r * 700.0);
}

void fragment() {
	vec2 c = UV * 2.0 - 1.0;
	ALBEDO = vec3(1.0, 0.94, 0.82);
	ALPHA = max(COLOR.a, 0.0) * smoothstep(1.0, 0.1, dot(c, c));
}

void light() {
	// right at the flame it would only be a white spot
	DIFFUSE_LIGHT += min(LIGHT_COLOR * ATTENUATION * 0.32, vec3(3.0));
}
