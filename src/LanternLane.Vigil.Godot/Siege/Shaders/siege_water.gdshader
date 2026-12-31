shader_type spatial;
render_mode blend_mix, cull_disabled, diffuse_burley, specular_schlick_ggx;

varying vec3 world_pos;

float hash2(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123);
}

float noise2(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(hash2(i), hash2(i + vec2(1.0, 0.0)), f.x),
        mix(hash2(i + vec2(0.0, 1.0)), hash2(i + vec2(1.0, 1.0)), f.x),
        f.y);
}

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float wave = sin(world_pos.x * 1.4 + TIME * 2.2) * cos(world_pos.z * 1.2 - TIME * 1.7) * 0.025;
    VERTEX.y += wave * clamp(COLOR.r * 2.0, 0.0, 1.0);
}

void fragment() {
    float depth_norm = COLOR.r;
    float speed_norm = COLOR.g;

    vec2 uv1 = world_pos.xz * 0.9 + vec2(TIME * 0.35, -TIME * 0.22);
    vec2 uv2 = world_pos.xz * 1.8 + vec2(-TIME * 0.28, TIME * 0.41);
    float r1 = noise2(uv1);
    float r2 = noise2(uv2);
    float ripple = r1 * 0.6 + r2 * 0.4;

    // Shallow grey-green -> deep slate blue
    vec3 shallow = vec3(0.15, 0.33, 0.34);
    vec3 deep = vec3(0.04, 0.12, 0.19);
    vec3 col = mix(shallow, deep, smoothstep(0.0, 0.85, depth_norm));

    // Lacy foam streaks on fast flow (dam breach surge & moat filling) and thin edges
    float foam_flow = smoothstep(0.32, 0.92, speed_norm) * smoothstep(0.38, 0.78, ripple);
    float foam_edge = (1.0 - smoothstep(0.02, 0.12, depth_norm)) * smoothstep(0.42, 0.80, ripple);
    float foam = clamp(foam_flow * 0.65 + foam_edge * 0.35, 0.0, 0.68);

    ALBEDO = mix(col, vec3(0.66, 0.70, 0.70), foam);
    ALPHA = clamp(mix(0.68, 0.90, depth_norm) + foam * 0.15, 0.52, 0.94);
    ROUGHNESS = mix(0.14, 0.55, foam);
    SPECULAR = 0.55;
    vec3 wn = normalize(vec3((r1 - 0.5) * 0.18, 1.0, (r2 - 0.5) * 0.18));
    NORMAL = normalize((VIEW_MATRIX * vec4(wn, 0.0)).xyz);
}
