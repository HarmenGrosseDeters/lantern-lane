shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, shadows_disabled, fog_disabled;

// windows of two lights with a four-leaf over them, thrown on the floor: middle, half width, sill, spring
uniform vec4 windows[4];
uniform vec3 way;
uniform vec4 tint : source_color;
uniform float strength = 0.17;
varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// how far inside a pointed window, in metres
float pointed(vec2 p, float half_wide, float foot, float spring) {
	float side = half_wide - abs(p.x);
	if (p.y > spring) {
		side = 2.0 * half_wide - length(vec2(abs(p.x) + half_wide, p.y - spring));
	}
	return min(side, p.y - foot);
}

void fragment() {
	// the wall stands at x = 0
	float far = world.x / way.x;
	vec3 from = world - way * far;
	float soft = 0.03 + 0.022 * far;
	float light = 0.0;
	for (int i = 0; i < 4; i++) {
		vec4 w = windows[i];
		vec2 p = vec2(from.z - w.x, from.y);
		if (abs(p.x) > w.y + 0.5) {
			continue;
		}
		float q = w.y * 0.5, bar = 0.055;
		float glass = pointed(vec2(abs(p.x) - q, p.y), q - bar, w.z + bar, w.w - 0.12);
		vec2 leaf = abs(p - vec2(0.0, w.w + w.y * 0.95));
		float r = w.y * 0.2;
		glass = max(glass, r - min(length(leaf - vec2(r * 0.9, 0.0)), length(leaf - vec2(0.0, r * 0.9))));
		light += smoothstep(-soft, soft, glass);
	}
	// weaker towards the top of the window, which lies farthest from the wall
	light *= exp(-max(0.0, far - 3.5) * 0.30) * smoothstep(12.0, 8.0, world.x);
	ALBEDO = tint.rgb * light * strength;
}
