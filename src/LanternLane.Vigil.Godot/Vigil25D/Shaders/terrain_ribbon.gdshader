shader_type spatial;
render_mode unshaded, cull_disabled;

// Consumes PolygonEdgeRibbon2d continuous (u = arc_length, v = 0..1) smart terrain trim strips
// (e.g. ribbon_cobble_moss.png on top ledges, ribbon_crag_underside.png on overhangs).
// Includes wet rain-slick lantern puddle shimmer along the walkable top edge!

uniform sampler2D ribbon_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 tint : source_color = vec3(0.92, 0.92, 0.96);
uniform float wetness : hint_range(0.0, 1.0) = 0.65;
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 10.0;
uniform vec3 fog_color : source_color = vec3(0.64, 0.69, 0.49);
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
	vec3 col = tex.rgb * tint;

	// Dynamic amber lantern light + wet flagstone reflection band near top rim (UV.y in 0.30..0.55)
	vec3 delta = v_world - lantern_pos;
	float dx = abs(delta.x);
	float dist = length(vec3(delta.x, delta.y * 1.15, delta.z * 0.6));
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	att = att * att;
	vec3 amber = vec3(1.0, 0.68, 0.28);
	col += tex.rgb * amber * att * 1.25 * lantern_energy;

	// Wet puddle shimmer along top ledge right beneath the lantern!
	if (wetness > 0.01) {
		float top_band = smoothstep(0.28, 0.42, UV.y) * (1.0 - smoothstep(0.46, 0.62, UV.y));
		float ripple = 0.75 + 0.25 * sin(v_world.x * 7.5 + TIME * 3.8) * cos(v_world.x * 3.2 - TIME * 2.1);
		float sheen = exp(-dx * 0.32) * smoothstep(4.5, 0.2, abs(delta.y)) * top_band * wetness * ripple;
		col += vec3(1.0, 0.78, 0.40) * sheen * 0.70 * lantern_energy;
	}

	col = mix(col, fog_color, fog_amount);
	ALBEDO = col;
	ALPHA = alpha;
}
