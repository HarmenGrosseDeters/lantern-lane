shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, shadows_disabled, fog_disabled;

// thin drifting haze on flat sheets, for both renderers
uniform vec4 tint : source_color = vec4(0.34, 0.46, 0.66, 0.30);
varying vec3 world;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = world.xz + vec2(world.y * 1.7, 0.0) + vec2(TIME * 0.10, TIME * 0.04);
	float n = 0.6 * noise(p * 0.7) + 0.4 * noise(p * 1.9 - TIME * 0.05);
	vec2 e = min(UV, 1.0 - UV);
	ALBEDO = tint.rgb;
	ALPHA = tint.a * smoothstep(0.30, 0.85, n) * smoothstep(0.0, 0.25, e.x) * smoothstep(0.0, 0.25, e.y);
}
