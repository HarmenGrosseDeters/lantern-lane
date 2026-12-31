shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Beaten iron. The marks go by the place on the piece itself, so they turn with it and a cut does not move them.
// COLOR.a: 1 on the beaten sheet, 0 on bands and rivets, which are smooth.
uniform float detail = 1.0;
// for a figure that must read against a dark room: how much it shines by itself, and a cold light round its edge
uniform float lift = 0.0;
uniform float rim = 0.0;
// how much of the iron rusts, and a pale moonlight from above the watcher's shoulder that draws its facets
uniform float rusting = 1.0;
uniform float moon = 0.0;
uniform vec3 seen_through = vec3(0.0, -100.0, 0.0);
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
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

// round dents of the hammer: the way from the nearest of a loose grid of points, which is also how the dent slopes
vec3 hammered(vec3 p) {
	vec3 cell = floor(p), way = vec3(1.0);
	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			for (int z = -1; z <= 1; z++) {
				vec3 c = cell + vec3(float(x), float(y), float(z));
				vec3 at = c + 0.25 + 0.5 * vec3(hash(c), hash(c + 17.0), hash(c + 41.0));
				if (dot(p - at, p - at) < dot(way, way)) {
					way = p - at;
				}
			}
		}
	}
	return way;
}

void vertex() {
	own = VERTEX + vec3(11.0, 3.0, 7.0);
	facing = NORMAL;
}

void fragment() {
	if (seen_through.y > -50.0) {
		// armour between the camera and the hunter lets them show through
		vec3 f = (VIEW_MATRIX * vec4(seen_through, 1.0)).xyz;
		if (VERTEX.z > f.z + 0.55 && distance(VERTEX.xy * (f.z / VERTEX.z), f.xy) < 0.55 && mod(floor(FRAGCOORD.x) + floor(FRAGCOORD.y), 2.0) < 0.5) {
			discard;
		}
	}
	vec3 iron = pow(COLOR.rgb, vec3(2.2));
	vec3 n = normalize(facing);
	float shine = 0.42;
	if (detail > 0.0) {
		vec3 slope = hammered(own * 19.0);
		float here = dot(slope, slope);
		slope -= n * dot(n, slope);
		n = normalize(n - slope * 0.24 * detail * COLOR.a);
		// rust sits in blotches and runs down from them
		float blotch = 0.6 * noise(own * vec3(9.0, 5.0, 9.0)) + 0.4 * noise(own * vec3(38.0, 13.0, 38.0));
		float rust = smoothstep(0.54, 0.72, blotch) * rusting;
		float scratch = smoothstep(0.80, 0.90, noise(own * vec3(16.0, 150.0, 16.0) + 6.0 * noise(own * 3.0)));
		iron *= mix(1.0, 0.84 + 0.36 * here, COLOR.a);
		iron = mix(iron, iron * vec3(1.35, 0.72, 0.42) + vec3(0.012, 0.004, 0.0), 0.75 * rust * detail);
		iron *= 1.0 + 0.55 * scratch * (1.0 - rust) * detail;
		shine = mix(0.52, 0.10, rust);
	}
	ALBEDO = iron;
	NORMAL = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(n, 0.0)).xyz);
	ROUGHNESS = 1.0 - shine;
	SPECULAR = 0.6;
	METALLIC = 0.15;
	float edge = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	float key = max(dot(NORMAL, normalize(vec3(-0.45, 0.65, 0.6))), 0.0);
	EMISSION = iron * (lift + moon * key * key * vec3(0.75, 0.88, 1.15)) + vec3(0.20, 0.40, 0.85) * edge * rim;
}
