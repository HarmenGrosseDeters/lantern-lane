shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled;

// Standing water: the sky lies in it, more the flatter one looks, and the drops draw rings. COLOR.a: 1 in the middle, 0 at the edge.
uniform vec3 sky : source_color = vec3(0.50, 0.58, 0.38);
uniform vec3 dark : source_color = vec3(0.10, 0.11, 0.12);
varying vec3 world;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

// rings of one layer of drops: how the water slopes there
vec2 rings(vec2 p, float turn) {
	vec2 cell = floor(p), sum = vec2(0.0);
	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			vec2 c = cell + vec2(float(x), float(y));
			float t = fract(TIME * 1.1 + hash(c + turn));
			float when = floor(TIME * 1.1 + hash(c + turn));
			vec2 to = p - c - vec2(hash(c + when), hash(c + when + 7.0));
			float d = length(to), wave = sin((d - t * 0.9) * 38.0) * smoothstep(0.10, 0.0, abs(d - t * 0.9)) * (1.0 - t);
			sum += to / max(d, 0.001) * wave;
		}
	}
	return sum;
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 slope = rings(world.xz * 3.1, 0.0) * 0.10 + rings(world.xz * 4.7 + 5.0, 3.0) * 0.07;
	slope += (vec2(noise(world.xz * 6.0 + TIME * 0.7), noise(world.xz * 6.0 + 20.0 - TIME * 0.6)) - 0.5) * 0.035;
	vec3 n = normalize(vec3(slope.x, 1.0, slope.y));
	vec3 look = normalize(world - CAMERA_POSITION_WORLD), back = reflect(look, n);
	float grazing = 0.06 + 0.94 * pow(1.0 - clamp(-dot(look, n), 0.0, 1.0), 3.0);
	// houses stand to the left and right and hide the sky there, over the northern wall it is open
	float open = smoothstep(0.15, 0.75, back.y) * 0.6 + smoothstep(0.55, 0.95, -back.z) * 0.8;
	open *= 0.7 + 0.6 * noise(back.xz / max(back.y, 0.12) * 0.9 + TIME * 0.02);
	float cover = smoothstep(0.0, 0.35, COLOR.a + 0.35 * (noise(world.xz * 5.0) - 0.5));
	ALBEDO = vec3(0.010, 0.012, 0.012);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	ROUGHNESS = 0.05;
	SPECULAR = 0.9;
	EMISSION = mix(dark * dark, sky * 0.75, clamp(open, 0.0, 1.0)) * grazing;
	ALPHA = cover * (0.45 + 0.5 * grazing);
}

// a lamp lies in the water as a short bright path, never as a white patch
void light() {
	float gleam = pow(max(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0), 240.0);
	vec3 falls = LIGHT_COLOR * ATTENUATION * gleam;
	SPECULAR_LIGHT += falls / (1.0 + max(falls.r, max(falls.g, falls.b))) * 0.8;
}
