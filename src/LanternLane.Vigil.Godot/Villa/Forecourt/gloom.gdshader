shader_type sky;

// The sky of the storm: two layers of torn cloud drift over a glow that lies low in the fog, and a hidden moon shows where they are thin.
uniform vec3 low : source_color;
uniform vec3 high : source_color;
uniform vec3 heart = vec3(0.0, 0.25, -1.0);
// where the moon stands behind the clouds
uniform vec3 moon = vec3(-0.20, 0.46, -1.0);
// where in the clouds the evening begins
uniform vec2 begin = vec2(7.1, 5.9);
// lightning: the clouds light up from within
uniform float flash = 0.0;

float chance(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(chance(i), chance(i + vec2(1, 0)), f.x), mix(chance(i + vec2(0, 1)), chance(i + vec2(1, 1)), f.x), f.y);
}

float billow(vec2 p) {
	float sum = 0.0, part = 0.5;
	for (int i = 0; i < 5; i++) {
		sum += part * noise(p);
		p = mat2(vec2(1.62, 1.18), vec2(-1.18, 1.62)) * p + 3.7;
		part *= 0.5;
	}
	return sum;
}

void sky() {
	if (AT_CUBEMAP_PASS) {
		// nothing takes light from the sky: its small copy stays plain
		COLOR = mix(low, high, 0.5);
	} else {
		// the clouds hang on a flat ceiling: far away they crowd together
		float up = max(EYEDIR.y, 0.0);
		vec2 on = EYEDIR.xz / (up + 0.30);
		// it starts where a dark bank stands in the gap between the tower and the roof
		vec2 drift = begin + TIME * vec2(0.016, 0.007);
		float bend = billow(on * 1.3 + drift * 0.6);
		float heavy = billow(on * 2.6 + drift + bend * 1.3), torn = billow(on * 6.5 + drift * 2.3 + bend * 2.1);
		float cover = smoothstep(0.37, 0.56, heavy * 0.66 + torn * 0.38);
		float near = pow(max(dot(EYEDIR, normalize(heart)), 0.0), 3.0);
		vec3 back = mix(high, low, clamp(near * 0.85, 0.0, 1.0));
		float to_moon = max(dot(EYEDIR, normalize(moon)), 0.0);
		back += low * (0.85 * pow(to_moon, 24.0) + 0.35 * pow(to_moon, 6.0));
		// the clouds are darker than what glows behind them, and their thin edges catch it
		vec3 cloud = mix(high * 0.10, back * 0.42, smoothstep(0.60, 0.38, torn));
		vec3 c = mix(back, cloud, cover * 0.95);
		c += back * 0.35 * smoothstep(0.20, 0.45, cover) * smoothstep(0.85, 0.45, cover);
		// down at the roofs everything sinks into the fog
		c = mix(c, mix(high, low, clamp(near + 0.10, 0.0, 1.0)) * 0.80, 0.85 * (1.0 - smoothstep(0.0, 0.11, EYEDIR.y)));
		COLOR = c + vec3(0.55, 0.62, 0.80) * flash * (0.12 + 1.1 * cover * heavy);
	}
}
