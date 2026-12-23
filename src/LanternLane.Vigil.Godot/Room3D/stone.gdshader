shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 figures[4];
uniform bool cutaway = false;
uniform float gloss = 0.35;
// how much pitted surface stone gets, point by point; only for what never moves, because it goes by the place in the room
uniform float rough = 0.0;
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

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
}

void fragment() {
	if (cutaway && world.y > 0.55) {
		// stone between the camera and a figure becomes a fine grid that lets the figure through
		for (int i = 0; i < 4; i++) {
			vec3 f = (VIEW_MATRIX * vec4(figures[i], 1.0)).xyz;
			if (figures[i].y > -50.0 && VERTEX.z > f.z + 0.7) {
				vec2 at = VERTEX.xy * (f.z / VERTEX.z);
				float open = 1.0 - smoothstep(0.55, 1.35, distance(at, f.xy));
				ivec2 q = ivec2(FRAGCOORD.xy) & ivec2(3);
				int order = ((q.x ^ q.y) & 1) * 8 + (q.y & 1) * 4 + (((q.x ^ q.y) >> 1) & 1) * 2 + ((q.y >> 1) & 1);
				if (open * 0.94 > (float(order) + 0.5) / 16.0) {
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
	ROUGHNESS = 1.0 - gloss;
	SPECULAR = 0.35;
}
