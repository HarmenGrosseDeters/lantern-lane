shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Volumetric Ori-style Gothic god-ray shafts (for SoftVisibility2d directional window/canopy shafts).
// UV.x = 0..1 across beam width (soft lateral edge falloff), UV.y = 0 at window -> 1 down into room.

uniform vec3 beam_color : source_color = vec3(0.76, 0.82, 0.56); // #C6D092 eerie yellow-green
uniform float intensity = 0.34;
uniform float dust_speed = 0.22;

void fragment() {
	// Soft lateral bell curve + smooth fade downward from window into mist
	float across = sin(clamp(UV.x, 0.0, 1.0) * 3.14159265);
	across = across * across;
	float along = smoothstep(0.0, 0.12, UV.y) * (1.0 - smoothstep(0.35, 1.0, UV.y));

	// Subtle animated interior mist wisps & drifting dust shimmer
	float wisp = 0.78 + 0.22 * sin(UV.x * 9.0 + UV.y * 5.0 - TIME * dust_speed * 3.0)
	                  * cos(UV.x * 5.0 - UV.y * 7.0 + TIME * dust_speed * 2.1);

	float a = across * along * wisp * intensity * COLOR.a;
	ALBEDO = beam_color * COLOR.rgb * a;
	ALPHA = a;
}
