shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// wet cobbles: dark stone under a film of water that gives back the sky at a flat angle
uniform vec3 sky : source_color;
uniform float sheen = 0.9;

varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

float chance(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(chance(i), chance(i + vec2(1, 0)), f.x), mix(chance(i + vec2(0, 1)), chance(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	float pool = smoothstep(0.45, 0.62, noise(world.xz * 0.9) * 0.7 + noise(world.xz * 2.7) * 0.3);
	ALBEDO = pow(COLOR.rgb, vec3(2.2)) * mix(1.0, 0.65, pool);
	ROUGHNESS = mix(0.45, 0.18, pool);
	SPECULAR = 0.45;
	float flat_angle = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 4.0);
	EMISSION = sky * flat_angle * sheen * mix(0.25, 1.0, pool);
}
