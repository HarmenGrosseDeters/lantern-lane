shader_type spatial;
render_mode cull_disabled, specular_disabled;

// the simple renderer shows everything much darker; stone makes up for it with strong lights, but here every light is held back
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
const float SHOWN = 7.0;
#else
const float SHOWN = 1.0;
#endif

// Dyed cloth that keeps its own colour in the lantern's amber light: each lamp counts mostly with how bright it is.
uniform float neutral = 0.75;
// how much it shows by itself, and the violet light round its edge
uniform float lift = 0.10;
uniform vec3 rim : source_color = vec3(0.34, 0.26, 0.48);
// how much it shines like something soaked
uniform float wet = 0.0;
uniform vec3 seen_through = vec3(0.0, -100.0, 0.0);

void fragment() {
	if (seen_through.y > -50.0) {
		// a figure between the camera and the hunter lets them show through
		vec3 f = (VIEW_MATRIX * vec4(seen_through, 1.0)).xyz;
		if (VERTEX.z > f.z + 0.55 && distance(VERTEX.xy * (f.z / VERTEX.z), f.xy) < 0.55 && mod(floor(FRAGCOORD.x) + floor(FRAGCOORD.y), 2.0) < 0.5) {
			discard;
		}
	}
	ALBEDO = COLOR.rgb;
	ROUGHNESS = 1.0;
	float edge = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 3.0);
	EMISSION = SHOWN * (COLOR.rgb * lift + rim * edge * 0.25);
}

void light() {
	float bright = dot(LIGHT_COLOR, vec3(0.3, 0.5, 0.2));
	// soft past the edge of the light, so that folds turned away do not go black
	float facing = clamp(dot(NORMAL, LIGHT) * 0.8 + 0.2, 0.0, 1.0);
	DIFFUSE_LIGHT += SHOWN * min(mix(LIGHT_COLOR, vec3(bright), neutral) * ATTENUATION * facing / PI, vec3(1.3));
	if (wet > 0.0) {
		float glint = pow(clamp(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0, 1.0), 24.0);
		SPECULAR_LIGHT += min(LIGHT_COLOR * ATTENUATION * glint * wet / PI, vec3(0.6));
	}
}
