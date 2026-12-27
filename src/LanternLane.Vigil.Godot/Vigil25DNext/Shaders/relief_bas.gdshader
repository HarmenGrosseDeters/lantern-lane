shader_type spatial;
render_mode unshaded, cull_disabled;

// True 3D Normal-Lit Sculpted 2.5D Bas-Relief Shader (PolygonRelief2d).
// Uses analytical 3D normals from the Poisson heightfield so the moving warm amber lantern
// casts real 3D grazing highlights & sculpted stone shading across inflated arches, pillars & boulders!
//   COLOR.r = crevice / cavity ambient occlusion (0 = raised ridge, 1 = deep crevice)
//   COLOR.g = upward slope bias (1 = top wet moss / moonlit shelf)
//   COLOR.b = normalized relief height (0 at silhouette rim -> 1 at peak ridge)
//   COLOR.a = feathered silhouette alpha skirt

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 meters_per_tile = vec2(2.6, 2.6);
uniform vec3 base_tint : source_color = vec3(0.46, 0.44, 0.56);
uniform vec3 moss_tint : source_color = vec3(0.36, 0.46, 0.34);
uniform vec3 deep_ao_tint : source_color = vec3(0.10, 0.08, 0.16);
uniform vec3 moon_dir = vec3(-0.42, 0.78, 0.46);
uniform vec3 moon_color : source_color = vec3(0.76, 0.84, 0.58);
uniform vec3 fog_color : source_color = vec3(0.64, 0.70, 0.48);
uniform float fog_amount : hint_range(0.0, 1.0) = 0.0;

// Dynamic world-space Hunter lantern
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.5);
uniform float lantern_energy = 1.2;
uniform float lantern_radius = 12.5;
uniform float specular_strength = 0.65;

// Storm-lightning silhouette inversion (0 = normal, 1 = blinding silhouette backlight!)
uniform float lightning_flash : hint_range(0.0, 1.0) = 0.0;
// M.C. Escher woodcut / mezzotint engraving cross-hatch mode (F5 toggle: 0 = painterly Ori, 1 = Escher engraving)
uniform float escher_hatch : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_world;
varying vec3 v_normal_w;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	if (COLOR.a < 0.02) {
		discard;
	}
	vec2 uv = UV;
	if (meters_per_tile.x > 0.01) {
		uv = UV * meters_per_tile;
	}
	vec3 tex = texture(albedo_tex, uv).rgb;
	vec3 N = normalize(v_normal_w);

	// Blend damp mossy patina onto upward-facing sculpted relief shelves
	float up_moss = smoothstep(0.62, 0.92, N.y * 0.5 + 0.5) * COLOR.g;
	vec3 albedo = mix(tex * base_tint, tex * moss_tint, up_moss * 0.65);

	// Cavity / crevice AO from Poisson curvature
	float ao = mix(1.0, 0.24, clamp(COLOR.r, 0.0, 1.0));
	vec3 col = albedo * mix(deep_ao_tint * 2.2, vec3(1.0), ao);

	// Directional cool yellow-green moonlight grazing across real 3D relief normals!
	vec3 L_moon = normalize(moon_dir);
	float ndl_moon = max(dot(N, L_moon), 0.0);
	float rim_edge = pow(1.0 - max(abs(N.z), 0.0), 1.8) * (0.45 + 0.55 * max(N.y, 0.0));
	col += albedo * moon_color * ndl_moon * 0.55 * ao;
	col += moon_color * rim_edge * 0.34 * (0.3 + 0.7 * COLOR.b);

	// Real 3D moving amber lantern diffuse + grazing wet-stone Blinn-Phong specular!
	vec3 to_light = lantern_pos - v_world;
	float dist = length(to_light);
	vec3 L = to_light / max(dist, 0.001);
	float att = clamp(1.0 - dist / max(0.5, lantern_radius), 0.0, 1.0);
	float att2 = att * att;
	float ndl = max(dot(N, L), 0.0);
	// Soft wrap diffuse so bas-relief curves feel lush and velvety
	float wrap_ndl = max((dot(N, L) + 0.25) / 1.25, 0.0);
	vec3 V = normalize(CAMERA_POSITION_WORLD - v_world);
	vec3 H = normalize(L + V);
	float spec = pow(max(dot(N, H), 0.0), 22.0) * specular_strength * (0.45 + 0.55 * up_moss);

	vec3 amber = vec3(1.0, 0.68, 0.26);
	col += albedo * amber * wrap_ndl * att2 * 2.35 * lantern_energy;
	col += vec3(1.0, 0.82, 0.48) * (spec + ndl * 0.22) * att2 * lantern_energy;

	// M.C. Escher Mezzotint Engraving mode: crisp burin cross-hatching in crevices & shadows + pale lithograph highlights
	if (escher_hatch > 0.001) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		float shade = clamp(1.0 - luma * 1.45 + COLOR.r * 0.35, 0.0, 1.0);
		vec2 p = v_world.xy + vec2(v_world.z * 0.62, -v_world.z * 0.41);
		// Fine curved engraving lines oriented along 3D normal twist
		float h1 = sin((p.x * 0.78 + p.y * 0.62 + N.x * 0.14) * 58.0);
		float h2 = sin((p.x * 0.58 - p.y * 0.81 - N.y * 0.14) * 62.0);
		float h3 = sin((p.y * 0.96 + p.x * 0.28) * 96.0);
		float stroke1 = smoothstep(-0.18, 0.18, h1 - (1.0 - shade * 1.45));
		float stroke2 = smoothstep(-0.15, 0.15, h2 - (1.0 - max(0.0, shade - 0.32) * 1.75));
		float stroke3 = smoothstep(-0.12, 0.12, h3 - (1.0 - max(0.0, shade - 0.60) * 2.1));
		float ink = clamp(max(stroke1 * 0.72, max(stroke2 * 0.85, stroke3 * 0.92)), 0.0, 1.0);
		vec3 parchment = mix(vec3(luma * 1.18, luma * 1.16, luma * 1.05), col * 1.12, 0.38);
		vec3 ink_col = vec3(0.06, 0.05, 0.11);
		vec3 engraved = mix(parchment, ink_col, ink * 0.86);
		// Crisp woodcut silhouette highlight along grazing normals
		engraved += vec3(0.92, 0.90, 0.78) * rim_edge * 0.42;
		// Keep warm amber lantern burning softly over the lithograph
		engraved += amber * att2 * ndl * 0.34 * lantern_energy;
		col = mix(col, engraved, escher_hatch);
	}

	// Storm-lightning silhouette inversion: crush interior into razor-sharp Gothic ink-black with bright rim!
	if (lightning_flash > 0.001) {
		vec3 sil = mix(vec3(0.03, 0.02, 0.06), vec3(0.86, 0.94, 0.68), rim_edge * 0.85);
		col = mix(col, sil, lightning_flash * 0.88);
	}

	col = mix(col, fog_color, fog_amount);
	ALBEDO = col;
	ALPHA = COLOR.a;
}
