shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 figures[4];
uniform bool cutaway = false;
uniform float gloss = 0.35;
varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	if (cutaway && world.y > 0.55) {
		// stone between the camera and a figure becomes a fine grid that lets the figure through
		for (int i = 0; i < 4; i++) {
			vec3 f = (VIEW_MATRIX * vec4(figures[i], 1.0)).xyz;
			if (figures[i].y > -50.0 && VERTEX.z > f.z + 0.7) {
				vec2 at = VERTEX.xy * (f.z / VERTEX.z);
				float open = 1.0 - smoothstep(0.55, 1.35, distance(at, f.xy));
				ivec2 q = ivec2(FRAGCOORD.xy) & ivec2(3);
				int order = ((q.x ^ q.y) & 1) * 8 + (q.y & 1) * 4 + (((q.x ^ q.y) >> 1) & 1) * 2 + ((q.y >> 1) & 1);
				if (open * 0.94 > (float(order) + 0.5) / 16.0) {
					discard;
				}
			}
		}
	}
	ALBEDO = pow(COLOR.rgb, vec3(2.2));
	ROUGHNESS = 1.0 - gloss;
	SPECULAR = 0.35;
}
