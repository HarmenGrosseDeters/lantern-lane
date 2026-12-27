shader_type spatial;
render_mode cull_disabled;

// Mode B — Pure 2.5D Painterly Relit Parallax Shader (Ori / Replaced / Hollow Knight).
// TRUE LIT PBR PIPELINE (NOT unshaded!): samples paired normal maps so Godot's real shadow-casting
// DirectionalLight3D moonlight, streetlamp SpotLight3D, and Hunter OmniLight3D physically relight
// lineless painted artwork, while depth-plane contrast compression & mist veil enforce crisp depth hierarchy!

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float normal_depth : hint_range(0.0, 3.0) = 1.25;
uniform float roughness_val : hint_range(0.05, 1.0) = 0.68;
uniform float specular_val : hint_range(0.0, 1.0) = 0.45;
uniform float alpha_scissor : hint_range(0.01, 0.9) = 0.18;

// Atmospheric depth-plane separation (Ori / Hollow Knight value hierarchy)
uniform float contrast_compress : hint_range(0.0, 0.85) = 0.0;
uniform vec3 depth_midtone : source_color = vec3(0.24, 0.26, 0.32);
uniform vec3 mist_color : source_color = vec3(0.56, 0.64, 0.46);
uniform float mist_veil : hint_range(0.0, 0.92) = 0.0;
uniform float self_illuminate : hint_range(0.0, 1.5) = 0.0;
uniform float emissive_warm_boost : hint_range(0.0, 3.0) = 0.0;
uniform float rim_strength : hint_range(0.0, 1.0) = 0.25;

void fragment() {
	vec2 uv = UV * uv_scale;
	vec4 tex = texture(albedo_tex, uv);
	float alpha = tex.a * tint.a * COLOR.a;

	vec3 base_rgb = tex.rgb * tint.rgb;
	// Compress contrast smoothly on receding background layers so they never compete with the Hunter!
	base_rgb = mix(base_rgb, depth_midtone, contrast_compress);

	// Blend atmospheric depth mist softly into albedo AND subtle sky-scatter emission
	vec3 col = mix(base_rgb, mist_color, mist_veil * 0.72);
	vec3 em = mist_color * mist_veil * 0.34 + base_rgb * self_illuminate;

	// Selective warm golden glow for lantern glass / candle flames / bioluminescent spores
	if (emissive_warm_boost > 0.001) {
		float warm = smoothstep(0.48, 0.82, tex.r) * smoothstep(0.28, 0.68, tex.g) * (1.0 - smoothstep(0.58, 0.92, tex.b));
		em += vec3(1.0, 0.70, 0.26) * warm * emissive_warm_boost;
	}

	ALBEDO = col;
	NORMAL_MAP = texture(normal_tex, uv).rgb;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = roughness_val;
	SPECULAR = specular_val;
	METALLIC = 0.02;
	RIM = rim_strength;
	RIM_TINT = 0.55;
	EMISSION = em;
	ALPHA = alpha;
	ALPHA_SCISSOR_THRESHOLD = alpha_scissor;
}
