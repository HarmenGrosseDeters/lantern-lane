shader_type canvas_item;
render_mode blend_add;

uniform vec2 origin_px = vec2(200.0, 500.0);
uniform float radius_px = 420.0;
uniform vec4 light_color : source_color = vec4(1.0, 0.86, 0.48, 0.42);
varying vec2 world_pos;

void vertex() {
    world_pos = VERTEX;
}

void fragment() {
    float d = clamp(length(world_pos - origin_px) / max(1.0, radius_px), 0.0, 1.0);
    float falloff = pow(1.0 - d, 2.0);
    COLOR = vec4(light_color.rgb, light_color.a * falloff);
}
