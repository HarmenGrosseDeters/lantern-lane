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
    // COLOR.a encodes 4 material regimes:
    //   0.00 -> weathered old ashlar masonry
    //   0.35 -> timber-braced repair buttress (vertical planks + iron strap bands)
    //   0.65 -> dark volcanic basalt repair buttress (bronze mortar seams)
    //   1.00 -> pale rough freshly broken interior stone
    float tag = COLOR.a;
    float g1 = noise3(world_pos * 2.1);
    float g2 = noise3(world_pos * 6.5);

    vec3 base_col = COLOR.rgb;
    float rough = 0.86;
    float spec = 0.24;

    if (tag > 0.85) {
        float grain = 0.90 + 0.24 * g2;
        base_col = COLOR.rgb * grain * 0.82;
        rough = 0.96;
        spec = 0.12;
    } else if (tag > 0.50) {
        // Dark volcanic basalt with crisp bronze mortar lines
        float row = fract(world_pos.y * 2.3);
        float shift = floor(world_pos.y * 2.3) * 0.5;
        float col = fract(world_pos.x * 1.15 + world_pos.z * 1.15 + shift);
        float seam_h = smoothstep(0.0, 0.06, row) * smoothstep(1.0, 0.94, row);
        float seam_v = smoothstep(0.0, 0.05, col) * smoothstep(1.0, 0.95, col);
        float mortar_mask = 1.0 - seam_h * seam_v;
        vec3 basalt = COLOR.rgb * (0.85 + 0.28 * g2);
        vec3 bronze_mortar = vec3(0.46, 0.36, 0.20);
        base_col = mix(basalt, bronze_mortar, mortar_mask * 0.72);
        rough = mix(0.62, 0.88, mortar_mask);
        spec = mix(0.42, 0.18, mortar_mask);
    } else if (tag > 0.20) {
        // Timber-braced repair patch: vertical oak planks + horizontal iron strap bands
        float plank = fract((world_pos.x + world_pos.z) * 1.4);
        float p_seam = smoothstep(0.0, 0.05, plank) * smoothstep(1.0, 0.95, plank);
        float band = fract(world_pos.y * 0.65);
        float is_iron = (1.0 - smoothstep(0.04, 0.08, band)) + smoothstep(0.92, 0.96, band);
        is_iron = clamp(is_iron, 0.0, 1.0);
        vec3 oak = COLOR.rgb * (0.80 + 0.32 * g1) * mix(0.58, 1.0, p_seam);
        vec3 iron = vec3(0.14, 0.15, 0.18);
        base_col = mix(oak, iron, is_iron * 0.85);
        rough = mix(0.84, 0.48, is_iron);
        spec = mix(0.20, 0.55, is_iron);
    } else {
        float grain = 0.84 + 0.28 * g1;
        float mortar = 1.0;
        if (abs(world_norm.y) < 0.7) {
            float row = fract(world_pos.y * 1.95);
            float course_shift = floor(world_pos.y * 1.95) * 0.5;
            float col = fract(world_pos.x * 0.85 + world_pos.z * 0.85 + course_shift);
            float seam_h = smoothstep(0.0, 0.06, row) * smoothstep(1.0, 0.94, row);
            float seam_v = smoothstep(0.0, 0.04, col) * smoothstep(1.0, 0.96, col);
            mortar = mix(0.70, 1.0, seam_h * seam_v);
        }
        base_col = COLOR.rgb * grain * mortar * 0.88;
        rough = 0.86;
        spec = 0.24;
    }

    ALBEDO = base_col;
    ROUGHNESS = rough;
    SPECULAR = spec;
}
