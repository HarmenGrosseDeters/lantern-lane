shader_type canvas_item;

// Subtle world-space stone/parchment grain so flat-triangulated polygons read like
// atmospheric hand-cut woodblock art rather than sterile untextured geometry.
uniform float grain_strength = 0.085;
uniform float grain_scale = 0.045;
varying vec2 world_pos;

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(hash21(i + vec2(0.0, 0.0)), hash21(i + vec2(1.0, 0.0)), u.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), u.x),
        u.y
    );
}

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
    float n1 = value_noise(world_pos * grain_scale);
    float n2 = value_noise(world_pos * grain_scale * 2.7 + vec2(13.1, 7.4));
    float grain = (n1 * 0.65 + n2 * 0.35 - 0.5) * 2.0;
    vec3 col = COLOR.rgb * (1.0 + grain * grain_strength);
    COLOR = vec4(col, COLOR.a);
}
