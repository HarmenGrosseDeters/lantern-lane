shader_type spatial;
render_mode unshaded, cull_disabled;

// Vigil Next-Gen 2.5D Painterly Card / Tapestry / Foliage / Character Shader.
// Extends Ori-style lineless painterly cards with:
//   - F3 Storm-Lightning Silhouette Inversion (crushing cards to ink-black with bright pale-yellow rim!)
//   - F5 M.C. Escher Mezzotint Engraving Cross-Hatching across shadows & silhouettes!

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_offset = vec2(0.0, 0.0);
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec3 shadow_lift : source_color = vec3(0.11, 0.09, 0.16);
uniform float painterly_soften : hint_range(0.0, 1.0) = 0.0;
uniform vec3 fog_color : source_color = vec3(0.64, 0.70, 0.48);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 rim_color : source_color = vec3(0.84, 0.90, 0.62);
uniform float rim_glow : hint_range(0.0, 1.5) = 0.0;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.04;

uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 10.5;
uniform float lantern_receive : hint_range(0.0, 2.5) = 1.0;

uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;
uniform float escher_hatch : hint_range(0.0, 1.0) = 0.0;
uniform float escher_weight : hint_range(0.0, 1.0) = 1.0;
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
		vec3 s1 = texture(albedo_tex, uv + vec2(px.x * 1.5, 0.0)).rgb;
		vec3 s2 = texture(albedo_tex, uv - vec2(px.x * 1.5, 0.0)).rgb;
		vec3 s3 = texture(albedo_tex, uv + vec2(0.0, px.y * 1.5)).rgb;
		vec3 s4 = texture(albedo_tex, uv - vec2(0.0, px.y * 1.5)).rgb;
		vec3 soft_rgb = (base_rgb * 2.0 + s1 + s2 + s3 + s4) / 6.0;
		float lum = dot(base_rgb, vec3(0.299, 0.587, 0.114));
		float is_ink = 1.0 - smoothstep(0.06, 0.24, lum);
		base_rgb = mix(base_rgb, max(soft_rgb, shadow_lift), painterly_soften * (0.45 + 0.55 * is_ink));
	}

	vec3 col = base_rgb * tint.rgb;
	col = max(col, shadow_lift * (0.42 + 0.50 * painterly_soften));

	float soft_edge = 0.0;
	if (rim_glow > 0.001 || lightning_flash > 0.001) {
		float a_u1 = texture(albedo_tex, uv + vec2(-px.x * 1.6, -px.y * 2.4)).a;
		float a_u2 = texture(albedo_tex, uv + vec2(0.0, -px.y * 4.2)).a;
		float a_u3 = texture(albedo_tex, uv + vec2(px.x * 1.6, -px.y * 2.8)).a;
		soft_edge = smoothstep(0.14, 0.95, 1.0 - (a_u1 + a_u2 + a_u3) / 3.0);
		if (rim_glow > 0.001) {
			float top_bias = 0.35 + 0.65 * (1.0 - clamp(UV.y, 0.0, 1.0));
			col += rim_color * rim_glow * (soft_edge * 0.26 * top_bias + top_bias * 0.05);
		}
	}

	if (lantern_receive > 0.001 && lantern_energy > 0.001) {
		vec3 delta = v_world - lantern_pos;
		delta.z *= 0.62;
		float dist = length(delta);
		float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
		float att2 = att * att;
		vec3 amber = vec3(1.0, 0.66, 0.24);
		col += base_rgb * amber * att2 * 1.45 * lantern_energy * lantern_receive;
		col += amber * att2 * att * 0.18 * lantern_energy * lantern_receive;
	}

	float eh = escher_hatch * escher_weight;
	if (eh > 0.001) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		float shade = clamp(1.0 - luma * 1.48, 0.0, 1.0);
		vec2 p = v_world.xy + vec2(v_world.z * 0.55, -v_world.z * 0.38);
		float h1 = sin((p.x * 0.78 + p.y * 0.62) * 56.0);
		float h2 = sin((p.x * 0.58 - p.y * 0.81) * 60.0);
		float s1 = smoothstep(-0.16, 0.16, h1 - (1.0 - shade * 1.42));
		float s2 = smoothstep(-0.14, 0.14, h2 - (1.0 - max(0.0, shade - 0.34) * 1.8));
		float ink = clamp(max(s1 * 0.72, s2 * 0.86), 0.0, 1.0);
		vec3 litho = mix(vec3(luma * 1.18, luma * 1.16, luma * 1.06), col * 1.12, 0.42);
		vec3 engraved = mix(litho, vec3(0.06, 0.05, 0.11), ink * 0.82);
		engraved += vec3(0.92, 0.90, 0.78) * soft_edge * 0.28;
		col = mix(col, engraved, eh);
	}

	if (lightning_flash > 0.001) {
		vec3 sil = mix(vec3(0.025, 0.02, 0.055), vec3(0.88, 0.95, 0.68), soft_edge * 0.88);
		col = mix(col, sil, lightning_flash * 0.88);
	}

	if (flash_amount > 0.001) {
		col = mix(col, flash_color, flash_amount);
	}

	vec3 sky_fog = mix(fog_color, vec3(0.86, 0.94, 0.68), lightning_flash * 0.75);
	col = mix(col, sky_fog, fog_amount);

	ALBEDO = col;
	ALPHA = alpha;
}
