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
// 1: the painting has a relief, and the lantern and the fire shine on the side that faces them
uniform float relief = 0.0;
uniform vec2 lamp_at = vec2(0.0);
uniform vec2 fire_at = vec2(0.0);
uniform float lamp_much = 1.0;
uniform float near = 1.6;
// light that comes from other lit things (BouncedLight.cs)
uniform sampler2D bounce : filter_linear, repeat_disable;
uniform sampler2D bounce_way : filter_linear, repeat_disable;
uniform vec4 bounce_field = vec4(-192.0, -88.0, 1664.0, 896.0);
uniform float bounced = 0.0;
uniform float bounce_much = 4.2;
uniform float steel = 0.0;
// a figure with depth says itself which way each spot faces (GuardSolid.cs): its picture of that, and where the picture lies
uniform sampler2D solid_ways : filter_linear, repeat_disable;
uniform vec4 solid_field = vec4(0.0, 0.0, 1.0, 1.0);
uniform float solid_has = 0.0;
varying vec2 at;

void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy; }

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float body(vec2 uv) { return textureLod(screen_texture, uv, 0.0).a; }

float bright(vec2 uv) { vec4 c = textureLod(screen_texture, uv, 0.0); return dot(c.rgb, vec3(0.33)) + 0.25 * (1.0 - c.a); }
// Which way a spot faces: outwards near the edge of the figure, and as the brush strokes say. It is read from the finished figure, so it is right for
// every pose, for cloth, and when the figure is mirrored.
vec3 facing(vec2 uv, vec2 pixel) {
	vec2 px = pixel / pixel.y / 720.0 * near;
	vec2 n = vec2(0.0);
	for (int i = 0; i < 8; i++) {
		vec2 d = vec2(cos(float(i) * 0.7854), sin(float(i) * 0.7854));
		n += d * (1.0 - body(uv + d * px * 3.5)) * 0.35 + d * (1.0 - body(uv + d * px * 8.0)) * 0.30;
	}
	vec2 a = px * 0.9, b = px * 2.4;
	float high = 0.85;
	if (solid_has > 0.0) {
		vec2 there = (at - solid_field.xy) / solid_field.zw;
		vec4 w = textureLod(solid_ways, there, 0.0);
		if (w.a > 0.5) {
			vec3 m = w.rgb / w.a * 2.0 - 1.0;
			// a mirrored figure faces the other way. The roundness of the body replaces the guess from the outline
			n = n * 0.25 + vec2(m.x * sign(solid_field.z), -m.y) * 1.25;
			high = max(m.z, 0.25);
		}
	}
	n -= 1.5 * vec2(bright(uv + vec2(a.x, 0.0)) - bright(uv - vec2(a.x, 0.0)), bright(uv + vec2(0.0, a.y)) - bright(uv - vec2(0.0, a.y)));
	n -= 1.8 * vec2(bright(uv + vec2(b.x, 0.0)) - bright(uv - vec2(b.x, 0.0)), bright(uv + vec2(0.0, b.y)) - bright(uv - vec2(0.0, b.y)));
	return normalize(vec3(n, high));
}
// steel throws a light back hard where it faces halfway between the light and the viewer
float gleam(vec3 n, vec2 way_there, float high, float metres) {
	vec3 way = vec3(way_there / (104.0 * near), high);
	float far = length(way);
	return pow(max(dot(n, normalize(way / far + vec3(0.0, 0.0, 1.0))), 0.0), 18.0) * clamp(1.0 - far / metres, 0.0, 1.0);
}
float falls(vec3 n, vec2 way_there, float high, float metres) {
	vec3 way = vec3(way_there / (104.0 * near), high);
	float far = length(way);
	return max(dot(n, way / far), 0.0) * pow(clamp(1.0 - far / metres, 0.0, 1.0), 1.5);
}
float glint(vec3 n, vec2 way_there, float high, float metres) {
	vec3 way = vec3(way_there / (104.0 * near), high);
	float far = length(way);
	vec3 h = normalize(way / max(far, 1e-4) + vec3(0.0, 0.0, 1.0));
	return pow(max(dot(n, h), 0.0), 22.0) * pow(clamp(1.0 - far / metres, 0.0, 1.0), 1.3);
}

void fragment() {
	vec4 c = textureLod(screen_texture, SCREEN_UV, 0.0);
	if (c.a > 0.0001) c.rgb /= c.a;
	vec2 px = SCREEN_PIXEL_SIZE * width * (1.0 / SCREEN_PIXEL_SIZE.y) / 720.0;
	float up = c.a * (1.0 - body(SCREEN_UV + vec2(-0.35, -1.0) * px));
	float side = c.a * (1.0 - body(SCREEN_UV + normalize(warm_from + vec2(0.0001)) * px * 1.4));
	c.rgb += cold * up * 0.55 + warm * side * warm_much * 1.3;
	c.rgb += warm * glow * 0.35;
	if (relief > 0.0 && c.a > 0.01) {
		vec3 n = facing(SCREEN_UV, SCREEN_PIXEL_SIZE);
		float l = falls(n, lamp_at - at, 0.40, 3.6) * lamp_much, f = falls(n, fire_at - at, 0.30, 5.0);
		vec3 lit = c.rgb * (0.70 - 0.12 * n.y) + c.rgb * (vec3(1.0, 0.70, 0.40) * l * 1.25 + vec3(1.0, 0.45, 0.20) * f * 1.1);
		if (solid_has > 0.0) {
			// a round body in armour: darker where it turns away from both lights, and bright spots that wander over it as it moves
			float paint = dot(c.rgb, vec3(0.33));
			lit *= 0.64 + 0.56 * clamp((l + f) * 1.5, 0.0, 1.0);
			lit += (vec3(1.0, 0.80, 0.52) * gleam(n, lamp_at - at, 0.9, 4.2) * lamp_much + vec3(1.0, 0.55, 0.28) * gleam(n, fire_at - at, 0.8, 5.5)
				+ vec3(0.40, 0.46, 0.75) * pow(max(dot(n, normalize(vec3(-0.55, -0.65, 0.5))), 0.0), 10.0) * 0.45) * (0.15 + 1.3 * paint * paint);
		}
		if (steel > 0.0) {
			float lum = dot(c.rgb, vec3(0.33));
			float sat = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
			float mask = steel * smoothstep(0.16, 0.52, lum) * (1.0 - smoothstep(0.14, 0.42, sat));
			float sl = glint(n, lamp_at - at, 0.52, 4.2) * lamp_much;
			float sf = glint(n, fire_at - at, 0.42, 5.8);
			lit += mask * (vec3(1.0, 0.84, 0.62) * sl * 0.75 + vec3(1.0, 0.62, 0.34) * sf * 0.55);
		}
		if (bounced > 0.0) {
			vec2 there = (at - bounce_field.xy) / bounce_field.zw;
			vec2 side = textureLod(bounce_way, there, 0.0).xy;
			vec3 around = textureLod(bounce, there, 0.0).rgb * max(0.55 + 1.5 * dot(n.xy, side), 0.05) * bounced;
			// the painting without the dim light of the room, more or less
			vec3 own = min(c.rgb * 1.7, vec3(1.0));
			lit = pow(pow(max(lit, vec3(0.0)), vec3(2.2)) + pow(own, vec3(2.2)) * around * bounce_much, vec3(1.0 / 2.2));
		}
		c.rgb = mix(c.rgb, lit, relief);
	}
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
