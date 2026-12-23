shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, shadows_disabled;

// The painted distance: night sky, moon, ridges with mist between them, a village in the valley. UV.x goes around, UV.y upwards.
// Forward+ shows the same colour much brighter
uniform float weight = 1.0;
const float WAY = 6.2831;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float wave(float x, float seed) {
	float i = floor(x), f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(hash(vec2(i, seed)), hash(vec2(i + 1.0, seed)), f);
}

float ridge(float x, float seed) {
	return 0.6 * wave(x, seed) + 0.28 * wave(x * 2.3, seed + 3.0) + 0.12 * wave(x * 6.1, seed + 7.0);
}

float firs(float x, float seed) {
	// a comb of pointed trees of different heights
	float i = floor(x), f = abs(fract(x) - 0.5) * 2.0;
	return (0.4 + 0.6 * hash(vec2(i, seed))) * (1.0 - f);
}

void fragment() {
	float a = UV.x * WAY, h = UV.y + 0.10;
	vec3 c = mix(vec3(0.10, 0.17, 0.30), vec3(0.012, 0.022, 0.06), smoothstep(0.0, 0.42, h));
	vec2 cell = floor(vec2(a * 1.5, h) * 130.0);
	vec2 star = fract(vec2(a * 1.5, h) * 130.0) - 0.5;
	if (hash(cell) > 0.985) {
		c += vec3(0.7, 0.8, 1.0) * smoothstep(0.16, 0.02, length(star)) * hash(cell + 3.0);
	}
	vec2 m = vec2((a - 1.215) * 1.5, h - 0.100);
	float d = length(m);
	c += vec3(0.35, 0.45, 0.62) * exp(-d * 9.0);
	float veil = wave(a * 7.0 + h * 30.0, 2.0) * wave(h * 60.0 - a * 3.0, 5.0);
	c = mix(c, vec3(0.93, 0.95, 0.88) * (0.86 + 0.14 * wave((m.x + m.y) * 60.0, 1.0)), smoothstep(0.034, 0.031, d));
	c = mix(c, vec3(0.10, 0.15, 0.25), 0.55 * smoothstep(0.35, 0.7, veil) * smoothstep(0.30, 0.05, h));
	for (int i = 0; i < 4; i++) {
		float k = float(i);
		float top = 0.045 - 0.075 * k + (0.10 - 0.012 * k) * (ridge(a * (8.0 + 4.0 * k), 11.0 + k * 9.0) - 0.4);
		top += (i > 0 ? 0.006 + 0.003 * k : 0.0) * firs(a * (620.0 - 130.0 * k), k);
		vec3 rock = mix(vec3(0.085, 0.13, 0.22), vec3(0.012, 0.022, 0.045), k / 3.0);
		vec3 mist = vec3(0.16, 0.23, 0.36) * (1.0 - 0.18 * k);
		float down = top - h;
		if (down > 0.0) {
			c = mix(rock, mist, smoothstep(0.0, 0.085, down) * 0.8);
			if (i == 2) {
				// roofs and lit windows in the valley
				vec2 at = vec2(a * 110.0, down * 330.0);
				float house = floor(at.x), side = abs(fract(at.x) - 0.5);
				float here = step(0.45, hash(vec2(house, 8.0)));
				float base = 4.0 + 3.0 * hash(vec2(house, 4.0));
				float roof = at.y - base + (0.5 - side) * 3.2 - 1.6;
				if (here > 0.0 && side < 0.40 && roof > 0.0 && at.y < base + 3.0) {
					c = vec3(0.014, 0.022, 0.042);
					vec2 w = fract(vec2(at.x * 4.0, at.y * 0.9)) - 0.5;
					if (at.y > base + 0.7 && abs(w.x) < 0.22 && abs(w.y) < 0.30 && hash(floor(vec2(at.x * 4.0, at.y * 0.9))) > 0.45) {
						c = vec3(1.0, 0.62, 0.22);
					}
				}
			}
		}
	}
	ALBEDO = c * weight;
}
