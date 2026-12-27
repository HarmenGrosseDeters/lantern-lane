shader_type spatial;
render_mode unshaded, cull_disabled;

// Vigil Next-Gen 2.5D Painterly Card / Architecture / Prop / Foliage / Character Shader.
// Supports:
//   - Warm golden emissive window/candle lift (preserves jewel-toned highlights without blowing out)
//   - Dynamic world-space Hunter amber lantern illumination
//   - F3 Storm-Lightning Silhouette Inversion
//   - F5 Refined "less is more" M.C. Escher hand-tinted copperplate etching

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_offset = vec2(0.0, 0.0);
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec3 shadow_lift : source_color = vec3(0.09, 0.07, 0.14);
uniform float painterly_soften : hint_range(0.0, 1.0) = 0.0;
uniform vec3 fog_color : source_color = vec3(0.62, 0.68, 0.46);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 rim_color : source_color = vec3(0.76, 0.84, 0.56);
uniform float rim_glow : hint_range(0.0, 1.5) = 0.0;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.04;
uniform float emissive_boost : hint_range(0.0, 2.5) = 0.0;

uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 11.5;
uniform float lantern_receive : hint_range(0.0, 2.5) = 0.85;

uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;
uniform float escher_hatch : hint_range(0.0, 1.0) = 0.0;
uniform float escher_weight : hint_range(0.0, 1.0) = 0.75;
uniform float edge_fade_x : hint_range(0.0, 0.45) = 0.0;
uniform float bottom_fade_y : hint_range(0.0, 0.45) = 0.0;
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 flash_color : source_color = vec3(1.0, 0.96, 0.86);

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 uv = UV * uv_scale + uv_offset;
	vec4 tex = texture(albedo_tex, uv);
	float alpha = tex.a * tint.a * COLOR.a;
	if (edge_fade_x > 0.001) {
		alpha *= smoothstep(0.0, edge_fade_x, UV.x) * smoothstep(1.0, 1.0 - edge_fade_x, UV.x);
	}
	if (bottom_fade_y > 0.001) {
		alpha *= smoothstep(1.0, 1.0 - bottom_fade_y, UV.y);
	}
	if (alpha < alpha_cutoff) {
		discard;
	}

	vec3 base_rgb = tex.rgb;
	vec2 px = 1.0 / max(vec2(textureSize(albedo_tex, 0)), vec2(64.0));

	if (painterly_soften > 0.01) {
		vec3 s1 = texture(albedo_tex, uv + vec2(px.x * 1.4, 0.0)).rgb;
		vec3 s2 = texture(albedo_tex, uv - vec2(px.x * 1.4, 0.0)).rgb;
		vec3 s3 = texture(albedo_tex, uv + vec2(0.0, px.y * 1.4)).rgb;
		vec3 s4 = texture(albedo_tex, uv - vec2(0.0, px.y * 1.4)).rgb;
		vec3 soft_rgb = (base_rgb * 2.0 + s1 + s2 + s3 + s4) / 6.0;
		float lum = dot(base_rgb, vec3(0.299, 0.587, 0.114));
		float is_ink = 1.0 - smoothstep(0.06, 0.22, lum);
		base_rgb = mix(base_rgb, max(soft_rgb, shadow_lift), painterly_soften * (0.35 + 0.50 * is_ink));
	}

	vec3 col = base_rgb * tint.rgb;
	col = max(col, shadow_lift * (0.32 + 0.42 * painterly_soften));

	// Selective warm golden window / candle flame glow (lifts warm illuminated panes clearly!)
	if (emissive_boost > 0.001) {
		float warm_mask = smoothstep(0.46, 0.82, base_rgb.r) * smoothstep(0.26, 0.64, base_rgb.g) * (1.0 - smoothstep(0.55, 0.90, base_rgb.b));
		col += vec3(1.0, 0.72, 0.28) * warm_mask * emissive_boost * 0.72;
	}

	float soft_edge = 0.0;
	if (rim_glow > 0.001 || lightning_flash > 0.001 || escher_hatch > 0.001) {
		float a_u1 = texture(albedo_tex, uv + vec2(-px.x * 1.6, -px.y * 2.2)).a;
		float a_u2 = texture(albedo_tex, uv + vec2(0.0, -px.y * 3.8)).a;
		float a_u3 = texture(albedo_tex, uv + vec2(px.x * 1.6, -px.y * 2.4)).a;
		soft_edge = smoothstep(0.16, 0.95, 1.0 - (a_u1 + a_u2 + a_u3) / 3.0);
		if (rim_glow > 0.001) {
			float top_bias = 0.35 + 0.65 * (1.0 - clamp(UV.y, 0.0, 1.0));
			col += rim_color * rim_glow * (soft_edge * 0.22 * top_bias + top_bias * 0.04);
		}
	}

	if (lantern_receive > 0.001 && lantern_energy > 0.001) {
		vec3 delta = v_world - lantern_pos;
		delta.z *= 0.65;
		float dist = length(delta);
		float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
		float att2 = att * att;
		vec3 amber = vec3(1.0, 0.66, 0.24);
		vec3 glow = base_rgb * amber * att2 * 1.12 * lantern_energy * lantern_receive
		          + amber * att2 * att * 0.12 * lantern_energy * lantern_receive;
		col += glow * (1.0 - clamp(dot(col, vec3(0.3, 0.5, 0.2)) * 0.35, 0.0, 0.45));
	}

	// Refined "less is more" M.C. Escher hand-tinted copperplate etching:
	// keeps ~78% of Vigil's painterly palette while adding crisp fine cross-hatching in shadows & parchment highlights!
	float eh = escher_hatch * escher_weight;
	if (eh > 0.001) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		float shade = smoothstep(0.28, 0.84, 1.0 - luma * 1.45);
		vec2 p = v_world.xy + vec2(v_world.z * 0.50, -v_world.z * 0.34);
		float h1 = sin((p.x * 0.78 + p.y * 0.62) * 84.0);
		float h2 = sin((p.x * 0.58 - p.y * 0.81) * 92.0);
		float s1 = smoothstep(0.18, 0.74, h1) * shade;
		float s2 = smoothstep(0.28, 0.80, h2) * smoothstep(0.38, 0.90, shade);
		float ink = clamp(max(s1 * 0.60, s2 * 0.74), 0.0, 0.74);
		vec3 subtle_litho = mix(col, vec3(luma * 1.14, luma * 1.10, luma * 1.00), 0.24);
		vec3 engraved = mix(subtle_litho, vec3(0.05, 0.04, 0.10), ink * 0.54);
		engraved += vec3(0.92, 0.90, 0.78) * soft_edge * 0.24;
		col = mix(col, engraved, eh);
	}

	if (lightning_flash > 0.001) {
		vec3 sil = mix(vec3(0.025, 0.02, 0.055), vec3(0.88, 0.95, 0.68), soft_edge * 0.88);
		col = mix(col, sil, lightning_flash * 0.86);
	}

	if (flash_amount > 0.001) {
		col = mix(col, flash_color, flash_amount);
	}

	vec3 sky_fog = mix(fog_color, vec3(0.86, 0.94, 0.68), lightning_flash * 0.75);
	col = mix(col, sky_fog, fog_amount);

	ALBEDO = col;
	ALPHA = alpha;
}
