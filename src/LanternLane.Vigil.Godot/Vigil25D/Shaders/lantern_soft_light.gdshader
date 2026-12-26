shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never;

// Soft radial / penumbra glow for the Hunter's warm amber shuttered lantern, Ember Rally sparks,
// and SoftVisibility2d light penumbra wedges (COLOR.a = 0..1 smoothstep penumbra falloff).

uniform vec3 glow_color : source_color = vec3(1.0, 0.68, 0.28);
uniform float intensity = 0.55;

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float falloff = clamp(1.0 - r, 0.0, 1.0);
	falloff = falloff * falloff * (3.0 - 2.0 * falloff);
	float core = exp(-r * r * 5.5) * 0.55;
	float a = (falloff * 0.65 + core) * intensity * COLOR.a;
	ALBEDO = glow_color * COLOR.rgb * a;
	ALPHA = a;
}
