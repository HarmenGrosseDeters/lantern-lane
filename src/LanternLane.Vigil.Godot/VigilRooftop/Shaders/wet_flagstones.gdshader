shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Hero Wet Flagstones Shader calibrated directly against concept_rooftop_witch.jpg (Iteration 6):
// - Deep velvety matte smoky charcoal-slate flagstones
// - Sharp-edged organic rain puddles gleaming like COOL SILVERY-PEWTER liquid mirrors across the open bridge
// - Crisp dark wet-stone shorelines + overhead canopy/balustrade reflection shadow modulation
// - Deep molten honey-amber lantern sheen around the Hunter's boots (plus real SSR on Windows Vulkan!)

uniform vec3 stone_dark : source_color = vec3(0.072, 0.070, 0.095);
uniform vec3 stone_mid : source_color = vec3(0.138, 0.134, 0.168);
uniform vec3 grout_color : source_color = vec3(0.028, 0.026, 0.040);
uniform vec3 sky_refl_color : source_color = vec3(0.72, 0.76, 0.78);
uniform vec3 sky_core_color : source_color = vec3(0.92, 0.94, 0.80);
uniform vec2 tile_scale = vec2(1.02, 1.58);
uniform float puddle_amount : hint_range(0.0, 1.0) = 0.54;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.53);
	return fract(p.x * p.y);
}

float noise2(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
		mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x),
		f.y);
}

float fbm(vec2 p) {
	float v = 0.0, a = 0.52;
	for (int i = 0; i < 4; i++) {
		v += noise2(p) * a;
		p = p * 2.07 + vec2(11.3, 5.9);
		a *= 0.48;
	}
	return v;
}

vec2 rain_ripples(vec2 p) {
	vec2 cell = floor(p), sum = vec2(0.0);
	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			vec2 c = cell + vec2(float(x), float(y));
			float rnd = hash21(c);
			float t = fract(TIME * 1.12 + rnd);
			float cycle = floor(TIME * 1.12 + rnd);
			vec2 center = c + vec2(hash21(c + cycle), hash21(c + cycle + 13.7));
			vec2 to = p - center;
			float d = length(to);
			float ring = sin((d - t * 0.70) * 38.0) * smoothstep(0.085, 0.0, abs(d - t * 0.70)) * (1.0 - t);
			sum += (to / max(d, 0.002)) * ring;
		}
	}
	return sum;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = v_world_pos.xz * tile_scale;
	float row = floor(p.y);
	p.x += mod(row, 2.0) * 0.48 + (hash21(vec2(row, 3.1)) - 0.5) * 0.34;
	p.x *= (0.82 + 0.34 * hash21(vec2(row, 9.7)));

	vec2 cell = floor(p);
	vec2 f = fract(p);
	float h0 = hash21(cell);
	float h1 = hash21(cell + 19.3);
	float h2 = hash21(cell + 47.7);

	float gx = min(f.x, 1.0 - f.x);
	float gy = min(f.y, 1.0 - f.y);
	float edge_d = min(gx, gy * 0.72);
	float mortar = 1.0 - smoothstep(0.015, 0.044, edge_d);
	float bevel = smoothstep(0.028, 0.056, edge_d) * (1.0 - smoothstep(0.056, 0.105, edge_d));

	float crack_mask = step(0.75, h2);
	float crack_d = abs((f.x - 0.5) * 0.8 + (f.y - 0.5) * 0.5 + (noise2(v_world_pos.xz * 7.5) - 0.5) * 0.18);
	float crack = crack_mask * (1.0 - smoothstep(0.007, 0.020, crack_d)) * (1.0 - mortar);

	// Deep matte charcoal-slate stone (lets bright glassy puddles & golden lantern shimmer POP!)
	float macro_stone = fbm(v_world_pos.xz * 0.55);
	vec3 tile_col = mix(stone_dark, stone_mid, clamp(0.16 + 0.62 * h0 + 0.24 * macro_stone, 0.0, 1.0));
	tile_col = mix(tile_col, grout_color, clamp(mortar + crack * 0.65, 0.0, 1.0));

	// Sharp-edged organic rain puddles concentrated along the open center-right bridge (matches concept_rooftop_witch.jpg!)
	float lane_center = 1.0 - smoothstep(0.70, 2.15, abs(v_world_pos.z + 0.08));
	vec2 warp = vec2(fbm(v_world_pos.xz * 0.38 + vec2(4.6, -2.1)), fbm(v_world_pos.xz * 0.38 - vec2(1.9, 3.8)));
	float macro_puddle = fbm(v_world_pos.xz * 0.36 + warp * 1.10);
	float puddle_raw = macro_puddle * 0.86 + lane_center * 0.24 + (h1 - 0.5) * 0.08;
	float thresh = 1.00 - puddle_amount;
	float puddle = smoothstep(thresh, thresh + 0.038, puddle_raw);
	float damp_rim = smoothstep(thresh - 0.13, thresh + 0.01, puddle_raw) * (1.0 - puddle);

	float wet = clamp(max(puddle * 0.96, 0.14 + damp_rim * 0.42 + h2 * 0.10) * (1.0 - mortar * 0.88), 0.05, 0.98);

	vec2 tilt = (vec2(h1, h2) - 0.5) * 0.095 * (1.0 - puddle * 0.94);
	vec2 bevel_n = vec2(
		(f.x < 0.09 ? -1.0 : (f.x > 0.91 ? 1.0 : 0.0)),
		(f.y < 0.11 ? -1.0 : (f.y > 0.89 ? 1.0 : 0.0))
	) * bevel * 0.22 * (1.0 - puddle * 0.85);
	vec2 ripples = rain_ripples(v_world_pos.xz * 1.85) * 0.032 * puddle;
	vec3 world_n = normalize(vec3(tilt.x + bevel_n.x + ripples.x, 1.0, tilt.y + bevel_n.y + ripples.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(world_n, 0.0)).xyz);

	// Crisp cool silvery-pewter sky mirror puddles contrasting sharply against dark dry stone!
	vec3 view_w = normalize(CAMERA_POSITION_WORLD - v_world_pos);
	vec3 refl_w = reflect(-view_w, world_n);
	float ndv = clamp(dot(world_n, view_w), 0.0, 1.0);
	float fresnel = 0.20 + 0.80 * pow(1.0 - ndv, 1.8);

	vec3 sky_dir = normalize(vec3(0.58, 0.36, -0.72));
	float sky_core = pow(max(dot(refl_w, sky_dir), 0.0), 2.4);
	float sky_band = smoothstep(0.01, 0.56, refl_w.y);
	vec3 sky_refl = mix(sky_refl_color * 0.72, sky_core_color, sky_core * 0.52) * sky_band;

	// Architectural reflection silhouettes inside puddles (canopy ribs + flanking balustrades!)
	float under_canopy = smoothstep(5.2, 6.6, v_world_pos.x);
	float rib_shadow = 1.0 - under_canopy * (0.48 + 0.26 * pow(abs(sin(v_world_pos.x * 1.78)), 6.0));
	float curb_shadow = 0.45 + 0.55 * lane_center;
	float puddle_mirror = puddle * fresnel * rib_shadow * curb_shadow;

	vec3 base_albedo = mix(tile_col, tile_col * 0.44, damp_rim * 0.65 + puddle * 0.80);
	base_albedo += vec3(bevel * 0.008 * (1.0 - puddle));

	ALBEDO = base_albedo;
	ROUGHNESS = mix(0.80, 0.105, wet);
	SPECULAR = mix(0.28, 0.88, wet);
	METALLIC = mix(0.02, 0.08, puddle);
	EMISSION = sky_refl * puddle_mirror * 0.94 + vec3(0.022, 0.021, 0.030) * (1.0 - mortar * 0.6);
}
