shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Hero Wet Flagstones Shader matching concept_rooftop_witch.jpg:
// Deep velvety plum-charcoal rectangular paving tiles (65% damp dark stone, 35% distinct organic
// rain puddles mirroring the bright sulfur-chartreuse sky & molten honey-amber lantern light!).

uniform vec3 stone_dark : source_color = vec3(0.115, 0.098, 0.148);
uniform vec3 stone_mid : source_color = vec3(0.205, 0.175, 0.245);
uniform vec3 grout_color : source_color = vec3(0.055, 0.046, 0.072);
uniform vec3 sky_refl_color : source_color = vec3(0.62, 0.65, 0.54);
uniform vec3 sky_core_color : source_color = vec3(0.86, 0.89, 0.66);
uniform vec2 tile_scale = vec2(1.05, 1.65);
uniform float puddle_amount : hint_range(0.0, 1.0) = 0.56;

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

vec2 rain_ripples(vec2 p) {
	vec2 cell = floor(p), sum = vec2(0.0);
	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			vec2 c = cell + vec2(float(x), float(y));
			float rnd = hash21(c);
			float t = fract(TIME * 1.15 + rnd);
			float cycle = floor(TIME * 1.15 + rnd);
			vec2 center = c + vec2(hash21(c + cycle), hash21(c + cycle + 13.7));
			vec2 to = p - center;
			float d = length(to);
			float ring = sin((d - t * 0.72) * 40.0) * smoothstep(0.09, 0.0, abs(d - t * 0.72)) * (1.0 - t);
			sum += (to / max(d, 0.002)) * ring;
		}
	}
	return sum;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// Staggered running-bond Gothic flagstones with slightly irregular lengths
	vec2 p = v_world_pos.xz * tile_scale;
	float row = floor(p.y);
	p.x += mod(row, 2.0) * 0.46 + (hash21(vec2(row, 3.1)) - 0.5) * 0.28;
	p.x *= (0.88 + 0.24 * hash21(vec2(row, 9.7)));

	vec2 cell = floor(p);
	vec2 f = fract(p);
	float h0 = hash21(cell);
	float h1 = hash21(cell + 19.3);
	float h2 = hash21(cell + 47.7);

	float gx = min(f.x, 1.0 - f.x);
	float gy = min(f.y, 1.0 - f.y);
	float edge_d = min(gx, gy * 0.70);
	float mortar = 1.0 - smoothstep(0.020, 0.048, edge_d);
	float bevel = smoothstep(0.032, 0.065, edge_d) * (1.0 - smoothstep(0.065, 0.120, edge_d));

	// Deep velvety plum-violet base stone (keeps strong dark contrast next to bright puddles!)
	vec3 tile_col = mix(stone_dark, stone_mid, 0.20 + 0.72 * h0);
	tile_col = mix(tile_col, grout_color, mortar);

	// Distinct organic rain puddles concentrated along the center-right open bridge strip (matches concept!)
	float lane_center = 1.0 - smoothstep(0.55, 2.05, abs(v_world_pos.z + 0.15));
	float macro_n = 0.56 * noise2(v_world_pos.xz * 0.42 + vec2(2.1, -0.5))
	              + 0.30 * noise2(v_world_pos.xz * 1.02 - vec2(0.7, 1.9))
	              + 0.14 * h1;
	float puddle = smoothstep(1.0 - puddle_amount, 1.0 - puddle_amount + 0.22, macro_n * 0.86 + lane_center * 0.22);
	float tile_sheen = smoothstep(0.62, 0.94, h2) * 0.36;
	float wet = clamp(max(puddle * 0.96, 0.18 + tile_sheen) * (1.0 - mortar * 0.78), 0.05, 0.98);

	// Faceted per-tile subtle tilt + bevel + puddle raindrop ripples
	vec2 tilt = (vec2(h1, h2) - 0.5) * 0.10 * (1.0 - puddle * 0.82);
	vec2 bevel_n = vec2(
		(f.x < 0.10 ? -1.0 : (f.x > 0.90 ? 1.0 : 0.0)),
		(f.y < 0.12 ? -1.0 : (f.y > 0.88 ? 1.0 : 0.0))
	) * bevel * 0.22;
	vec2 ripples = rain_ripples(v_world_pos.xz * 1.9) * 0.038 * puddle;
	vec3 world_n = normalize(vec3(tilt.x + bevel_n.x + ripples.x, 1.0, tilt.y + bevel_n.y + ripples.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(world_n, 0.0)).xyz);

	// Grazing Fresnel mirror reflection — crisp silvery-chartreuse mirror puddles on dark plum stone!
	vec3 view_w = normalize(CAMERA_POSITION_WORLD - v_world_pos);
	vec3 refl_w = reflect(-view_w, world_n);
	float ndv = clamp(dot(world_n, view_w), 0.0, 1.0);
	float fresnel = 0.05 + 0.95 * pow(1.0 - ndv, 2.5);

	vec3 sky_dir = normalize(vec3(0.55, 0.42, -0.72));
	float sky_core = pow(max(dot(refl_w, sky_dir), 0.0), 3.0);
	float sky_band = smoothstep(0.02, 0.65, refl_w.y);
	vec3 sky_refl = mix(sky_refl_color * 0.46, sky_core_color, sky_core * 0.76) * sky_band;

	float puddle_mirror = (puddle * 0.82 + tile_sheen * 0.18) * fresnel * (0.42 + 0.58 * lane_center);

	ALBEDO = mix(tile_col, tile_col * 0.52, puddle * 0.55) + vec3(bevel * 0.016);
	ROUGHNESS = mix(0.80, 0.05, wet);
	SPECULAR = mix(0.38, 1.0, wet);
	METALLIC = 0.04;
	EMISSION = sky_refl * puddle_mirror * 0.44 + stone_dark * 0.12;
}
