shader_type spatial;
render_mode cull_disabled;

// Mode A — Pure 3D Stylized Architectural Diorama Lit PBR Shader (Little Nightmares / Inside / Trine 5).
// Uses true world-space triplanar projection (zero UV stretching on any 3D box, cylinder, arch, or soffit!),
// multi-scale normal & roughness maps, macro weathering & height-based damp grime, upward mossy patina,
// rain-slick wet cobble puddles, and Godot's real directional/spot/omni shadow maps!

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D roughness_tex : filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(0.38, 0.38);
uniform vec3 base_tint : source_color = vec3(0.48, 0.46, 0.58);
uniform vec3 moss_tint : source_color = vec3(0.34, 0.46, 0.28);
uniform float moss_strength : hint_range(0.0, 1.0) = 0.36;
uniform float normal_depth : hint_range(0.0, 3.0) = 1.65;
uniform float roughness_scale : hint_range(0.1, 1.6) = 0.86;
uniform float metallic_val : hint_range(0.0, 1.0) = 0.04;
uniform float wetness : hint_range(0.0, 1.0) = 0.0;
uniform float grime_strength : hint_range(0.0, 1.0) = 0.42;
uniform float use_triplanar : hint_range(0.0, 1.0) = 1.0;

varying vec3 v_world_pos;
varying vec3 v_world_n;

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

vec3 sample_triplanar_rgb(sampler2D tex, vec3 wp, vec3 w) {
	vec3 cx = texture(tex, wp.zy * uv_scale).rgb;
	vec3 cy = texture(tex, wp.xz * uv_scale).rgb;
	vec3 cz = texture(tex, wp.xy * uv_scale).rgb;
	return cx * w.x + cy * w.y + cz * w.z;
}

float sample_triplanar_r(sampler2D tex, vec3 wp, vec3 w) {
	float rx = texture(tex, wp.zy * uv_scale).r;
	float ry = texture(tex, wp.xz * uv_scale).r;
	float rz = texture(tex, wp.xy * uv_scale).r;
	return rx * w.x + ry * w.y + rz * w.z;
}

void fragment() {
	vec3 blend_w = pow(abs(v_world_n), vec3(4.0));
	blend_w /= max(0.0001, blend_w.x + blend_w.y + blend_w.z);

	vec3 tex;
	vec3 norm_s;
	float r_tex;
	if (use_triplanar > 0.5) {
		tex = sample_triplanar_rgb(albedo_tex, v_world_pos, blend_w);
		norm_s = sample_triplanar_rgb(normal_tex, v_world_pos, blend_w);
		r_tex = sample_triplanar_r(roughness_tex, v_world_pos, blend_w);
	} else {
		vec2 uv = UV * uv_scale;
		tex = texture(albedo_tex, uv).rgb;
		norm_s = texture(normal_tex, uv).rgb;
		r_tex = texture(roughness_tex, uv).r;
	}

	// Large-scale organic weathering & damp rain stains so repeated 3D masonry NEVER reads as tiled wallpaper
	float macro_var = 0.50
		+ 0.24 * sin(v_world_pos.x * 0.48 + v_world_pos.z * 0.35) * cos(v_world_pos.y * 0.62 - 0.5)
		+ 0.16 * sin(v_world_pos.x * 1.15 - v_world_pos.y * 0.88 + v_world_pos.z * 0.72)
		+ 0.10 * cos(v_world_pos.x * 2.30 + v_world_pos.y * 1.90);
	float rain_streak = smoothstep(0.35, 0.85,
		0.5 + 0.35 * sin(v_world_pos.x * 2.1 + v_world_pos.z * 1.4)
		    + 0.20 * cos(v_world_pos.x * 4.7 - v_world_pos.y * 0.45));
	// Ground-contact dampness near bridge deck (y ~ 0) and underside soot near arch tops (y ~ 5.5)
	float base_damp = (1.0 - smoothstep(0.0, 1.35, abs(v_world_pos.y))) * 0.32;
	float grime = clamp((1.0 - macro_var) * 0.55 + rain_streak * 0.25 + base_damp, 0.0, 1.0) * grime_strength;

	// Damp mossy patina on upward-facing ledges, arch extrados, and cobble crevices
	float up_mask = smoothstep(0.45, 0.88, v_world_n.y) * moss_strength * (0.55 + 0.45 * macro_var);
	vec3 col = mix(tex * base_tint, tex * moss_tint, up_mask);
	col *= mix(1.0, 0.48, grime);

	// Organic rain-slick puddles on horizontal 3D flagstones (drives vivid PBR specular reflections!)
	float rough = clamp(r_tex * roughness_scale, 0.06, 0.96);
	float spec = 0.52;
	if (wetness > 0.01 && v_world_n.y > 0.65) {
		vec2 p = v_world_pos.xz;
		float pool = smoothstep(0.38, 0.68,
			0.50
			+ 0.28 * sin(p.x * 0.62 + 0.4) * cos(p.y * 1.10 - 0.3)
			+ 0.20 * sin(p.x * 1.38 - p.y * 0.92));
		rough = mix(rough, 0.05, pool * wetness);
		col = mix(col, col * 0.54, pool * wetness * 0.55);
		spec = mix(0.55, 0.96, pool * wetness);
	}

	// Vertex color ambient occlusion (skip Godot default white 1,1,1 on BoxMesh/CylinderMesh primitives)
	bool is_default_white = (COLOR.r > 0.99 && COLOR.g > 0.99 && COLOR.b > 0.99);
	float ao = is_default_white ? 1.0 : mix(1.0, 0.40, clamp(COLOR.r, 0.0, 1.0) * 0.72);

	ALBEDO = col * ao;
	NORMAL_MAP = norm_s;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = rough;
	METALLIC = metallic_val;
	SPECULAR = spec;
	RIM = 0.26;
	RIM_TINT = 0.42;
}
