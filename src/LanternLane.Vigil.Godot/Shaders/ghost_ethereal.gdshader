shader_type canvas_item;

// Atmospheric Worldless/Ori-inspired spectral polygon shader for ghosts.
// UV.x encodes exact per-vertex EdgeDistance (0.0 on outer silhouette rim, 1.0 in deep core).
uniform float manifest_amount : hint_range(0.0, 1.0) = 0.0;
uniform float flash_white : hint_range(0.0, 1.0) = 0.0;
uniform float parry_telegraph : hint_range(0.0, 1.0) = 0.0;
uniform float stagger_glow : hint_range(0.0, 1.0) = 0.0;
uniform float teleport_blink : hint_range(0.0, 1.0) = 0.0;
varying vec2 world_pos;
varying float edge_dist;

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
    edge_dist = UV.x;
    // Ethereal shimmer ripples the outer silhouette gently; solidifies sharply when manifested!
    float rim_factor = 1.0 - edge_dist;
    float wobble = ((1.0 - manifest_amount) * 3.4 + teleport_blink * 7.5) * (0.35 + 0.65 * rim_factor);
    VERTEX.x += sin(TIME * 6.8 + VERTEX.y * 0.09) * wobble;
    VERTEX.y += cos(TIME * 5.6 + VERTEX.x * 0.09) * wobble * 0.65;
}

void fragment() {
    float rim = pow(clamp(1.0 - edge_dist, 0.0, 1.0), 1.8);
    float scan = 0.90 + 0.10 * sin(world_pos.y * 0.15 - TIME * 8.0);
    float ghost_alpha = mix(0.32 + rim * 0.45, 0.98, manifest_amount);

    vec3 col = COLOR.rgb * mix(scan, 1.0, manifest_amount);
    // Crisp luminous rim-light (cyan when ethereal, warm gold-tinted when manifested)
    vec3 rim_col = mix(vec3(0.55, 0.96, 1.0), vec3(1.0, 0.90, 0.62), manifest_amount);
    col += rim_col * rim * (0.42 + (1.0 - manifest_amount) * 0.25);

    // Parry flash telegraph burns the rim blazing white-gold!
    if (parry_telegraph > 0.01) {
        col = mix(col, vec3(1.0, 0.96, 0.62), parry_telegraph * (0.45 + 0.55 * rim));
    }
    if (stagger_glow > 0.01) {
        float pulse = 0.5 + 0.5 * sin(TIME * 14.0);
        col = mix(col, vec3(1.0, 0.84, 0.30), stagger_glow * (0.28 + 0.32 * pulse));
    }
    if (teleport_blink > 0.01) {
        col = mix(col, vec3(0.86, 0.62, 1.0), teleport_blink * 0.85);
    }
    if (flash_white > 0.01) {
        col = mix(col, vec3(1.0, 0.98, 0.92), flash_white);
    }

    COLOR = vec4(col, clamp(COLOR.a * ghost_alpha, 0.0, 1.0));
}
