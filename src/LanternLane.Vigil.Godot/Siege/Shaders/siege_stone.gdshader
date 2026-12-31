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
    // fine noise fades where it would be smaller than a pixel and flicker
    float footprint = length(fwidth(world_pos));
    g2 = mix(g2, 0.5, smoothstep(0.08, 0.20, footprint));

    vec3 base_col = COLOR.rgb;
    float rough = 0.86;
    float spec = 0.24;

    if (tag > 0.85) {
        // a broken face shows the rough core: rubble stones in darker mortar, with dark hollows
        float lump = noise3(world_pos * 1.7 + vec3(g1 * 0.8));
        float core = mix(0.80, 1.08, smoothstep(0.30, 0.70, lump)) * (0.78 + 0.44 * g2);
        base_col = COLOR.rgb * core;
        rough = 0.97;
        spec = 0.08;
    } else if (tag > 0.50) {
        // Dark volcanic basalt with crisp bronze mortar lines (fwidth-antialiased)
        float up = world_pos.y * 2.3;
        float along = (world_pos.x + world_pos.z) * 1.15 + floor(up) * 0.5;
        float wu = max(fwidth(up), 0.001), wa = max(fwidth((world_pos.x + world_pos.z) * 1.15), 0.001);
        float seam_h = smoothstep(0.03 - wu, 0.03 + wu, 0.5 - abs(fract(up) - 0.5));
        float seam_v = smoothstep(0.025 - wa, 0.025 + wa, 0.5 - abs(fract(along) - 0.5));
        float mortar_mask = (1.0 - seam_h * seam_v) * (1.0 - smoothstep(0.25, 0.60, max(wu, wa)));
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
            float up = world_pos.y * 1.95;
            float along = (world_pos.x + world_pos.z) * 0.85 + floor(up) * 0.5;
            float wu = max(fwidth(up), 0.001), wa = max(fwidth((world_pos.x + world_pos.z) * 0.85), 0.001);
            float seam_h = smoothstep(0.03 - wu, 0.03 + wu, 0.5 - abs(fract(up) - 0.5));
            float seam_v = smoothstep(0.02 - wa, 0.02 + wa, 0.5 - abs(fract(along) - 0.5));
            mortar = mix(0.68, 1.0, seam_h * seam_v);
            mortar = mix(mortar, 0.94, smoothstep(0.25, 0.60, max(wu, wa)));
        }
        base_col = COLOR.rgb * grain * mortar * 0.88;
        rough = 0.86;
        spec = 0.24;
    }

    ALBEDO = base_col;
    ROUGHNESS = rough;
    SPECULAR = spec;
}
