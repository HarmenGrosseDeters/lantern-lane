shader_type spatial;
render_mode cull_disabled, specular_disabled;

// Dyed cloth that keeps its own colour in the lantern's amber light: each lamp counts mostly with how bright it is.
uniform float neutral = 0.75;
// how much it shows by itself, and the violet light round its edge
uniform float lift = 0.10;
uniform vec3 rim : source_color = vec3(0.34, 0.26, 0.48);

void fragment() {
	ALBEDO = COLOR.rgb;
	ROUGHNESS = 1.0;
	float edge = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 3.0);
	EMISSION = COLOR.rgb * lift + rim * edge * 0.25;
}

void light() {
	float bright = dot(LIGHT_COLOR, vec3(0.3, 0.5, 0.2));
	// soft past the edge of the light, so that folds turned away do not go black
	float facing = clamp(dot(NORMAL, LIGHT) * 0.8 + 0.2, 0.0, 1.0);
	DIFFUSE_LIGHT += min(mix(LIGHT_COLOR, vec3(bright), neutral) * ATTENUATION * facing / PI, vec3(1.3));
}
