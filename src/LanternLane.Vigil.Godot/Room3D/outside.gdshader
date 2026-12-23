shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;

// glowing fog behind an opening, with roofs and spires as paler shapes in it. COLOR.r: brightness, set by the mesh
uniform vec4 low : source_color;
uniform vec4 high : source_color;
uniform float strength = 1.0;
varying vec3 world;

float hash(float p) {
	return fract(sin(p * 127.1) * 43758.5453);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// seen through the opening the town moves against the frame: a plane some way behind it
	vec3 dir = normalize(world - CAMERA_POSITION_WORLD);
	vec3 far = world + dir * 9.0;
	float along = far.x + far.z, town = 0.0;
	for (int k = 0; k < 2; k++) {
		float wide = k == 0 ? 1.9 : 1.1, cell = floor(along / wide + float(k) * 0.5), x = fract(along / wide + float(k) * 0.5) - 0.5;
		float tall = (k == 0 ? 2.6 : 1.4) + 2.4 * hash(cell + 7.0 * float(k)), spire = tall + 1.6 - 9.0 * abs(x);
		float roof = max(min(tall, spire + 1.2), abs(x) < 0.30 ? spire : 0.0);
		town = max(town, (1.0 - smoothstep(-0.05, 0.05, far.y - roof)) * (k == 0 ? 0.40 : 0.58));
	}
	// near the ground the fog swallows everything
	town *= smoothstep(0.6, 3.2, world.y);
	vec3 fog = mix(low.rgb, high.rgb, smoothstep(0.0, 6.0, world.y));
	ALBEDO = fog * (1.0 - town) * strength * COLOR.r;
}
