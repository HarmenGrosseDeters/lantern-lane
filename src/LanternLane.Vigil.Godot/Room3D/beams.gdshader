shader_type fog;

uniform sampler2D panes : source_color, filter_linear, repeat_disable;
// left edge, width, foot and height of the picture on the wall
uniform vec4 place;
uniform float plane;
uniform vec3 moon;
uniform float strength = 20.0;

void fog() {
	vec3 p = WORLD_POSITION;
	float way = (p.z - plane) / moon.z;
	vec3 source = p - moon * way;
	vec2 at = vec2((source.x - place.x) / place.y, (source.y - place.z) / place.w);
	vec3 light = vec3(0.0);
	if (way > 0.0 && at.x > 0.0 && at.x < 1.0 && at.y > 0.0 && at.y < 1.0) {
		light = texture(panes, at).rgb;
	}
	// a place without any haze would not glow at all
	DENSITY = length(light) > 0.01 ? 0.02 : 0.0;
	EMISSION = light * strength;
}
