shader_type fog;

// fog that comes in through a door: thick at the sill, torn into swathes, gone after a few metres
uniform vec3 source;
uniform float reach = 3.0;
uniform float high = 1.2;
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
	vec3 p = WORLD_POSITION, d = p - source;
	float near = 1.0 - smoothstep(0.15, 1.0, length(d.xz) / reach);
	vec3 q = p * 1.1 + vec3(-TIME * 0.22, -TIME * 0.06, TIME * 0.05);
	float swathe = 0.6 * noise(q) + 0.4 * noise(q * 2.3);
	float top = high * (0.35 + 0.65 * near) * (0.5 + swathe);
	float thick = near * (1.0 - smoothstep(0.3, 1.0, max(d.y, 0.0) / top)) * smoothstep(0.30, 0.62, swathe + 0.35 * near);
	DENSITY = thick * 0.55;
	ALBEDO = tint.rgb;
	EMISSION = tint.rgb * thick * strength * 0.55;
}
