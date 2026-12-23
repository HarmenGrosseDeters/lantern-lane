shader_type fog;

// light that falls through pointed windows in a wall: a place glows if the way back along the light goes through one of them
uniform vec4 windows[4];
uniform float plane;
uniform vec3 way;
uniform float reach = 6.0;
uniform vec4 tint : source_color;
uniform float strength = 1.0;

float hash(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void fog() {
	vec3 p = WORLD_POSITION;
	float far = (p.x - plane) / way.x;
	vec3 from = p - way * far;
	float light = 0.0;
	for (int i = 0; i < 4; i++) {
		vec4 w = windows[i];
		if (w.y <= 0.0) {
			continue;
		}
		float beside = abs(from.z - w.x), up = from.y;
		// the arch: a circle around the opposite foot of it
		float half_there = up > w.w ? sqrt(max(0.0, 4.0 * w.y * w.y - (up - w.w) * (up - w.w))) - w.y : w.y;
		float soft = 0.04 + 0.05 * far;
		light += smoothstep(-soft, soft, half_there - beside) * smoothstep(-soft, soft, up - w.z);
	}
	light *= exp(-far * 2.2 / reach) * (1.0 - smoothstep(0.7, 1.0, far / reach)) * step(0.0, far);
	light *= 0.65 + 0.7 * noise(p * 0.9 + vec3(TIME * 0.12, -TIME * 0.05, 0.0));
	DENSITY = light > 0.004 ? 0.03 : 0.0;
	EMISSION = tint.rgb * light * strength * 6.0;
}
