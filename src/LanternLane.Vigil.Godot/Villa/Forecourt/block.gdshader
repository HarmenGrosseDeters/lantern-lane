shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// dressed stone or slate laid in courses, drawn in world space so that every face of every house gets it
uniform vec2 cell = vec2(0.62, 0.3);
uniform float roughness = 0.75;
uniform float mortar = 0.5;

varying vec3 world;
varying vec3 face;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	face = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float chance(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void fragment() {
	vec2 uv = abs(face.y) > 0.85 ? world.xz : vec2(abs(face.x) > abs(face.z) ? world.z : world.x, world.y);
	// hewn, not sawn: the joints wander a little
	uv += 0.022 * vec2(sin(uv.y * 9.0 + uv.x * 2.3), sin(uv.x * 7.0 + uv.y * 3.1));
	vec2 at = uv / cell;
	at.x += mod(floor(at.y), 2.0) * 0.5 + chance(vec2(floor(at.y), 3.0)) * 0.3;
	vec2 id = floor(at), f = fract(at);
	float edge = min(min(f.x, 1.0 - f.x) * cell.x, min(f.y, 1.0 - f.y) * cell.y);
	float stone = smoothstep(0.008, 0.026, edge);
	float lip = 1.0 - smoothstep(0.02, 0.07, (1.0 - f.y) * cell.y);
	float grain = 0.88 + 0.24 * chance(floor(uv * 14.0));
	ALBEDO = pow(COLOR.rgb, vec3(2.2)) * grain * (0.65 + 0.7 * chance(id)) * mix(mortar, 1.0, stone) * (1.0 + 0.7 * lip * stone);
	ROUGHNESS = roughness;
}
