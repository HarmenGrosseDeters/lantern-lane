shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

// Ori-style 2.5D parallax card / prop / swaying foliage shader.
// Consumes CageWeights2d-compatible sway weight in COLOR.r (0 = pinned root, 1 = free tip)
// or falls back to UV.y based sway when sway_from_uv != 0.

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_offset = vec2(0.0, 0.0);
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec3 fog_color : source_color = vec3(0.64, 0.69, 0.49); // #A3B17E Vigil fog
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;
uniform float rim_glow : hint_range(0.0, 1.0) = 0.0;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.04;

// Dynamic warm amber lantern light in world space (shared globally across planes!)
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 9.0;
uniform float lantern_receive : hint_range(0.0, 2.0) = 1.0;

// GPU Wind / Rain Sway (CageWeights2d vertex weight in COLOR.r or UV-driven fallback)
uniform float wind_strength = 0.0;
uniform float wind_speed = 2.2;
uniform float wind_phase = 0.0;
uniform float sway_pin_top = 1.0; // 1.0 = hanging vine/curtain pinned at top (UV.y=0), 0.0 = plant rooted at bottom (UV.y=1)

// Foreground cutaway when hunter passes behind a +Z framing pillar/arch
uniform vec3 hunter_pos = vec3(0.0, 1.0, 0.0);
uniform float foreground_cutaway = 0.0;
uniform float edge_fade_x : hint_range(0.0, 0.45) = 0.0;
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 flash_color : source_color = vec3(1.0, 0.96, 0.86);

varying vec3 v_world;
varying float v_sway;

void vertex() {
	float weight = COLOR.r;
	if (wind_strength > 0.0001) {
		float uv_w = sway_pin_top > 0.5 ? UV.y : (1.0 - UV.y);
		float w = max(weight, uv_w * uv_w);
		float t = TIME * wind_speed + wind_phase + MODEL_MATRIX[3].x * 0.35;
		float gust = sin(t) + 0.45 * sin(t * 2.3 + UV.x * 4.0);
		VERTEX.x += gust * wind_strength * w;
		VERTEX.y += cos(t * 1.4) * wind_strength * 0.18 * w;
		v_sway = w;
	} else {
		v_sway = 0.0;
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
	if (alpha < alpha_cutoff) {
		discard;
	}

	// Optional soft foreground cutaway around the Hunter on +Z framing arches
	if (foreground_cutaway > 0.5) {
		float d_xy = length(v_world.xy - (hunter_pos.xy + vec2(0.0, 0.9)));
		float hole = smoothstep(1.3, 3.0, d_xy);
		alpha *= mix(0.24, 1.0, hole);
	}

	vec3 col = tex.rgb * tint.rgb;

	// Dynamic warm amber glow from the Hunter's shuttered brass lantern
	if (lantern_receive > 0.001 && lantern_energy > 0.001) {
		vec3 delta = v_world - lantern_pos;
		delta.z *= 0.65;
		float dist = length(delta);
		float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
		att = att * att;
		vec3 amber = vec3(1.0, 0.68, 0.28);
		col += tex.rgb * amber * att * 1.15 * lantern_energy * lantern_receive;
	}

	// Subtle yellow-green rim lift near upper silhouette edges on parallax planes
	if (rim_glow > 0.001) {
		col += fog_color * rim_glow * (1.0 - UV.y) * 0.25;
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
