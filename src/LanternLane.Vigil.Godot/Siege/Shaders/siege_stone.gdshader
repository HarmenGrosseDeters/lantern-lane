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
    // fine noise fades where it would be smaller than a pixel and flicker
    float footprint = length(fwidth(world_pos));
    g2 = mix(g2, 0.5, smoothstep(0.08, 0.20, footprint));

    // Subtle ashlar stone course lines on old outer faces only
    float mortar = 1.0;
    if (fresh < 0.5 && abs(world_norm.y) < 0.7) {
        float up = world_pos.y * 1.95;
        float along = (world_pos.x + world_pos.z) * 0.85 + floor(up) * 0.5;
        // seams never thinner than a pixel; far away they fade to their mean darkness
        float wu = max(fwidth(up), 0.001), wa = max(fwidth((world_pos.x + world_pos.z) * 0.85), 0.001);
        float seam_h = smoothstep(0.03 - wu, 0.03 + wu, 0.5 - abs(fract(up) - 0.5));
        float seam_v = smoothstep(0.02 - wa, 0.02 + wa, 0.5 - abs(fract(along) - 0.5));
        mortar = mix(0.68, 1.0, seam_h * seam_v);
        mortar = mix(mortar, 0.94, smoothstep(0.25, 0.60, max(wu, wa)));
    }

    // a broken face shows the rough core: rubble stones in darker mortar, with dark hollows
    float lump = noise3(world_pos * 1.7 + vec3(g1 * 0.8));
    float core = mix(0.80, 1.08, smoothstep(0.30, 0.70, lump)) * (0.78 + 0.44 * g2);
    float grain = mix(0.84 + 0.28 * g1, core, fresh);

    ALBEDO = COLOR.rgb * grain * mortar * mix(0.88, 1.0, fresh);
    ROUGHNESS = mix(0.86, 0.97, fresh);
    SPECULAR = mix(0.24, 0.08, fresh);
}
