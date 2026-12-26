shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Multi-streak volumetric Ori-style Gothic god-ray shafts (for SoftVisibility2d directional window/canopy shafts).
// UV.x = 0..1 across beam width (soft lateral bell + delicate mullion sub-streaks), UV.y = 0 at window -> 1 into room.

uniform vec3 beam_color : source_color = vec3(0.78, 0.85, 0.56); // Luminous #C7D98F yellow-green moonlight
uniform float intensity = 0.42;
uniform float dust_speed = 0.22;

void fragment() {
	float across = sin(clamp(UV.x, 0.0, 1.0) * 3.14159265);
	across = across * across;

	// Delicate lancet-mullion light streaks inside each sunbeam so beams look volumetric, never flat quads!
	float streaks = 0.62 + 0.38 * pow(0.5 + 0.5 * sin(UV.x * 15.7 + sin(UV.y * 2.0 + TIME * 0.3) * 0.35), 1.6);
	float along = smoothstep(0.0, 0.14, UV.y) * (1.0 - smoothstep(0.28, 1.0, UV.y));

	// Gentle drifting dust shimmer along the beam
	float wisp = 0.80 + 0.20 * sin(UV.x * 11.0 + UV.y * 6.0 - TIME * dust_speed * 3.0)
	                  * cos(UV.x * 6.0 - UV.y * 8.0 + TIME * dust_speed * 2.1);

	float a = across * streaks * along * wisp * intensity * COLOR.a;
	ALBEDO = beam_color * COLOR.rgb * a;
	ALPHA = a;
}
