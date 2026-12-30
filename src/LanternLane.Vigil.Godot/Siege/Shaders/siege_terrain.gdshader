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
    float g1 = noise3(world_pos * 0.95);
    float g2 = noise3(world_pos * 3.4);
    float g3 = noise3(world_pos * 9.5);
    float slope = 1.0 - clamp(world_norm.y, 0.0, 1.0);
    // Subtle rock strata bands on steep valley walls & cliff faces
    float strata = sin(world_pos.y * 4.2 + g1 * 2.4) * 0.5 + 0.5;
    float rock_detail = mix(1.0, 0.84 + 0.28 * strata, smoothstep(0.16, 0.45, slope));
    float grain = (0.86 + 0.26 * (0.55 * g1 + 0.30 * g2 + 0.15 * g3)) * rock_detail;
    float wet = COLOR.a;
    vec3 base = COLOR.rgb * grain;
    // Slight darkening on wet river/moat bed and banks
    base = mix(base, base * vec3(0.68, 0.72, 0.76), wet * 0.72);
    ALBEDO = base;
    ROUGHNESS = mix(0.93, 0.30, wet);
    SPECULAR = mix(0.16, 0.58, wet);
}
