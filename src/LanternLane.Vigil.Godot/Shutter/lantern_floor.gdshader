shader_type canvas_item;
// the floor where the lantern's light lies on it: the stone itself, lit, fading with the distance from the lantern
uniform sampler2D stone : source_color, repeat_enable, filter_linear_mipmap;
uniform vec2 eye;
uniform float reach = 500.0;
varying vec2 at;

void vertex() {
	at = VERTEX;
}

void fragment() {
	vec3 s = texture(stone, at / 300.0).rgb;
	float d = distance(at, eye) / reach;
	float fall = 1.0 / (1.0 + 2.2 * d * d);
	COLOR = vec4(s * COLOR.rgb * fall * 2.4, COLOR.a);
}
