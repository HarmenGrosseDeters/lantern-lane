shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// Clean Faceted Stylized Diorama Shader calibrated against concept_rooftop_witch.jpg (Iteration 6):
// - Smoky charcoal-slate with only a subtle cool plum undertone (NO neon indigo shadows, NO pastel pink!)
// - Preserves crisp architectural facets, cut-stone ashlar courses, and rain-damp slate roof shingles.

uniform vec3 base_tint : source_color = vec3(1.0, 1.0, 1.0);
uniform float roughness_val : hint_range(0.05, 1.0) = 0.84;
uniform float metallic_val : hint_range(0.0, 1.0) = 0.02;
uniform float specular_val : hint_range(0.0, 1.0) = 0.32;
uniform float pattern_mode = 0.0;
uniform float edge_highlight : hint_range(0.0, 0.4) = 0.10;
uniform float sky_bounce_strength : hint_range(0.0, 0.5) = 0.13;
uniform vec3 sky_bounce_color : source_color = vec3(0.68, 0.71, 0.62);
uniform vec3 plum_shadow_ambient : source_color = vec3(0.155, 0.152, 0.195);
uniform float rim_strength : hint_range(0.0, 0.5) = 0.20;

varying vec3 v_world_pos;
varying vec3 v_world_n;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.53);
	return fract(p.x * p.y);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 col = COLOR.rgb * base_tint;

	vec2 wp = abs(v_world_n.x) > 0.65 ? v_world_pos.zy : v_world_pos.xy;
	float rough = roughness_val;

	if (pattern_mode > 0.5 && pattern_mode < 1.5) {
		vec2 p = wp * vec2(1.12, 2.20);
		float row = floor(p.y);
		p.x += mod(row, 2.0) * 0.5;
		vec2 cell = floor(p);
		vec2 f = fract(p);
		float block_v = hash21(cell);
		float seam = 1.0 - smoothstep(0.022, 0.052, min(min(f.x, 1.0 - f.x) * 1.4, min(f.y, 1.0 - f.y)));
		col *= (0.90 + 0.18 * block_v);
		col = mix(col, col * 0.52, seam * 0.80);
	} else if (pattern_mode >= 1.5) {
		vec2 p = vec2(v_world_pos.x + v_world_pos.z * 0.85, v_world_pos.y) * vec2(2.40, 3.20);
		float row = floor(p.y);
		p.x += mod(row, 2.0) * 0.5;
		vec2 cell = floor(p);
		vec2 f = fract(p);
		float tile_v = hash21(cell);
		float lip = 1.0 - smoothstep(0.0, 0.15, f.y);
		float side = 1.0 - smoothstep(0.0, 0.06, min(f.x, 1.0 - f.x));
		col *= (0.82 + 0.28 * tile_v);
		col = mix(col, col * 0.44, clamp(lip * 0.85 + side * 0.50, 0.0, 1.0));
		rough = mix(roughness_val, 0.26, tile_v * 0.60);
	}

	float n_delta = length(fwidth(v_world_n));
	float crease = smoothstep(0.10, 0.65, n_delta) * edge_highlight;

	// Subtle smoky charcoal-slate shadow fill (never neon indigo, never crushed pitch black!)
	float up_t = clamp(v_world_n.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 hemi = mix(plum_shadow_ambient, sky_bounce_color * 0.44, up_t * 0.52);
	float up_catch = smoothstep(0.36, 0.92, v_world_n.y) * sky_bounce_strength;
	float fresnel = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 2.8);

	ALBEDO = col;
	ROUGHNESS = rough;
	METALLIC = metallic_val;
	SPECULAR = specular_val;
	EMISSION = hemi * mix(vec3(0.16, 0.155, 0.20), col * 1.45, 0.58) * 0.68
		+ sky_bounce_color * (up_catch * 0.14 + crease * 0.18)
		+ sky_bounce_color * fresnel * rim_strength * 0.18;
}
