shader_type sky;

// Procedural Luminous Sulfur-Chartreuse Victorian Moonlit Cloud Sky matching concept_rooftop_witch.jpg!
// Radiant pale chartreuse-yellow moon glow (#E2E7A4) behind the hovering Witch,
// softening radially into smoky olive-sage clouds (#656D5A -> #363C34) and deep plum lower mist.

uniform vec3 moon_dir = vec3(0.42, 0.34, -0.84);
uniform vec3 core_color : source_color = vec3(0.89, 0.91, 0.64);
uniform vec3 mid_glow_color : source_color = vec3(0.62, 0.68, 0.45);
uniform vec3 outer_sky_color : source_color = vec3(0.30, 0.34, 0.28);
uniform vec3 zenith_color : source_color = vec3(0.22, 0.26, 0.23);
uniform vec3 ground_mist_color : source_color = vec3(0.26, 0.28, 0.25);

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise2(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
		mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x),
		f.y);
}

float fbm(vec2 p) {
	float v = 0.0, a = 0.52;
	for (int i = 0; i < 4; i++) {
		v += noise2(p) * a;
		p = p * 2.04 + vec2(13.1, 7.7);
		a *= 0.48;
	}
	return v;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	vec3 mdir = normalize(moon_dir);

	// Soft painterly cloud dome coordinates
	vec2 uv = dir.xy / (abs(dir.z) + 0.55);
	float clouds = fbm(uv * 2.4 + vec2(TIME * 0.008, -TIME * 0.004));
	float wisps = fbm(uv * 5.2 - vec2(TIME * 0.012, 2.3));

	// Radial moonlit sulfur glow centered right behind the Witch's bridge gap
	float align = max(dot(dir, mdir), 0.0);
	float halo = pow(align, 2.6);
	float core = pow(align, 11.0);

	// Vertical sky gradient from smoky olive-sage zenith to luminous misty horizon
	float elev = clamp(dir.y, -1.0, 1.0);
	vec3 base_sky = mix(mid_glow_color * 0.85, outer_sky_color, smoothstep(-0.05, 0.48, elev));
	base_sky = mix(base_sky, zenith_color, smoothstep(0.40, 0.88, elev));

	// Blend painterly billowing cloud brightness
	vec3 col = base_sky * (0.82 + 0.34 * clouds);
	col = mix(col, mid_glow_color * (0.94 + 0.20 * wisps), halo * 0.78);
	col = mix(col, core_color, clamp(core * 0.85 + halo * clouds * 0.48, 0.0, 1.0));

	// Below horizon transitions seamlessly into glowing valley mist (never a hard line!)
	col = mix(col, ground_mist_color * (0.85 + 0.30 * clouds), smoothstep(0.04, -0.30, elev));

	COLOR = col;
}
