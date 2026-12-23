shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, fog_disabled, specular_disabled, shadows_disabled;

// where a drop has hit the wet ground: a small ring that opens and is gone. COLOR.a runs from 1 to 0.
void fragment() {
	float d = length(UV * 2.0 - 1.0), at = 0.15 + 0.75 * (1.0 - COLOR.a);
	ALBEDO = vec3(0.85, 0.90, 0.95);
	EMISSION = vec3(0.62, 0.66, 0.50) * 0.06;
	ALPHA = smoothstep(0.20, 0.0, abs(d - at)) * COLOR.a * 0.5;
}

void light() {
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * 0.32;
}
