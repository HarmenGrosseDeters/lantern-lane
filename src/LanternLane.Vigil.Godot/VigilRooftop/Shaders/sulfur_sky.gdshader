shader_type sky;

// Painterly Layered Storm-Cloud Sulfur-Chartreuse Moonlit Sky matching concept_rooftop_witch.jpg!
// Darker moody olive-charcoal storm clouds frame the outer corners & zenith while parting around
// a radiant pale champagne-sulfur moonlit break directly behind the hovering Witch, with soft
// slanted cloud rays streaming down behind the distant Gothic spires.

uniform vec3 moon_dir = vec3(0.76, 0.24, -0.60);
uniform vec3 core_color : source_color = vec3(0.94, 0.95, 0.68);
uniform vec3 mid_glow_color : source_color = vec3(0.62, 0.67, 0.48);
uniform vec3 outer_sky_color : source_color = vec3(0.27, 0.31, 0.27);
uniform vec3 zenith_color : source_color = vec3(0.18, 0.21, 0.19);
uniform vec3 ground_mist_color : source_color = vec3(0.28, 0.31, 0.26);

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
	for (int i = 0; i < 5; i++) {
		v += noise2(p) * a;
		p = p * 2.03 + vec2(13.1, 7.7);
		a *= 0.48;
	}
	return v;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	vec3 mdir = normalize(moon_dir);

	// Domain-warped painterly storm cloud layers!
	vec2 uv = dir.xy / (abs(dir.z) + 0.58);
	vec2 drift = vec2(TIME * 0.007, -TIME * 0.003);
	vec2 warp = vec2(fbm(uv * 1.9 + drift), fbm(uv * 1.9 - drift + vec2(4.2, 1.7)));
	float cloud_mass = fbm(uv * 2.2 + warp * 0.72);
	float cloud_wisps = fbm(uv * 5.0 - warp * 0.45 + vec2(2.3, -1.1));

	// Radial champagne-sulfur moon break centered tightly right behind the Witch!
	float align = max(dot(dir, mdir), 0.0);
	float halo = pow(align, 5.4);
	float core = pow(align, 15.0);

	// Slanted subtle moonbeam rays radiating down-left from the glowing cloud opening!
	vec2 from_moon = uv - (mdir.xy / (abs(mdir.z) + 0.58));
	float ray_coord = from_moon.x * 0.92 + from_moon.y * 0.36;
	float ray_band = (0.5 + 0.5 * sin(ray_coord * 19.0 + fbm(vec2(ray_coord * 4.0, 1.3)) * 3.0))
	               * smoothstep(1.15, 0.05, length(from_moon))
	               * smoothstep(-0.18, 0.45, dir.y);

	// Darker stormy outer banks parting around the bright central sulfur opening
	float elev = clamp(dir.y, -1.0, 1.0);
	vec3 base_sky = mix(mid_glow_color * 0.72, outer_sky_color, smoothstep(-0.06, 0.32, elev));
	base_sky = mix(base_sky, zenith_color, smoothstep(0.24, 0.74, elev));

	// Cloud bank contrast: darker stormy edges framing a bright sulfur cloud break behind the Witch!
	float bank_shadow = smoothstep(0.28, 0.74, cloud_mass) * (1.0 - halo * 0.85);
	vec3 col = mix(base_sky * 1.05, zenith_color * 0.70, bank_shadow * 0.72);
	col = mix(col, mid_glow_color * (0.94 + 0.24 * cloud_wisps), halo * 0.88);
	col = mix(col, core_color, clamp(core * 0.96 + halo * (1.0 - bank_shadow) * 0.62, 0.0, 1.0));
	col += core_color * ray_band * 0.16;

	// Seamless misty transition below horizon
	col = mix(col, ground_mist_color * (0.85 + 0.26 * cloud_mass), smoothstep(0.05, -0.28, elev));

	COLOR = col;
}
