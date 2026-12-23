shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Aged cast church bronze with organic green verdigris patina.
// Marks go by the local place on the bell so they move with her and never swim.
// COLOR.a is a continuous oxidation weight in [0, 1]:
//   0.0 = burnished raised bands, sound-bow lip, and worn clapper strike face (smooth gleaming bronze)
//   0.4 = cast bronze body (subtle sand-cast grain + organic rainwater patina streaks)
//   1.0 = heavy oxidized crevices under bands, crown shoulder, and cracked rim lips (matte green verdigris)
uniform float detail = 1.0;
uniform float flash = 0.0;
varying vec3 own;
varying vec3 facing;

float hash(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y),
		f.z);
}

// Shallow sand-cast irregularities and fine hammer marks (same cellular idea as iron.gdshader).
vec3 cast_grain(vec3 p) {
	vec3 cell = floor(p), way = vec3(1.0);
	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			for (int z = -1; z <= 1; z++) {
				vec3 c = cell + vec3(float(x), float(y), float(z));
				vec3 at = c + 0.25 + 0.5 * vec3(hash(c), hash(c + 19.0), hash(c + 43.0));
				if (dot(p - at, p - at) < dot(way, way)) {
					way = p - at;
				}
			}
		}
	}
	return way;
}

void vertex() {
	own = VERTEX + vec3(5.0, 2.0, 9.0);
	facing = NORMAL;
}

void fragment() {
	vec3 col = pow(COLOR.rgb, vec3(2.2));
	vec3 n = normalize(facing);
	float ox = clamp(COLOR.a, 0.0, 1.0);
	float burnished = 1.0 - smoothstep(0.02, 0.28, ox);
	float cast_rough = smoothstep(0.10, 0.45, ox);

	float patina = 0.0;
	float shine = mix(0.52, 0.72, burnished);
	if (detail > 0.0) {
		vec3 slope = cast_grain(own * 22.0);
		float here = dot(slope, slope);
		slope -= n * dot(n, slope);
		n = normalize(n - slope * 0.18 * detail * cast_rough);

		// Organic vertical rainwater patina runs + fine copper-carbonate mottling.
		float streak = 0.58 * noise(own * vec3(11.0, 2.8, 11.0)) + 0.42 * noise(own * vec3(32.0, 8.5, 32.0));
		float damp = smoothstep(0.38, 0.72, streak + (ox - 0.45) * 0.65);
		patina = clamp(mix(damp * 0.42, 0.45 + 0.50 * damp, smoothstep(0.35, 0.90, ox)) * cast_rough * detail, 0.0, 0.90);

		// Fine scratches across exposed bronze.
		float scratch = smoothstep(0.80, 0.91, noise(own * vec3(18.0, 145.0, 18.0) + 5.0 * noise(own * 3.5)));

		col *= mix(1.0, 0.89 + 0.24 * here, cast_rough);
		vec3 verdigris = vec3(0.055, 0.245, 0.165) + vec3(0.030, 0.085, 0.060) * noise(own * 24.0);
		col = mix(col, verdigris, patina * 0.78);
		col *= 1.0 + 0.38 * scratch * (1.0 - patina) * (0.45 + 0.55 * burnished) * detail;
		shine = mix(shine, 0.14, patina);
	}

	col = mix(col, vec3(0.92, 0.84, 0.64), clamp(flash, 0.0, 0.85));

	ALBEDO = col;
	NORMAL = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(n, 0.0)).xyz);
	ROUGHNESS = 1.0 - shine;
	SPECULAR = mix(0.72, 0.24, patina);
	METALLIC = mix(0.50, 0.05, patina);
}
