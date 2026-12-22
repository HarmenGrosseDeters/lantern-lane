shader_type canvas_item;

// Atmospheric chapel mist + combat vignette (golden parry flash / cyan near-miss / crimson hurt).
uniform float parry_flash = 0.0;
uniform float nearmiss_echo = 0.0;
uniform float hurt_flash = 0.0;

void fragment() {
    vec2 centered = UV - vec2(0.5);
    float r = length(centered) * 1.45;
    float vig = smoothstep(0.45, 1.12, r);

    vec3 col = vec3(0.02, 0.03, 0.06);
    float alpha = vig * 0.52;

    if (parry_flash > 0.001) {
        col = mix(col, vec3(1.0, 0.88, 0.45), parry_flash * 0.75);
        alpha = max(alpha, parry_flash * (0.28 + vig * 0.35));
    }
    if (nearmiss_echo > 0.001) {
        col = mix(col, vec3(0.35, 0.88, 0.98), nearmiss_echo * 0.65);
        alpha = max(alpha, nearmiss_echo * (0.20 + vig * 0.30));
    }
    if (hurt_flash > 0.001) {
        col = mix(col, vec3(0.92, 0.18, 0.22), hurt_flash * 0.80);
        alpha = max(alpha, hurt_flash * (0.26 + vig * 0.42));
    }
    COLOR = vec4(col, clamp(alpha, 0.0, 0.85));
}
