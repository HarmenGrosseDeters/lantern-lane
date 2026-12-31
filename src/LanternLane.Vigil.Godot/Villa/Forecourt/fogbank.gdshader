shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, shadows_disabled, fog_disabled;

// A bank of fog that stands behind the fence: it rolls sideways, thick and thin by turns, and hides its own straight edges.
// COLOR: its colour, and in a how thick it may get. Lightning comes over the colour of the air's fog.
uniform float flash = 0.0;
varying vec3 world;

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

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 p = world * vec3(0.30, 0.55, 0.30) + vec3(TIME * 0.09, -TIME * 0.02, 0.0);
	float thick = 0.55 * noise(p) + 0.30 * noise(p * 2.3 + 4.0) + 0.15 * noise(p * 5.1 + 9.0);
	vec3 c = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));
	ALBEDO = mix(c * (0.72 + 0.55 * thick), vec3(0.40, 0.46, 0.60), flash * 0.5);
	// right before the lens a sheet would show its edges
	ALPHA = clamp(COLOR.a * smoothstep(0.22, 0.78, thick) * 1.9, 0.0, 0.92) * smoothstep(2.5, 8.0, -VERTEX.z);
}
