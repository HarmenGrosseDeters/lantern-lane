shader_type canvas_item;

// Spectral shimmer shader for ethereal vs manifested ghosts.
uniform float manifest_amount : hint_range(0.0, 1.0) = 0.0;
uniform float flash_white : hint_range(0.0, 1.0) = 0.0;
varying vec2 world_pos;

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
    float wobble = (1.0 - manifest_amount) * 2.8;
    VERTEX.x += sin(TIME * 6.0 + VERTEX.y * 0.08) * wobble;
    VERTEX.y += cos(TIME * 5.2 + VERTEX.x * 0.08) * wobble * 0.6;
}

void fragment() {
    float scan = 0.92 + 0.08 * sin(world_pos.y * 0.16 - TIME * 7.5);
    float alpha_scale = mix(0.42, 0.98, manifest_amount);
    vec3 col = mix(COLOR.rgb * scan, vec3(1.0, 0.96, 0.85), flash_white);
    COLOR = vec4(col, COLOR.a * alpha_scale);
}
