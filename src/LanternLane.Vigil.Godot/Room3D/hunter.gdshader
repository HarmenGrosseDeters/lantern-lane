shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// the simple renderer shows everything much darker; stone makes up for it with strong lights, but here every light is held back
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
const float SHOWN = 7.0;
#else
const float SHOWN = 1.0;
#endif

// The hunter's skin. Pictures lie on the body by the place it has at rest (CUSTOM0), so they move with it and do not swim.
// kind: 0 the colour of the mesh, 1 a picture from three sides, 2 the face from the front.
uniform int kind = 0;
uniform sampler2D paint : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D face : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D relief : filter_linear_mipmap_anisotropic;
uniform vec3 mean;
uniform float metres = 0.5;
uniform float tint = 0.6;
// how far the relief rises, in metres
uniform float depth = 0.004;
// drawings from the front, the left side and the back, see HunterPaint; scale and offset take (right, up) of the picture in metres to it
uniform bool drawn = false;
uniform vec3 tone = vec3(1.0);
// what is worked into the leather: 1 the coat, 2 the cape, 3 the boots, 4 the gloves
uniform int cut = 0;
uniform sampler2D front : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D back : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec2 front_scale;
uniform vec2 front_offset;
uniform sampler2D flank : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec2 flank_scale;
uniform vec2 flank_offset;
uniform vec2 back_scale;
uniform vec2 back_offset;
// the drawings are made in an even daylight; this brings them to the lantern
uniform vec3 lift = vec3(1.20, 0.90, 0.66);
// the night's cold light: a thin line on the side that faces the sky, away from the lantern, so that the figure stands out against dark
// walls without looking cut out
uniform vec3 edge : source_color = vec3(0.52, 0.62, 0.86);
uniform float edge_strength = 1.7;
// how much of its own colour the figure keeps where no light falls, more where it looks up
uniform float own = 0.20;
// shoulders and the hat catch a little more light than the rest: the eye finds the figure by them
uniform float crown = 0.35;
// for a hunter whose wounds are the only sign of how they are: how far coat and cape are torn, 0 to 1, and where blades went through the cloth
// (place on the resting body and half the length, the way the blade lay, the way out of the body)
uniform float torn = 0.0;
uniform int cuts = 0;
uniform vec4 cut_at[10];
uniform vec3 cut_along[10];
uniform vec3 cut_out[10];
varying vec3 rest;
varying vec3 side;

float ragged(float x) {
	float i = floor(x), f = fract(x);
	return mix(fract(sin(i * 12.99) * 43758.5), fract(sin((i + 1.0) * 12.99) * 43758.5), f * f * (3.0 - 2.0 * f));
}

void vertex() {
	rest = CUSTOM0.xyz;
	side = CUSTOM1.xyz;
}

vec2 face_uv() {
	// seen from the front, so the picture's left is the hunter's right
	// the picture reaches from the hair to under the chin
	return vec2(0.5 - rest.x / metres, (1.468 - rest.z) / (0.87 * metres));
}

void fragment() {
	vec3 colour = pow(COLOR.rgb, vec3(2.2));
	float height = 0.5;
	float on_face = 0.0;
	if (kind == 1) {
		vec3 w = pow(abs(normalize(side)), vec3(6.0));
		w /= w.x + w.y + w.z;
		vec2 a = rest.yz / metres, b = rest.xz / metres, c = rest.xy / metres;
		a.y = -a.y;
		b.y = -b.y;
		vec3 seen = texture(paint, a).rgb * w.x + texture(paint, b).rgb * w.y + texture(paint, c).rgb * w.z;
		height = texture(relief, a).b * w.x + texture(relief, b).b * w.y + texture(relief, c).b * w.z;
		colour *= seen * (pow(tint, 2.2) / pow(0.6, 4.4));
	} else if (kind == 2) {
		vec2 uv = face_uv();
		on_face = smoothstep(0.15, 0.55, side.y) * step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
		vec3 seen = mix(mean, texture(face, uv).rgb, on_face);
		height = mix(0.5, texture(relief, uv).b, on_face);
		colour *= seen / pow(0.6, 2.2);
	}
	if (drawn) {
		vec3 way = normalize(side);
		// the front drawing is seen from the front, so the hunter's right is on its left
		vec3 ahead = texture(front, vec2(-rest.x, rest.z) * front_scale + front_offset, 1.5).rgb;
		vec3 behind = texture(back, rest.xz * back_scale + back_offset, 1.5).rgb;
		vec3 seen = way.y > 0.0 ? ahead : behind;
		// the left side as drawn, where the hunter looks to the picture's left; the right side is its mirror image
		vec3 beside = texture(flank, vec2(-rest.y, rest.z) * flank_scale + flank_offset, 1.5).rgb;
		// the side view shows the arm hanging in front of the coat: painted on the coat it was a third hand, so the coat takes none of it
		float ahead_on = cut == 1 ? 1.0 : smoothstep(-0.15, 0.15, abs(way.y) - abs(way.x));
		vec3 drawing = mix(beside, seen, ahead_on) * (COLOR.r / 0.6);
		// the face has a picture of its own, much finer than the drawing
		colour = mix(drawing, colour, on_face) * lift;
		height = 0.5 + 0.12 * (dot(colour, vec3(0.3, 0.59, 0.11)) - 0.1);
	}
	colour *= tone;
	// large things that show from far off: long folds, seams, worn edges
	float around = atan(rest.x, rest.y);
	float worn = 0.0;
	if (cut == 1) {
		float skirt = 1.0 - smoothstep(0.56, 0.66, rest.z);
		colour *= 1.0 - 0.30 * skirt;
		colour *= 1.0 + 0.45 * skirt * sin(around * 9.0 + 1.3 * sin(rest.z * 7.0)) * smoothstep(0.62, 0.30, rest.z);
		// the front closes to one side, a seam down each flank and one down the back
		float seam = min(min(abs(rest.x - 0.035) + step(rest.y, 0.0), abs(rest.y) + step(abs(rest.x), 0.08)), abs(rest.x) + step(0.0, rest.y));
		colour *= 1.0 - 0.55 * (1.0 - smoothstep(0.004, 0.011, seam));
		worn = 1.0 - smoothstep(0.135, 0.185, rest.z);
	} else if (cut == 2) {
		worn = 1.0 - smoothstep(1.020, 1.050, rest.z);
		colour *= 1.0 - 0.50 * (1.0 - smoothstep(0.004, 0.010, abs(rest.z - 1.075)));
	} else if (cut == 3) {
		worn = smoothstep(0.345, 0.360, rest.z);
		colour *= rest.z < 0.030 ? 0.35 : 1.0;
	} else if (cut == 4) {
		worn = smoothstep(0.015, 0.0, abs(rest.z - 0.655) - 0.012);
	}
	if (torn > 0.0) {
		float strip = ragged(around * 5.0 + 3.0), thread = ragged(around * 31.0);
		float hem = cut == 1 ? 0.135 + torn * (0.40 * strip * strip + 0.05 * thread) : cut == 2 ? 1.020 + torn * (0.12 * strip + 0.02 * thread) : -1.0;
		if (rest.z < hem) {
			discard;
		}
		worn = max(worn, 1.0 - smoothstep(hem, hem + 0.025, rest.z));
	}
	for (int i = 0; i < cuts; i++) {
		vec3 off = rest - cut_at[i].xyz;
		float along = dot(off, cut_along[i]) / cut_at[i].w, high = abs(dot(off, cross(cut_out[i], cut_along[i])));
		if (abs(along) < 1.0 && dot(off, cut_out[i]) > -0.10) {
			// the shirt shows through the slit, and blood in its middle
			float open = (1.0 - along * along) * (0.013 + 0.008 * ragged(rest.x * 90.0 + rest.z * 70.0));
			colour = mix(colour, colour * 0.45, 1.0 - smoothstep(open, open + 0.014, high));
			colour = mix(colour, high < open * 0.55 ? vec3(0.20, 0.010, 0.008) : vec3(0.42, 0.33, 0.25), 1.0 - smoothstep(open - 0.002, open, high));
		}
	}
	colour = mix(colour, colour * 1.35 + vec3(0.012, 0.010, 0.008), worn);
	// relief from the brightness of the picture, without tangents
	vec3 dx = dFdx(VERTEX), dy = dFdy(VERTEX);
	float hx = dFdx(height) * depth, hy = dFdy(height) * depth;
	vec3 n = normalize(NORMAL);
	vec3 r1 = cross(dy, n), r2 = cross(n, dx);
	float area = dot(dx, r1);
	NORMAL = normalize(abs(area) * n - sign(area) * (hx * r1 + hy * r2));
	ALBEDO = colour * (1.0 + crown * smoothstep(1.05, 1.20, rest.z) * smoothstep(0.25, 0.80, side.z));
	ROUGHNESS = 0.68;
	SPECULAR = 0.35;
	vec3 lies = normalize(NORMAL);
	float lit_from = smoothstep(-0.35, 0.70, dot(lies, normalize(vec3(-0.62, 0.72, -0.30))));
	EMISSION = SHOWN * edge * edge_strength * pow(1.0 - clamp(dot(lies, VIEW), 0.0, 1.0), 2.4) * lit_from + min(SHOWN, 3.0) * ALBEDO * own * (0.5 + side.z);
}

// The lantern hangs a hand's width from the chest. Each light is bent over softly before it can burn the figure out.
void light() {
	vec3 falls = LIGHT_COLOR / PI * ATTENUATION;
	falls /= 1.0 + 1.1 * max(falls.r, max(falls.g, falls.b));
	DIFFUSE_LIGHT += SHOWN * falls * clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
}
