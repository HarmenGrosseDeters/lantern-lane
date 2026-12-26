shader_type spatial;
render_mode unshaded, cull_disabled;

// Consumes geometry3Sharp PolygonGradient2d + FeatheredSkirt2d + Curved 2.5D Relief attributes:
//   COLOR.r = normalized interior depth (0 at silhouette rim -> 1 at medial axis)
//   COLOR.g = vertical rim normal bias (1 on upward-facing wet top ledges)
//   COLOR.a = FeatheredSkirt2d alpha (1 inside opaque core -> 0 at outer feathered edge)

uniform sampler2D stone_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 meters_per_tile = vec2(2.6, 2.6);
uniform vec3 deep_tint : source_color = vec3(0.24, 0.20, 0.28);   // Deep #211A25 inner violet rock AO
uniform vec3 rim_tint : source_color = vec3(0.60, 0.64, 0.56);    // Subtle damp yellow-green/slate rim
uniform vec3 fog_color : source_color = vec3(0.64, 0.69, 0.49);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 9.5;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (COLOR.a < 0.01) {
		discard;
	}
	vec2 uv_wall = v_world.xy / meters_per_tile;
	vec2 uv_floor = vec2(v_world.x, v_world.z * 1.35) / meters_per_tile;
	float is_top = smoothstep(0.60, 0.92, COLOR.g);
	vec3 stone_wall = texture(stone_tex, uv_wall).rgb;
	vec3 stone_floor = texture(stone_tex, uv_floor).rgb * vec3(0.46, 0.44, 0.52);
	vec3 stone = mix(stone_wall, stone_floor, is_top);

	// Interior depth occlusion (0 at edge -> 1 deep rock interior)
	float depth = clamp(COLOR.r, 0.0, 1.0);
	float rim = pow(1.0 - depth, 2.2);
	vec3 col = stone * mix(vec3(0.95, 0.92, 1.0), deep_tint, smoothstep(0.05, 0.85, depth));
	col += rim_tint * rim * (0.10 + 0.14 * COLOR.g);

	// Warm amber lantern kiss + rich wet flagstone specular sheen on upward-facing walkable surfaces
	vec3 delta = v_world - lantern_pos;
	delta.z *= 0.6;
	float att = clamp(1.0 - length(delta) / max(0.5, lantern_radius), 0.0, 1.0);
	att = att * att;
	vec3 amber = vec3(1.0, 0.66, 0.26);
	col += stone * amber * att * (1.15 + 1.10 * COLOR.g) * lantern_energy;
	col += vec3(1.0, 0.72, 0.34) * att * att * is_top * 0.28 * lantern_energy;

	col = mix(col, fog_color, fog_amount);
	ALBEDO = col;
	ALPHA = COLOR.a;
}
