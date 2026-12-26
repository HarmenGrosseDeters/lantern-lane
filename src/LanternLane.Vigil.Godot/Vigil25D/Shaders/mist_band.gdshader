shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

// Slow-drifting Ori-style volumetric inter-plane fog / mist curtain.
// Placed physically between parallax depth planes (e.g. z = -22, -11, -4.6, -1.0)
// so yellow-green Vigil mist drifts organically between spires, fences, arches, and floor.

uniform vec3 mist_color : source_color = vec3(0.68, 0.74, 0.50); // Vigil #AEB880 luminous fog
uniform vec3 shadow_tint : source_color = vec3(0.16, 0.13, 0.22); // Deep violet mist underbelly
uniform float opacity : hint_range(0.0, 1.0) = 0.34;
uniform float drift_speed = 0.045;
uniform float noise_scale = 3.2;
uniform float bottom_fade = 0.25;
uniform float top_fade = 0.45;
uniform vec3 lantern_pos = vec3(0.0, 2.0, 0.0);
uniform float lantern_energy = 1.0;
uniform float lantern_radius = 10.0;

varying vec3 v_world;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float amp = 0.52;
	for (int i = 0; i < 4; i++) {
		v += amp * vnoise(p);
		p = p * 2.07 + vec2(13.1, 7.7);
		amp *= 0.5;
	}
	return v;
}

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// UV.y = 0 at top -> 1 at bottom
	float v_env = smoothstep(0.0, max(0.05, top_fade), UV.y) * smoothstep(1.0, 1.0 - max(0.05, bottom_fade), UV.y);
	float h_env = smoothstep(0.0, 0.08, UV.x) * smoothstep(1.0, 0.92, UV.x);

	vec2 p1 = vec2(v_world.x * 0.14 * noise_scale + TIME * drift_speed, v_world.y * 0.24 * noise_scale);
	vec2 p2 = vec2(v_world.x * 0.28 * noise_scale - TIME * drift_speed * 0.65, v_world.y * 0.35 * noise_scale + 4.2);
	float wisp = fbm(p1) * 0.65 + fbm(p2) * 0.35;
	float cloud = smoothstep(0.24, 0.78, wisp);

	vec3 col = mix(shadow_tint, mist_color, smoothstep(0.25, 0.80, 1.0 - UV.y * 0.55 + cloud * 0.3));

	// Warm amber scattering when mist drifts near the Hunter's lantern!
	vec3 delta = v_world - lantern_pos;
	delta.z *= 0.45;
	float att = clamp(1.0 - length(delta) / max(0.5, lantern_radius), 0.0, 1.0);
	att = att * att;
	col = mix(col, vec3(1.0, 0.72, 0.32), att * 0.42 * lantern_energy);

	float a = cloud * v_env * h_env * opacity * COLOR.a;
	if (a < 0.004) {
		discard;
	}
	ALBEDO = col;
	ALPHA = a;
}
