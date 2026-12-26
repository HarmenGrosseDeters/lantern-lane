shader_type spatial;
render_mode unshaded, cull_disabled;

// Ori-style 2.5D painterly parallax card / prop / swaying foliage / character shader.
// Features:
//   - Painterly ink-outline softening for lineless watercolor background/midground art
//   - Automatic alpha-gradient backlit moonlight rim glow along real painted silhouettes
//   - Dynamic world-space warm amber lantern illumination (shared across all depth planes)
//   - GPU Wind / Rain Sway consuming CageWeights2d COLOR.r or UV fallback
//   - Smooth foreground cutaway & horizontal edge feathering

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_offset = vec2(0.0, 0.0);
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec3 shadow_lift : source_color = vec3(0.11, 0.09, 0.16); // Lifts harsh black ink into velvety violet shadow
uniform float painterly_soften : hint_range(0.0, 1.0) = 0.0;      // Softens comic ink outlines on env layers
uniform vec3 fog_color : source_color = vec3(0.64, 0.70, 0.48);   // Vigil #A3B17E luminous yellow-green fog
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 rim_color : source_color = vec3(0.84, 0.90, 0.62);   // Luminous backlit moonlight rim
uniform float rim_glow : hint_range(0.0, 1.5) = 0.0;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.04;

// Dynamic warm amber lantern light in world space
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 9.5;
uniform float lantern_receive : hint_range(0.0, 2.5) = 1.0;

// GPU Wind / Rain Sway (CageWeights2d vertex weight in COLOR.r or UV fallback)
uniform float wind_strength = 0.0;
uniform float wind_speed = 2.2;
uniform float wind_phase = 0.0;
uniform float sway_pin_top = 1.0;

// Foreground cutaway & soft edge feathering
uniform vec3 hunter_pos = vec3(0.0, 1.0, 0.0);
uniform float foreground_cutaway = 0.0;
uniform float edge_fade_x : hint_range(0.0, 0.45) = 0.0;
uniform float bottom_fade_y : hint_range(0.0, 0.45) = 0.0;
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 flash_color : source_color = vec3(1.0, 0.96, 0.86);

varying vec3 v_world;

void vertex() {
	float weight = COLOR.r;
	if (wind_strength > 0.0001) {
		float uv_w = sway_pin_top > 0.5 ? UV.y : (1.0 - UV.y);
		float w = max(weight, uv_w * uv_w);
		float t = TIME * wind_speed + wind_phase + MODEL_MATRIX[3].x * 0.35;
		float gust = sin(t) + 0.45 * sin(t * 2.3 + UV.x * 4.0);
		VERTEX.x += gust * wind_strength * w;
		VERTEX.y += cos(t * 1.4) * wind_strength * 0.18 * w;
	}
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

	// Optional soft foreground cutaway around the Hunter on +Z framing silhouettes
	if (foreground_cutaway > 0.5) {
		float d_xy = length(v_world.xy - (hunter_pos.xy + vec2(0.0, 1.0)));
		float hole = smoothstep(1.4, 3.2, d_xy);
		alpha *= mix(0.22, 1.0, hole);
	}

	vec3 base_rgb = tex.rgb;
	vec2 px = 1.0 / max(vec2(textureSize(albedo_tex, 0)), vec2(64.0));

	// Ori lineless painterly soften: blend dark ink outlines gently with neighboring brushwork & violet shadow
	if (painterly_soften > 0.01) {
		vec3 s1 = texture(albedo_tex, uv + vec2(px.x * 1.6, 0.0)).rgb;
		vec3 s2 = texture(albedo_tex, uv - vec2(px.x * 1.6, 0.0)).rgb;
		vec3 s3 = texture(albedo_tex, uv + vec2(0.0, px.y * 1.6)).rgb;
		vec3 s4 = texture(albedo_tex, uv - vec2(0.0, px.y * 1.6)).rgb;
		vec3 soft_rgb = (base_rgb * 2.0 + s1 + s2 + s3 + s4) / 6.0;
		float lum = dot(base_rgb, vec3(0.299, 0.587, 0.114));
		float is_ink = 1.0 - smoothstep(0.06, 0.24, lum);
		base_rgb = mix(base_rgb, max(soft_rgb, shadow_lift), painterly_soften * (0.45 + 0.55 * is_ink));
	}

	vec3 col = base_rgb * tint.rgb;
	// Velvety dark-violet ambient shadow floor so silhouettes never crush to harsh pure black
	col = max(col, shadow_lift * (0.45 + 0.55 * painterly_soften));

	// Delicate soft top-edge moonlight rim glow (no harsh sticker outline!)
	if (rim_glow > 0.001) {
		float a_u1 = texture(albedo_tex, uv + vec2(-px.x * 1.5, -px.y * 2.5)).a;
		float a_u2 = texture(albedo_tex, uv + vec2(0.0, -px.y * 4.5)).a;
		float a_u3 = texture(albedo_tex, uv + vec2(px.x * 1.5, -px.y * 3.0)).a;
		float soft_edge = smoothstep(0.15, 0.95, 1.0 - (a_u1 + a_u2 + a_u3) / 3.0);
		float top_bias = 0.35 + 0.65 * (1.0 - clamp(UV.y, 0.0, 1.0));
		col += rim_color * rim_glow * (soft_edge * 0.26 * top_bias + top_bias * 0.06);
	}

	// Dynamic warm amber glow from the Hunter's shuttered brass lantern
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

	// Hit-flash / stagger tint for painterly character sprites
	if (flash_amount > 0.001) {
		col = mix(col, flash_color, flash_amount);
	}

	// Dissolve seamlessly into Vigil's sourceless yellow-green fog with depth
	col = mix(col, fog_color, fog_amount);

	ALBEDO = col;
	ALPHA = alpha;
}
