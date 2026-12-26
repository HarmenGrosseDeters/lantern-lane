shader_type spatial;
render_mode unshaded, cull_disabled;

// Consumes PolygonEdgeRibbon2d continuous (u = arc_length, v = 0..1) smart terrain trim strips
// with painterly outline softening, deep Gothic stone value separation, and wet lantern puddle shimmer.

uniform sampler2D ribbon_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 tint : source_color = vec3(0.46, 0.44, 0.54);
uniform float wetness : hint_range(0.0, 1.0) = 0.75;
uniform vec3 rim_color : source_color = vec3(0.68, 0.76, 0.52);
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 10.5;
uniform vec3 fog_color : source_color = vec3(0.64, 0.70, 0.48);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec4 tex = texture(ribbon_tex, UV);
	float alpha = tex.a * COLOR.a;
	if (alpha < 0.04) {
		discard;
	}
	vec2 px = 1.0 / max(vec2(textureSize(ribbon_tex, 0)), vec2(64.0));
	// Soft painterly blend to dissolve harsh comic ink outlines on terrain trim
	vec3 s1 = texture(ribbon_tex, UV + vec2(px.x * 1.5, 0.0)).rgb;
	vec3 s2 = texture(ribbon_tex, UV - vec2(px.x * 1.5, 0.0)).rgb;
	vec3 soft_rgb = mix(tex.rgb, (tex.rgb * 2.0 + s1 + s2) * 0.25, 0.55);

	vec3 col = soft_rgb * tint;

	// Subtle cool yellow-green moonlight kiss along the top mossy lip
	float top_lip = smoothstep(0.55, 0.22, UV.y);
	col += rim_color * top_lip * 0.14 * wetness;

	// Dynamic warm amber lantern illumination + shimmering wet cobble reflection right under the Hunter!
	vec3 delta = v_world - lantern_pos;
	float dx = abs(delta.x);
	float dist = length(vec3(delta.x, delta.y * 1.15, delta.z * 0.6));
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	float att2 = att * att;
	vec3 amber = vec3(1.0, 0.66, 0.24);
	col += soft_rgb * amber * att2 * 2.10 * lantern_energy;

	if (wetness > 0.01) {
		float top_band = smoothstep(0.24, 0.40, UV.y) * (1.0 - smoothstep(0.46, 0.64, UV.y));
		float ripple = 0.75 + 0.25 * sin(v_world.x * 7.8 + TIME * 3.8) * cos(v_world.x * 3.4 - TIME * 2.1);
		float sheen = exp(-dx * 0.28) * smoothstep(4.5, 0.2, abs(delta.y)) * top_band * wetness * ripple;
		col += vec3(1.0, 0.78, 0.38) * sheen * 0.85 * lantern_energy;
	}

	col = mix(col, fog_color, fog_amount);
	ALBEDO = col;
	ALPHA = alpha;
}
