shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, fog_disabled, specular_disabled, shadows_disabled;

// a falling drop as a fine streak: faint against the night, bright where the lantern reaches it
uniform vec3 way = vec3(0.10, -1.0, 0.04);
uniform vec4 night : source_color = vec4(0.62, 0.66, 0.50, 1.0);
uniform float faint = 0.10;

void vertex() {
	vec3 along = normalize(way), at = MODEL_MATRIX[3].xyz;
	vec3 side = normalize(cross(along, INV_VIEW_MATRIX[3].xyz - at));
	vec3 world = at + side * VERTEX.x + along * VERTEX.y;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
	NORMAL = vec3(0.0, 1.0, 0.0);
}

void fragment() {
	// a far drop is thinner than a pixel: with MSAA UV.x goes past its ends, and less than nothing would take light away
	float a = max(0.0, 1.0 - abs(UV.x * 2.0 - 1.0)) * smoothstep(0.0, 0.5, UV.y) * smoothstep(1.0, 0.8, UV.y);
	ALBEDO = vec3(0.85, 0.90, 0.95);
	EMISSION = night.rgb * faint;
	ALPHA = a * 0.55;
}

void light() {
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * 0.32;
}
