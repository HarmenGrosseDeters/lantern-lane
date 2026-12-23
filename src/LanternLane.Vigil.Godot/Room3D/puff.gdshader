shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, fog_disabled, specular_disabled;

// a puff of stone dust, or with glow a wisp of a ghost: turned to the camera, lit by the lantern, torn into swathes while it ages.
// INSTANCE_CUSTOM: age 0..1, seed, glow, height of the floor below it
varying vec4 state;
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
	state = INSTANCE_CUSTOM;
	float a = state.y * 6.283 + state.x * (state.y - 0.5) * 1.6;
	mat2 turn = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a)));
	vec2 at = turn * VERTEX.xy * length(MODEL_MATRIX[0].xyz);
	world = MODEL_MATRIX[3].xyz + INV_VIEW_MATRIX[0].xyz * at.x + INV_VIEW_MATRIX[1].xyz * at.y;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
	NORMAL = vec3(0.0, 1.0, 0.0);
}

void fragment() {
	vec2 c = UV * 2.0 - 1.0, p = UV * 2.6 + state.y * 37.0;
	float n = 0.62 * noise(p + state.x * 0.7) + 0.38 * noise(p * 2.7 - state.x);
	float body = (1.0 - dot(c, c)) * (0.45 + 0.95 * n);
	float torn = smoothstep(0.10 + 0.40 * state.x, 0.62 + 0.40 * state.x, body);
	// no straight edge where the sheet goes into the floor
	float foot = smoothstep(0.0, 0.22, world.y - state.w);
	ALBEDO = COLOR.rgb;
	EMISSION = COLOR.rgb * state.z;
	ALPHA = COLOR.a * torn * foot * smoothstep(0.0, 0.06, state.x) * (1.0 - state.x);
}

// dust has no side that is turned away from the light
void light() {
	// right at the flame it would only be a white spot
	DIFFUSE_LIGHT += min(LIGHT_COLOR * ATTENUATION * 0.32, vec3(0.9));
}
