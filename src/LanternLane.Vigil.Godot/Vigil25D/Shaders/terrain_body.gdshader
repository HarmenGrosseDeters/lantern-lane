shader_type spatial;
render_mode unshaded, cull_disabled;

// Consumes geometry3Sharp PolygonGradient2d + FeatheredSkirt2d + Curved 2.5D Relief attributes:
//   COLOR.r = normalized interior depth (0 at silhouette rim -> 1 at medial axis)
//   COLOR.g = vertical rim normal bias (1 on upward-facing wet top ledges)
//   COLOR.a = FeatheredSkirt2d alpha (1 inside opaque core -> 0 at outer feathered edge)
// Tuned for Ori-style deep moody Gothic stone contrast + luminous amber lantern pools & wet reflections.

uniform sampler2D stone_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 meters_per_tile = vec2(2.6, 2.6);
uniform vec3 rock_tint : source_color = vec3(0.42, 0.39, 0.50);    // Deep moody slate-violet stone base
uniform vec3 deep_tint : source_color = vec3(0.11, 0.09, 0.16);    // Rich #1C1628 inner rock AO
uniform vec3 rim_tint : source_color = vec3(0.62, 0.70, 0.48);     // Damp yellow-green moonlit stone rim
uniform vec3 fog_color : source_color = vec3(0.64, 0.70, 0.48);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 10.5;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (COLOR.a < 0.01) {
		discard;
	}
	vec2 uv_wall = v_world.xy / meters_per_tile;
	vec2 uv_floor = vec2(v_world.x, v_world.z * 1.45) / meters_per_tile;
	float is_top = smoothstep(0.60, 0.92, COLOR.g);
	vec3 stone_wall = texture(stone_tex, uv_wall).rgb * rock_tint;
	vec3 stone_floor = texture(stone_tex, uv_floor).rgb * vec3(0.28, 0.26, 0.36);
	vec3 stone = mix(stone_wall, stone_floor, is_top);

	// Interior depth occlusion (0 at sculpted rim -> 1 deep rock interior)
	float depth = clamp(COLOR.r, 0.0, 1.0);
	float rim = pow(1.0 - depth, 2.6);
	vec3 col = mix(stone, stone * deep_tint * 2.2, smoothstep(0.06, 0.88, depth));

	// Cool eerie yellow-green moonlight sheen along wet upper flagstones & beveled rims
	float sky_shimmer = 0.78 + 0.22 * sin(v_world.x * 2.4) * cos(v_world.z * 3.1);
	col += rim_tint * rim * (0.14 + 0.22 * is_top * sky_shimmer);

	// Dramatic warm amber lantern sanctuary pool + shimmering wet puddle reflections on top surface!
	vec3 delta = v_world - lantern_pos;
	delta.z *= 0.55;
	float dist = length(delta);
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	float att2 = att * att;
	vec3 amber = vec3(1.0, 0.66, 0.24);
	col += stone * amber * att2 * (2.2 + 2.4 * is_top) * lantern_energy;

	// Animated wet rain-slick puddle reflection band right beneath the lantern
	float ripple = 0.76 + 0.24 * sin(v_world.x * 8.5 + TIME * 3.6) * cos(v_world.z * 6.0 - TIME * 2.4);
	float puddle = exp(-abs(delta.x) * 0.28) * smoothstep(3.8, 0.2, abs(delta.y)) * is_top * ripple;
	col += vec3(1.0, 0.76, 0.36) * puddle * 0.52 * lantern_energy;

	col = mix(col, fog_color, fog_amount);
	ALBEDO = col;
	ALPHA = COLOR.a;
}
