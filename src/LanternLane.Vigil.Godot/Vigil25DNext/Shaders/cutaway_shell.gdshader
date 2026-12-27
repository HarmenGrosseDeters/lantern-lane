shader_type spatial;
render_mode unshaded, cull_disabled;

// Live Architectural 3D Cutaway Dollhouse Shader (LiveCrossSection3d).
// 100% OPAQUE hardware depth-buffered pass (no ALPHA assignment) so interior rooms,
// boiler cellar, chandeliers, and volumetric light shafts depth-sort cleanly inside the cut shell!
//   COLOR.b ~ 0.00 : outer Gothic stone facade
//   COLOR.b ~ 0.33 : pitched wet indigo-slate roof
//   COLOR.b ~ 0.66 : vaulted hall & cellar interior masonry
//   COLOR.b ~ 1.00 : live cross-cut masonry end-caps

uniform sampler2D stone_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D roof_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.5);
uniform float lantern_energy = 1.2;
uniform float lantern_radius = 13.5;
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
	vec2 uv = UV * 0.34;
	vec3 stone = texture(stone_tex, uv).rgb;
	vec3 slate = texture(roof_tex, uv * 0.95).rgb;

	float tag = COLOR.b;
	vec3 col;
	bool cut_face = (is_cut_cap > 0.5 || tag > 0.85);
	if (cut_face) {
		// Deep dark chiseled twilight-plum architectural cross-section masonry (cohesive with concept_villa_cutaway)
		float edge_rim = clamp(COLOR.g, 0.0, 1.0);
		vec3 cut_stone = stone * vec3(0.22, 0.18, 0.28);
		vec3 bevel_rim = vec3(0.46, 0.42, 0.56) * edge_rim * 0.18;
		col = mix(vec3(0.06, 0.05, 0.09), cut_stone, 0.82) + bevel_rim;
	} else if (tag > 0.20 && tag < 0.50) {
		// Wet pitched indigo-plum slate roof with cool chartreuse storm-moonlight sheen
		float ndl_moon = max(dot(N, normalize(vec3(-0.35, 0.86, 0.38))), 0.0);
		col = slate * vec3(0.52, 0.52, 0.66) + vec3(0.54, 0.62, 0.42) * ndl_moon * 0.22;
	} else if (tag >= 0.50) {
		// Interior vaulted stone wall & cellar masonry
		float up_ao = 0.68 + 0.32 * clamp(N.y * 0.5 + 0.5, 0.0, 1.0);
		col = stone * vec3(0.36, 0.31, 0.44) * up_ao;
	} else {
		// Cold stormy exterior Gothic facade (contrasts with warm candlelit cutaway interior!)
		float ndl_moon = max(dot(N, normalize(vec3(-0.35, 0.80, 0.48))), 0.0);
		col = stone * vec3(0.46, 0.43, 0.58) + vec3(0.52, 0.60, 0.42) * ndl_moon * 0.20;
	}

	// Dynamic warm amber lantern glow across the interior vaults and cut stone edges
	vec3 to_l = lantern_pos - v_world;
	float dist = length(to_l);
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	float att2 = att * att;
	float ndl = max((dot(N, to_l / max(dist, 0.001)) + 0.38) / 1.38, 0.0);
	float lantern_gain = cut_face ? 0.34 : (tag >= 0.50 ? 1.05 : 0.60);
	col += stone * vec3(1.0, 0.66, 0.26) * ndl * att2 * lantern_gain * lantern_energy;

	// Refined "less is more" M.C. Escher hand-tinted copperplate etching:
	// keeps ~78% of Vigil's rich twilight-plum & warm amber color with crisp fine burin cross-hatching in shadows!
	if (escher_hatch > 0.001) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		float shade = smoothstep(0.26, 0.82, 1.0 - luma * 1.48);
		vec2 p = v_world.xy + vec2(v_world.z * 0.52, -v_world.z * 0.38);
		float h1 = sin((p.x * 0.74 + p.y * 0.67) * 78.0);
		float h2 = sin((p.x * 0.62 - p.y * 0.78) * 86.0);
		float s1 = smoothstep(0.18, 0.72, h1) * shade;
		float s2 = smoothstep(0.28, 0.78, h2) * smoothstep(0.38, 0.90, shade);
		float ink = clamp(max(s1 * 0.64, s2 * 0.78), 0.0, 0.78);
		vec3 subtle_tint = mix(col, vec3(luma * 1.12, luma * 1.09, luma * 1.00), 0.24);
		vec3 engraved = mix(subtle_tint, vec3(0.05, 0.04, 0.09), ink * 0.58);
		if (cut_face) {
			float cap_line = smoothstep(0.28, 0.76, sin((p.x + p.y) * 62.0));
			engraved = mix(engraved, vec3(0.56, 0.54, 0.62), cap_line * 0.22 + clamp(COLOR.g, 0.0, 1.0) * 0.24);
		}
		col = mix(col, engraved, escher_hatch);
	}

	// Storm-lightning silhouette inversion: vertical architectural ridges glow chartreuse while slabs stay dark silhouette!
	if (lightning_flash > 0.001 && !cut_face) {
		float rim = pow(1.0 - abs(N.z), 2.6) * (1.0 - abs(N.y) * 0.88);
		col = mix(col, mix(vec3(0.025, 0.02, 0.055), vec3(0.84, 0.92, 0.64), rim), lightning_flash * 0.82);
	}

	ALBEDO = col;
}
