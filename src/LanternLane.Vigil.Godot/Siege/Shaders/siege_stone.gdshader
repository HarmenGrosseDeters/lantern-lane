shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

varying vec3 world_pos;
varying vec3 world_norm;

float hash3(vec3 p) {
    p = fract(p * 0.3183099 + 0.1);
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float noise3(vec3 x) {
    vec3 i = floor(x);
    vec3 f = fract(x);
    f = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(mix(hash3(i + vec3(0,0,0)), hash3(i + vec3(1,0,0)), f.x),
            mix(hash3(i + vec3(0,1,0)), hash3(i + vec3(1,1,0)), f.x), f.y),
        mix(mix(hash3(i + vec3(0,0,1)), hash3(i + vec3(1,0,1)), f.x),
            mix(hash3(i + vec3(0,1,1)), hash3(i + vec3(1,1,1)), f.x), f.y),
        f.z);
}

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_norm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    // COLOR.a encodes fresh break (1.0) vs weathered masonry (0.0)
    float fresh = COLOR.a;
    float g1 = noise3(world_pos * 2.1);
    float g2 = noise3(world_pos * 6.5);
    float grain = mix(0.84 + 0.28 * g1, 0.90 + 0.24 * g2, fresh);

    // Subtle ashlar stone course lines on old outer faces only
    float mortar = 1.0;
    if (fresh < 0.5 && abs(world_norm.y) < 0.7) {
        float row = fract(world_pos.y * 1.95);
        float course_shift = floor(world_pos.y * 1.95) * 0.5;
        float col = fract(world_pos.x * 0.85 + world_pos.z * 0.85 + course_shift);
        float seam_h = smoothstep(0.0, 0.06, row) * smoothstep(1.0, 0.94, row);
        float seam_v = smoothstep(0.0, 0.04, col) * smoothstep(1.0, 0.96, col);
        mortar = mix(0.70, 1.0, seam_h * seam_v);
    }

    ALBEDO = COLOR.rgb * grain * mortar * mix(0.88, 0.82, fresh);
    ROUGHNESS = mix(0.86, 0.96, fresh);
    SPECULAR = mix(0.24, 0.12, fresh);
}
