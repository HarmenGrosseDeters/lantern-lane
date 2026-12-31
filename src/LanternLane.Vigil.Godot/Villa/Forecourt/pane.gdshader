shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Old window glass in lead: small lozenges, each set a little askew, so that each gives back another piece of the sky. Behind a lit one a
// weak light stands somewhere low in the room; an unlit one lets the eye a little way into the dark.
uniform float lit = 0.0;
uniform vec3 sky : source_color = vec3(0.50, 0.58, 0.38);
varying vec3 world;
varying vec3 facing;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
}

void fragment() {
	// before the lens it dissolves, or a pane would hide the hunter from inside a house
	if (smoothstep(2.0, 3.0, -VERTEX.z) < fract(52.98 * fract(dot(floor(FRAGCOORD.xy), vec2(0.0671, 0.00584)))) + 0.001) {
		discard;
	}
	vec3 n = normalize(facing);
	vec3 along = normalize(cross(vec3(0.0, 1.0, 0.0), n) + vec3(0.0001, 0.0, 0.0));
	vec2 at = vec2(dot(world, along), world.y);
	// lozenges, taller than wide
	vec2 g = vec2(at.x / 0.17 + at.y / 0.25, at.x / 0.17 - at.y / 0.25), cell = floor(g), in_cell = abs(fract(g) - 0.5);
	float wide = max(fwidth(g.x), fwidth(g.y)), lead = smoothstep(0.5 - 0.055 - wide, 0.5 - 0.03, max(in_cell.x, in_cell.y)) * (1.0 - smoothstep(0.35, 0.9, wide));
	float own = hash(cell);
	vec3 askew = normalize(n + along * (own - 0.5) * 0.16 + vec3(0.0, 1.0, 0.0) * (hash(cell + 9.0) - 0.5) * 0.16);
	vec3 look = normalize(world - CAMERA_POSITION_WORLD), back = reflect(look, askew);
	float grazing = 0.05 + 0.95 * pow(1.0 - clamp(-dot(look, askew), 0.0, 1.0), 4.0);
	// what the glass gives back: the glow over the roofs, dark towards the ground
	float up = smoothstep(-0.05, 0.75, back.y);
	vec3 given = sky * (0.10 + 0.70 * up) * (0.55 + 0.9 * own);
	// a look into the room behind, one arm deep: a curtain at the side, the edge of the reveal
	vec2 behind = at + vec2(dot(look, along), look.y) / max(0.2, -dot(look, n)) * 0.45;
	float inside = noise(behind * vec2(5.0, 0.7)) * 0.6 + noise(behind * vec2(1.3, 1.1)) * 0.4;
	vec3 room = vec3(0.012, 0.013, 0.016) * (0.5 + 1.6 * inside);
	// a weak light, brightest low down, that wavers
	float bright = lit * (0.35 + 0.9 * inside) * (0.92 + 0.08 * sin(TIME * 2.3 + world.x + world.z));
	vec3 glow = COLOR.rgb * COLOR.rgb * bright * (0.7 + 0.5 * own);
	float dirt = 0.62 + 0.38 * noise(at * vec2(9.0, 3.0));
	ALBEDO = mix(room, vec3(0.018), lead);
	NORMAL = normalize((VIEW_MATRIX * vec4(askew, 0.0)).xyz);
	ROUGHNESS = mix(0.10, 0.6, lead);
	SPECULAR = 0.6;
	EMISSION = mix((glow + given * grazing * 1.3 + given * 0.045) * dirt, vec3(0.0), lead);
}
