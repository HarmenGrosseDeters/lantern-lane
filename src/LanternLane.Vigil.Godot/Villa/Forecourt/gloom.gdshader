shader_type sky;

// no moon and no stars: the whole sky glows through the fog, brightest low over the end of the street
uniform vec3 low : source_color;
uniform vec3 high : source_color;
uniform vec3 heart = vec3(0.0, 0.25, -1.0);
// lightning: the clouds light up from within
uniform float flash = 0.0;

float chance(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(chance(i), chance(i + vec2(1, 0)), f.x), mix(chance(i + vec2(0, 1)), chance(i + vec2(1, 1)), f.x), f.y);
}

void sky() {
	vec2 uv = vec2(atan(EYEDIR.x, -EYEDIR.z) * 3.0, EYEDIR.y * 7.0);
	float cloud = noise(uv) * 0.6 + noise(uv * 2.7) * 0.3 + noise(uv * 7.0) * 0.1;
	float near = pow(max(dot(EYEDIR, normalize(heart)), 0.0), 3.0);
	COLOR = mix(high, low, clamp(near * 1.1 + (cloud - 0.5) * 0.9, 0.0, 1.0)) + vec3(0.55, 0.62, 0.80) * flash * (0.25 + cloud * cloud);
}
