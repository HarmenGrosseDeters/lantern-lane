shader_type spatial;
render_mode unshaded, cull_disabled;

// True 3D Normal-Lit Sculpted 2.5D Bas-Relief Shader (PolygonRelief2d / PolygonReliefGenerator / GearMesh2d).
// Uses ALPHA_SCISSOR_THRESHOLD so all curved floors, arches, islands, rubble, and gears render
// in Godot's hardware Z-buffered opaque pass with ZERO transparent sorting artifacts!

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 meters_per_tile = vec2(1.0, 1.0);
uniform vec3 base_tint : source_color = vec3(0.74, 0.70, 0.82);
uniform vec3 moss_tint : source_color = vec3(0.54, 0.64, 0.44);
uniform vec3 deep_ao_tint : source_color = vec3(0.11, 0.09, 0.17);
uniform vec3 moon_dir = vec3(-0.38, 0.82, 0.44);
uniform vec3 moon_color : source_color = vec3(0.68, 0.76, 0.50);
uniform vec3 fog_color : source_color = vec3(0.62, 0.68, 0.46);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;

// Dynamic world-space Hunter lantern
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.5);
uniform float lantern_energy = 1.15;
uniform float lantern_radius = 12.5;
uniform float specular_strength = 0.24;

// Storm-lightning silhouette inversion (F3) & refined M.C. Escher copperplate etching (F5)
uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;
uniform float escher_hatch : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_world;
varying vec3 v_normal_w;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec2 uv = UV;
	if (meters_per_tile.x > 0.01) {
		uv = UV * meters_per_tile;
	}
	vec3 tex = texture(albedo_tex, uv).rgb;
	vec3 N = normalize(v_normal_w);

	// Blend damp mossy patina gently onto upward-facing sculpted relief shelves
	float up_moss = smoothstep(0.66, 0.94, N.y * 0.5 + 0.5) * COLOR.g;
	vec3 albedo = mix(tex * base_tint, tex * moss_tint, up_moss * 0.44);

	// Cavity / crevice AO from Poisson curvature
	float ao = mix(1.0, 0.34, clamp(COLOR.r, 0.0, 1.0));
	vec3 col = albedo * mix(deep_ao_tint * 2.0, vec3(1.0), ao);

	// Directional cool chartreuse moonlight grazing across real 3D relief normals
	vec3 L_moon = normalize(moon_dir);
	float ndl_moon = max(dot(N, L_moon), 0.0);
	float rim_edge = pow(1.0 - max(abs(N.z), 0.0), 2.0) * (0.40 + 0.60 * max(N.y, 0.0));
	col += albedo * moon_color * ndl_moon * 0.34 * ao;
	col += moon_color * rim_edge * 0.22 * (0.35 + 0.65 * COLOR.b);

	// Real 3D moving warm amber lantern diffuse + velvety soft specular
	vec3 to_light = lantern_pos - v_world;
	float dist = length(to_light);
	vec3 L = to_light / max(dist, 0.001);
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	float att2 = att * att;
	float ndl = max(dot(N, L), 0.0);
	float wrap_ndl = max((dot(N, L) + 0.32) / 1.32, 0.0);
	vec3 V = normalize(CAMERA_POSITION_WORLD - v_world);
	vec3 H = normalize(L + V);
	float spec = pow(max(dot(N, H), 0.0), 20.0) * specular_strength * (0.45 + 0.55 * up_moss);

	vec3 amber = vec3(1.0, 0.68, 0.26);
	col += albedo * amber * wrap_ndl * att2 * 1.42 * lantern_energy;
	col += vec3(1.0, 0.78, 0.42) * (spec + ndl * 0.10) * att2 * lantern_energy;

	// Refined "less is more" M.C. Escher hand-tinted copperplate etching:
	// keeps ~76% of Vigil's painterly plum-stone & bronze palette with crisp etched burin lines in shadows & ridges!
	if (escher_hatch > 0.001) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		float shade = smoothstep(0.26, 0.84, 1.0 - luma * 1.44 + COLOR.r * 0.38);
		vec2 p = v_world.xy + vec2(v_world.z * 0.55, -v_world.z * 0.36);
		float h1 = sin((p.x * 0.78 + p.y * 0.62 + N.x * 0.12) * 80.0);
		float h2 = sin((p.x * 0.58 - p.y * 0.81 - N.y * 0.12) * 88.0);
		float stroke1 = smoothstep(0.16, 0.72, h1) * shade;
		float stroke2 = smoothstep(0.26, 0.78, h2) * smoothstep(0.36, 0.90, shade);
		float ink = clamp(max(stroke1 * 0.64, stroke2 * 0.78), 0.0, 0.78);
		vec3 subtle_litho = mix(col, vec3(luma * 1.02, luma * 1.00, luma * 0.94), 0.22);
		vec3 engraved = mix(subtle_litho, vec3(0.04, 0.035, 0.085), ink * 0.60);
		engraved += vec3(0.88, 0.86, 0.74) * rim_edge * 0.24;
		col = mix(col, engraved, escher_hatch);
	}

	// Storm-lightning silhouette inversion: suppress rim on flat horizontal floor faces!
	if (lightning_flash > 0.001) {
		float v_rim = rim_edge * (1.0 - abs(N.y) * 0.85);
		vec3 sil = mix(vec3(0.025, 0.02, 0.055), vec3(0.86, 0.94, 0.68), v_rim * 0.85);
		col = mix(col, sil, lightning_flash * 0.86);
	}

	col = mix(col, fog_color, fog_amount);
	ALBEDO = col;
	ALPHA = COLOR.a;
	ALPHA_SCISSOR_THRESHOLD = 0.14;
}
