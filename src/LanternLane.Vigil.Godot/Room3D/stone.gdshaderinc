// the stone of the rooms, included by stone.gdshader and slabs.gdshader
#ifdef FLOOR_SLABS
const bool FLOOR = true;
#else
const bool FLOOR = false;
#endif

uniform vec3 figures[4];
uniform bool cutaway = false;
// the whole piece as a grid, 0 to 1
uniform float open = 0.0;
uniform float gloss = 0.35;
// how much pitted surface stone gets, point by point; only for what never moves, because it goes by the place in the room
uniform float rough = 0.0;
// heavy blows: x, z and strength (w) of each; on the floor UV is the middle of the slab
uniform int marked = 0;
uniform vec4 marks[20];
varying vec3 world;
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

float pits(vec3 p) {
	return 0.55 * noise(p * 17.0) + 0.30 * noise(p * 41.0) + 0.15 * noise(p * 90.0);
}

// slabs around a blow sink and lean towards it; never upwards, where salt and the shapes of attacks lie
void give_way(vec2 slab, inout vec3 v, inout vec3 n) {
	float own = hash(vec3(slab, 1.0));
	float down = 0.0;
	vec2 lean = vec2(0.0);
	for (int i = 0; i < marked; i++) {
		vec2 to = marks[i].xz - slab;
		float w = marks[i].w * (1.0 - smoothstep(0.25, 1.25, length(to)));
		down += 0.026 * w * (0.5 + own);
		lean += w * (0.045 + 0.03 * own) * to / max(length(to), 0.15);
	}
	lean /= max(1.0, length(lean) / 0.07);
	v.y -= clamp(down + dot(v.xz - slab, lean), -0.004, 0.068);
	n = normalize(n + vec3(lean.x, 0.0, lean.y) * 2.5);
}

void vertex() {
#ifdef FLOOR_SLABS
	give_way(UV, VERTEX, NORMAL);
#endif
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
}

void fragment() {
	if (cutaway && world.y > 0.55) {
		// stone between the camera and a figure becomes a fine grid that lets the figure through
		ivec2 q = ivec2(FRAGCOORD.xy) & ivec2(3);
		int order = ((q.x ^ q.y) & 1) * 8 + (q.y & 1) * 4 + (((q.x ^ q.y) >> 1) & 1) * 2 + ((q.y >> 1) & 1);
		float grid = (float(order) + 0.5) / 16.0;
		if (open * 0.82 > grid) {
			discard;
		}
		for (int i = 0; i < 4; i++) {
			vec3 f = (VIEW_MATRIX * vec4(figures[i], 1.0)).xyz;
			if (figures[i].y > -50.0 && VERTEX.z > f.z + 0.7) {
				vec2 at = VERTEX.xy * (f.z / VERTEX.z);
				float near = 1.0 - smoothstep(0.55, 1.35, distance(at, f.xy));
				if (near * 0.94 > grid) {
					discard;
				}
			}
		}
	}
	ALBEDO = pow(COLOR.rgb, vec3(2.2));
	if (rough > 0.0) {
		const float e = 0.012;
		float here = pits(world);
		vec3 slope = vec3(pits(world + vec3(e, 0, 0)), pits(world + vec3(0, e, 0)), pits(world + vec3(0, 0, e))) - here;
		vec3 n = normalize(facing);
		slope -= n * dot(n, slope);
		NORMAL = normalize((VIEW_MATRIX * vec4(normalize(n - slope * rough * 0.9), 0.0)).xyz);
		ALBEDO *= 0.78 + 0.44 * here;
	}
	// only the nearest blow draws its cracks
	float r = 1.5, w = 0.0, seed = 0.0;
	vec3 to = vec3(0.0);
	for (int i = 0; i < marked; i++) {
		vec3 d = world - marks[i].xyz;
		float far = FLOOR ? length(d.xz) : length(d);
		if (far < r && marks[i].w > 0.0) {
			r = far;
			to = d;
			w = marks[i].w;
			seed = marks[i].x * 3.1 + marks[i].z * 7.7;
		}
	}
	if (w > 0.0) {
		float coarse = noise(world * 3.5) - 0.5, fine = noise(world * 11.0) - 0.5, crack, dust = 0.0;
		if (FLOOR) {
			// they run out from the blow in broken lines, each to its own length
			float turn = atan(to.z, to.x) / 6.28318 * 9.0 + 0.70 * coarse + 0.28 * fine;
			float ray = floor(turn);
			float far = 0.70 + 0.80 * hash(vec3(mod(ray + 9.0, 9.0), seed, 2.0));
			float beside = abs(fract(turn) - 0.5) * 6.28318 * r / 9.0;
			crack = (1.0 - smoothstep(0.5, 1.0, beside / (0.045 * (1.0 - r / far) + 0.006))) * step(r, far) * step(0.10, r);
			float ring = abs(r - 0.42 - 0.22 * coarse);
			crack = max(crack, (1.0 - smoothstep(0.010, 0.022, ring)) * step(-0.12, fine));
			dust = 1.0 - smoothstep(0.08, 0.60, r + 0.25 * fine);
		} else {
			float vein = abs(noise(world * vec3(4.2, 3.0, 4.2)) - 0.5) + 0.25 * abs(fine);
			crack = (1.0 - smoothstep(0.012, 0.045, vein)) * (1.0 - smoothstep(0.7, 1.35, r));
		}
		ALBEDO = mix(ALBEDO, vec3(0.50, 0.46, 0.40), 0.55 * dust * w);
		ALBEDO *= 1.0 - 0.90 * crack * w;
	}
	ROUGHNESS = 1.0 - gloss;
	SPECULAR = 0.35;
}
