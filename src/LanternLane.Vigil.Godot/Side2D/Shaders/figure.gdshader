// A whole figure at once: a rim of light on the side of the night sky, a warm one towards the nearest flame, a flash when it is hit,
// and light that eats it up when it falls.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear;
uniform vec3 cold : source_color = vec3(0.62, 0.86, 0.55);
uniform vec3 warm : source_color = vec3(1.0, 0.62, 0.22);
uniform vec2 warm_from = vec2(1.0, 0.0);
uniform float warm_much = 0.0;
uniform float flash = 0.0;
uniform vec3 flash_colour : source_color = vec3(1.0, 0.95, 0.8);
uniform float glow = 0.0;
uniform float gone = 0.0;
uniform float width = 2.2;
// 1: a body, less: smoke
uniform float solid = 1.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float body(vec2 uv) { return textureLod(screen_texture, uv, 0.0).a; }

void fragment() {
	vec4 c = textureLod(screen_texture, SCREEN_UV, 0.0);
	if (c.a > 0.0001) c.rgb /= c.a;
	vec2 px = SCREEN_PIXEL_SIZE * width * (1.0 / SCREEN_PIXEL_SIZE.y) / 720.0;
	float up = c.a * (1.0 - body(SCREEN_UV + vec2(-0.35, -1.0) * px));
	float side = c.a * (1.0 - body(SCREEN_UV + normalize(warm_from + vec2(0.0001)) * px * 1.4));
	c.rgb += cold * up * 0.55 + warm * side * warm_much * 1.3;
	c.rgb += warm * glow * 0.35;
	c.rgb = mix(c.rgb, flash_colour, clamp(flash, 0.0, 1.0) * 0.8);
	if (gone > 0.0) {
		float n = noise(SCREEN_UV / SCREEN_PIXEL_SIZE.y / 14.0 * SCREEN_PIXEL_SIZE.y * 720.0 * vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0));
		float edge = n - gone * 1.15;
		c.rgb = mix(vec3(0.75, 1.0, 0.6) * 1.6, c.rgb, smoothstep(0.0, 0.16, edge));
		c.a *= step(0.0, edge);
	}
	if (solid < 1.0) {
		float s = noise(SCREEN_UV / SCREEN_PIXEL_SIZE.y / 720.0 * 34.0 * vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0) * 1.6 + vec2(0.0, TIME * 1.1));
		c.a *= mix(0.35 + 0.65 * s, 1.0, solid);
	}
	COLOR = c;
}
