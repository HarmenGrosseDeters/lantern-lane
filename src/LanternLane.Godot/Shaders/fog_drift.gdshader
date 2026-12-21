shader_type canvas_item;

uniform vec4 fog_color : source_color = vec4(0.14, 0.25, 0.36, 0.28);
uniform float speed = 0.035;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(hash(i + vec2(0.0, 0.0)), hash(i + vec2(1.0, 0.0)), u.x),
        mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x),
        u.y
    );
}

void fragment() {
    float n1 = noise(vec2(UV.x * 4.5 + TIME * speed, UV.y * 2.2));
    float n2 = noise(vec2(UV.x * 8.0 - TIME * speed * 1.4, UV.y * 3.5 + 4.1));
    float band = smoothstep(0.25, 0.92, UV.y) * (1.0 - smoothstep(0.95, 1.0, UV.y));
    float mist = (n1 * 0.6 + n2 * 0.4) * band;
    COLOR = vec4(fog_color.rgb, fog_color.a * mist);
}
