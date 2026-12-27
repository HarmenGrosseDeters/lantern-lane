shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

// Soft feathered slanted moonbeam god-ray shafts streaming down behind the Gothic spires!

uniform vec3 shaft_color : source_color = vec3(0.86, 0.90, 0.62);
uniform float intensity : hint_range(0.0, 1.0) = 0.14;
uniform float phase_offset = 0.0;

void fragment() {
	// Soft horizontal bell-curve & vertical top/bottom taper — zero quad edges!
	float across = sin(clamp(UV.x, 0.0, 1.0) * 3.14159265);
	across = pow(max(across, 0.0), 2.2);
	float top_fade = smoothstep(0.0, 0.24, UV.y);
	float bot_fade = smoothstep(1.0, 0.18, UV.y);
	float shimmer = 0.84 + 0.16 * sin(UV.x * 11.0 + TIME * 0.25 + phase_offset);

	// Softly fade out at extreme grazing camera angles so 3/4 and 2.5D Side View both stay seamless!
	float view_fade = smoothstep(0.06, 0.42, abs(dot(NORMAL, VIEW)));

	float a = across * top_fade * bot_fade * shimmer * view_fade * intensity;
	ALBEDO = shaft_color * a;
	ALPHA = clamp(a, 0.0, 1.0);
}
