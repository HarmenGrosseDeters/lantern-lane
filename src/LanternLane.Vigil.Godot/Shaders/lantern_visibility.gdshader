shader_type canvas_item;
render_mode blend_add;

// Soft radial warm lantern falloff applied directly to the geometry3Sharp Visibility2d polygon!
uniform vec2 origin_px = vec2(640.0, 360.0);
uniform float radius_px = 500.0;
uniform float flash_boost = 0.0;
uniform vec4 light_color : source_color = vec4(1.0, 0.84, 0.44, 0.38);
varying vec2 local_pos;

void vertex() {
    local_pos = VERTEX;
}

void fragment() {
    float d = clamp(length(local_pos - origin_px) / max(1.0, radius_px), 0.0, 1.0);
    float falloff = pow(1.0 - d, 1.85);
    float flicker = 0.95 + 0.05 * sin(TIME * 11.0 + d * 4.0);
    float alpha = (light_color.a + flash_boost * 0.45) * falloff * flicker;
    COLOR = vec4(light_color.rgb + vec3(flash_boost * 0.25), clamp(alpha, 0.0, 0.95));
}
