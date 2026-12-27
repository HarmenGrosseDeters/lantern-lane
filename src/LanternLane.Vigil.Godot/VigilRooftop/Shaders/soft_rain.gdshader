shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

// Delicate tapered painterly drizzle streaks (soft faded tips — zero stiff opaque white sticks!)

uniform vec3 rain_color : source_color = vec3(0.84, 0.88, 0.78);
uniform float opacity : hint_range(0.0, 1.0) = 0.26;

void fragment() {
	float x = abs(UV.x * 2.0 - 1.0);
	float core = smoothstep(1.0, 0.0, x);
	float tip = smoothstep(0.0, 0.28, UV.y) * smoothstep(1.0, 0.65, UV.y);
	float a = core * core * tip * opacity;
	ALBEDO = rain_color;
	ALPHA = a;
}
