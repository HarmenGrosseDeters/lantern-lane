shader_type spatial;
render_mode unshaded, cull_disabled;

// Live Architectural 3D Cutaway Dollhouse Shader (LiveCrossSection3d).
// Distinguishes outer Gothic stone (COLOR.b ~ 0.0), pitched slate roof (COLOR.b ~ 0.33),
// vaulted hall interior masonry (COLOR.b ~ 0.66), and live cut masonry end-caps (COLOR.b ~ 1.0).

uniform sampler2D stone_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D roof_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.5);
uniform float lantern_energy = 1.2;
uniform float lantern_radius = 12.0;
uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;
uniform float escher_hatch : hint_range(0.0, 1.0) = 0.0;
uniform float is_cut_cap = 0.0;

varying vec3 v_world;
varying vec3 v_normal_w;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 N = normalize(v_normal_w);
	vec2 uv = UV * 0.42;
	vec3 stone = texture(stone_tex, uv).rgb;
	vec3 slate = texture(roof_tex, uv * 1.15).rgb;

	float tag = COLOR.b;
	vec3 col;
	if (is_cut_cap > 0.5 || tag > 0.85) {
		// Thick cross-cut Gothic masonry end-cap: dark inner stone + subtle amber-gold architectural cut rim!
		float edge_rim = clamp(COLOR.g, 0.0, 1.0);
		vec3 cut_stone = stone * vec3(0.18, 0.14, 0.24);
		vec3 bevel_gold = vec3(0.76, 0.68, 0.46) * edge_rim * 0.38;
		col = cut_stone + bevel_gold;
	} else if (tag > 0.20 && tag < 0.50) {
		// Wet pitched Gothic slate roof with eerie moonlit sheen
		float ndl_moon = max(dot(N, normalize(vec3(-0.35, 0.85, 0.40))), 0.0);
		col = slate * vec3(0.24, 0.24, 0.34) + vec3(0.54, 0.64, 0.44) * ndl_moon * 0.26;
	} else if (tag >= 0.50) {
		// Interior vaulted stone wall
		col = stone * vec3(0.22, 0.19, 0.30);
	} else {
		// Exterior rain-streaked stone wall
		float ndl_moon = max(dot(N, normalize(vec3(-0.35, 0.78, 0.52))), 0.0);
		col = stone * vec3(0.30, 0.28, 0.40) + vec3(0.56, 0.66, 0.46) * ndl_moon * 0.24;
	}

	// Dynamic warm amber lantern glow across the interior & cross-cut stone walls!
	vec3 to_l = lantern_pos - v_world;
	float dist = length(to_l);
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	float att2 = att * att;
	float ndl = max((dot(N, to_l / max(dist, 0.001)) + 0.35) / 1.35, 0.0);
	col += stone * vec3(1.0, 0.68, 0.26) * ndl * att2 * (is_cut_cap > 0.5 ? 0.65 : 1.95) * lantern_energy;

	// M.C. Escher architectural engraving cross-hatching on stone & cutaway section caps
	if (escher_hatch > 0.001) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		float shade = clamp(1.0 - luma * 1.55, 0.0, 1.0);
		vec2 p = v_world.xy + vec2(v_world.z * 0.58, -v_world.z * 0.44);
		float h1 = sin((p.x * 0.75 + p.y * 0.66) * 54.0);
		float h2 = sin((p.x * 0.60 - p.y * 0.80) * 60.0);
		float s1 = smoothstep(-0.16, 0.16, h1 - (1.0 - shade * 1.45));
		float s2 = smoothstep(-0.14, 0.14, h2 - (1.0 - max(0.0, shade - 0.35) * 1.8));
		float ink = clamp(max(s1 * 0.75, s2 * 0.88), 0.0, 1.0);
		vec3 litho = mix(vec3(luma * 1.20, luma * 1.18, luma * 1.06), col * 1.12, 0.34);
		vec3 engraved = mix(litho, vec3(0.05, 0.04, 0.10), ink * 0.86);
		if (is_cut_cap > 0.5 || tag > 0.85) {
			// Crisp architectural section-cut hatching on cross-cut masonry caps!
			float cap_hatch = smoothstep(-0.1, 0.1, sin((p.x + p.y) * 42.0));
			engraved = mix(vec3(0.16, 0.14, 0.20), vec3(0.84, 0.78, 0.62), cap_hatch * 0.38 + clamp(COLOR.g, 0.0, 1.0) * 0.52);
		}
		engraved += vec3(1.0, 0.68, 0.26) * att2 * ndl * 0.28 * lantern_energy;
		col = mix(col, engraved, escher_hatch);
	}

	if (lightning_flash > 0.001 && is_cut_cap < 0.5) {
		float rim = pow(1.0 - abs(N.z), 2.0);
		col = mix(col, mix(vec3(0.03, 0.02, 0.06), vec3(0.84, 0.92, 0.64), rim), lightning_flash * 0.82);
	}

	ALBEDO = col;
	ALPHA = clamp(COLOR.a, 0.0, 1.0);
}
