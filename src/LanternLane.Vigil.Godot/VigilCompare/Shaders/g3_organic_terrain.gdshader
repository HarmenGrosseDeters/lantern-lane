shader_type spatial;
render_mode cull_disabled;

// Mode B — Lit PBR Organic geometry3Sharp Terrain Shader (CatmullRomCurve2 + PolygonEdgeRibbon2d +
// PolygonGradient2d inner cavity AO + FeatheredSkirt2d). Receives real Godot shadow maps & normal-mapped light!

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D roughness_tex : filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(0.55, 0.55);
uniform vec3 base_tint : source_color = vec3(0.68, 0.66, 0.78);
uniform vec3 moss_tint : source_color = vec3(0.48, 0.60, 0.38);
uniform float normal_depth : hint_range(0.0, 3.0) = 1.45;
uniform float mist_veil : hint_range(0.0, 0.9) = 0.0;
uniform vec3 mist_color : source_color = vec3(0.56, 0.64, 0.46);
uniform float wetness : hint_range(0.0, 1.0) = 0.65;

varying vec3 v_world_pos;

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 uv = UV * uv_scale;
	vec3 tex = texture(albedo_tex, uv).rgb;
	float r_tex = texture(roughness_tex, uv).r;

	// COLOR.r = inner cavity/depth AO (PolygonGradient2d), COLOR.g = upward moss slope, COLOR.a = feathered skirt
	float up_moss = clamp(COLOR.g, 0.0, 1.0);
	vec3 col = mix(tex * base_tint, tex * moss_tint, up_moss * 0.52);
	float ao = mix(1.0, 0.32, clamp(COLOR.r, 0.0, 1.0));
	col *= ao;

	// Rain-slick wet top cobbles catching warm lantern & streetlamp specular reflections
	float rough = clamp(r_tex * 0.85, 0.08, 0.95);
	float pool = smoothstep(0.45, 0.75, 0.5 + 0.32 * sin(v_world_pos.x * 0.65) + 0.18 * cos(v_world_pos.x * 1.6));
	rough = mix(rough, 0.10, pool * wetness * up_moss);

	col = mix(col, mist_color, mist_veil * 0.75);

	ALBEDO = col;
	NORMAL_MAP = texture(normal_tex, uv).rgb;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = rough;
	SPECULAR = mix(0.48, 0.88, pool * wetness * up_moss);
	RIM = 0.34;
	RIM_TINT = 0.55;
	EMISSION = mist_color * mist_veil * 0.30 + col * 0.14;
	ALPHA = clamp(COLOR.a, 0.0, 1.0);
	ALPHA_SCISSOR_THRESHOLD = 0.10;
}
