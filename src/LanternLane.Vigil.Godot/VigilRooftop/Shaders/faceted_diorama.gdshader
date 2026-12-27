shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// Clean Faceted Stylized Diorama Shader matching Vigil's concept art (concept_rooftop_witch.jpg):
// - Uses Godot's REAL PBR lighting + WorldEnvironment ambient (NO light() override crushing shadows to black!)
// - Zero noisy photographic bump textures!
// - Supports 3 crisp graphic surface modes:
//     0 = clean faceted stone / metal / cloth
//     1 = clean large-block Gothic cut-stone ashlar courses (house walls, bridge masonry)
//     2 = crisp overlapping faceted slate roof shingles (Victorian pitched roofs)

uniform vec3 base_tint : source_color = vec3(1.0, 1.0, 1.0);
uniform float roughness_val : hint_range(0.05, 1.0) = 0.82;
uniform float metallic_val : hint_range(0.0, 1.0) = 0.02;
uniform float specular_val : hint_range(0.0, 1.0) = 0.36;
uniform float pattern_mode = 0.0; // 0 = clean faceted, 1 = ashlar stone courses, 2 = slate roof shingles
uniform float edge_highlight : hint_range(0.0, 0.4) = 0.11;
uniform float sky_bounce_strength : hint_range(0.0, 0.5) = 0.16;
uniform vec3 sky_bounce_color : source_color = vec3(0.64, 0.70, 0.46);
uniform vec3 plum_shadow_ambient : source_color = vec3(0.18, 0.145, 0.235);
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

	// Clean world-space triplanar coordinates for optional subtle architectural stone/shingle lines
	vec2 wp = abs(v_world_n.x) > 0.65 ? v_world_pos.zy : v_world_pos.xy;
	float rough = roughness_val;

	if (pattern_mode > 0.5 && pattern_mode < 1.5) {
		// Mode 1: Clean, subtle, large-scale cut-stone Gothic ashlar blocks (NOT noisy photo bricks!)
		vec2 p = wp * vec2(1.15, 2.25);
		float row = floor(p.y);
		p.x += mod(row, 2.0) * 0.5;
		vec2 cell = floor(p);
		vec2 f = fract(p);
		float block_v = hash21(cell);
		float seam = 1.0 - smoothstep(0.025, 0.055, min(min(f.x, 1.0 - f.x) * 1.4, min(f.y, 1.0 - f.y)));
		col *= (0.90 + 0.18 * block_v);
		col = mix(col, col * 0.54, seam * 0.78);
	} else if (pattern_mode >= 1.5) {
		// Mode 2: Clean overlapping Victorian slate roof shingles catching soft sulfur sky sheen!
		vec2 p = vec2(v_world_pos.x + v_world_pos.z * 0.85, v_world_pos.y) * vec2(2.35, 3.10);
		float row = floor(p.y);
		p.x += mod(row, 2.0) * 0.5;
		vec2 cell = floor(p);
		vec2 f = fract(p);
		float tile_v = hash21(cell);
		float lip = 1.0 - smoothstep(0.0, 0.14, f.y);
		float side = 1.0 - smoothstep(0.0, 0.06, min(f.x, 1.0 - f.x));
		col *= (0.86 + 0.24 * tile_v);
		col = mix(col, col * 0.56, clamp(lip * 0.82 + side * 0.45, 0.0, 1.0));
		rough = mix(roughness_val, 0.34, tile_v * 0.55); // Damp rain-slick slate sheen!
	}

	// Crisp stylized bevel highlight along faceted creases
	float n_delta = length(fwidth(v_world_n));
	float crease = smoothstep(0.10, 0.65, n_delta) * edge_highlight;

	// Velvety hemisphere sky/plum fill so shadowed faces stay rich dusky plum, NEVER pitch black!
	float up_t = clamp(v_world_n.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 hemi = mix(plum_shadow_ambient, sky_bounce_color * 0.42, up_t * 0.65);
	float up_catch = smoothstep(0.32, 0.90, v_world_n.y) * sky_bounce_strength;
	float fresnel = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 3.0);

	ALBEDO = col;
	ROUGHNESS = rough;
	METALLIC = metallic_val;
	SPECULAR = specular_val;
	EMISSION = hemi * col * 0.52
		+ sky_bounce_color * (up_catch * 0.18 + crease * 0.20)
		+ sky_bounce_color * fresnel * rim_strength * 0.22;
}
