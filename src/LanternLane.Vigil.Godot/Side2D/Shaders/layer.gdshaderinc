// One layer of a painted room (Side2D/Clash/DeepCellar.cs). It moves with the camera by its share, and lamps shine on it from their real places:
// the relief says which way every spot of the painting faces, the corners add the rounding of cut-out edges, and "shade" holds the shadows seen from above.
// layer.gdshader draws it for the eye, layer_bounce.gdshader for the light that goes on from it.

const int LAMPS = 5;
const float METRE = 104.0;
const float EYE = 6.0;

uniform sampler2D relief : filter_linear_mipmap;
uniform sampler2D shade : filter_linear;
// the camera: x is the middle of the picture in pixels of the room, y the enlargement
uniform vec2 camera = vec2(840.0, 1.6);
uniform vec2 wobble = vec2(0.0);
uniform float usual = 1.6;
uniform vec2 middle = vec2(840.0, 608.0);
uniform vec2 centre = vec2(640.0, 604.0);

uniform vec4 lamps[LAMPS];          // where in metres (x along, y up, z behind the figures) and how far it reaches
uniform vec4 colours[LAMPS];        // the fourth number is how much this lamp cares about relief
uniform vec3 night : source_color = vec3(0.3);
uniform vec3 mist : source_color = vec3(0.24, 0.22, 0.34);
uniform float mist_much = 0.05;
uniform vec4 shade_room;            // x, y: where the map begins, z, w: its size, in metres
uniform float shade_much = 0.8;
uniform float low = 1.15;           // the height of the low things, which shade only what is behind them and low
uniform float low_at = 0.75;
uniform float bumps = 1.0;
uniform float before = 0.0;         // a layer looks up its shadows a little in front of itself
uniform bool painted_floor = false;
uniform vec3 embers = vec3(0.0);    // a painted fire: where, and how bright
// depth inside a painting (tools/vigil/side-rooms/cellar_deep.py): 0 leaves every layer flat. The back carries it in its corners (green), cut-outs in "deepness"
uniform float inside = 1.0;
uniform bool holds_depth = false;
uniform sampler2D deepness : filter_linear, repeat_disable;
uniform vec2 painted = vec2(1280.0, 720.0);   // the size of the painting, in pixels of the room

// light that comes from other lit things (BouncedLight.cs): how much from all sides, and from which side most of it
uniform sampler2D bounce : filter_linear, repeat_disable;
uniform sampler2D bounce_way : filter_linear, repeat_disable;
uniform vec4 bounce_field = vec4(-192.0, -88.0, 1664.0, 896.0);
uniform float bounced = 0.0;
#ifdef FOR_BOUNCE
// what goes round again must lose something each time, or the room would light itself
const float BOUNCE_MUCH = 2.6;
uniform float thick = 0.3;          // how much this layer is in the way of light beside the fighters, for one metre
uniform float thick_floor = 0.8;
#else
const float BOUNCE_MUCH = 7.0;
const float BOUNCE_AIR = 0.022;     // for one metre of air between the figures and the layer
#endif

varying float share;
varying vec2 seen;
varying vec2 flat_at;
varying vec3 corner;

void vertex() {
	// alpha: the share. The rest: rounding for a cut-out, or how much this is floor
	share = COLOR.a * 0.8 + 0.25 + (painted_floor ? (COLOR.g - 128.0 / 255.0) * 0.2 * inside : 0.0);
	corner = COLOR.rgb;
	flat_at = VERTEX;
	float zoom = usual * (1.0 + (camera.y / usual - 1.0) * share);
	VERTEX = centre + (VERTEX - middle) * zoom - vec2((camera.x - middle.x) * zoom * share, 0.0) + wobble * share;
	seen = VERTEX;
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec2 uv = UV, place = flat_at;
	if (holds_depth && inside > 0.0) {
		// which spot of the painting is seen here, if every spot moves as far as its own depth says: a few rounds find it
		float wide = usual + (camera.y - usual) * share;
		vec2 per_share = (flat_at - middle) * (camera.y - usual) - vec2((camera.x - middle.x) * (wide + share * (camera.y - usual)), 0.0);
		for (int i = 0; i < 3; i++) {
			float nearer = (textureLod(deepness, uv, 0.0).r - 128.0 / 255.0) * 0.2 * inside;
			place = flat_at - per_share / wide * nearer;
			uv = UV + (place - flat_at) / painted;
		}
	}
	vec4 paint = texture(TEXTURE, uv);
#ifdef FOR_BOUNCE
	if (paint.a < 0.5) discard;
#endif
	vec3 n = texture(relief, uv).rgb * 2.0 - 1.0;
	float deep = EYE * (1.0 / share - 1.0);
	vec3 at = vec3((middle.x + (flat_at.x - middle.x) / share) / METRE, (middle.y - flat_at.y) / METRE / share, deep);
	float ground = 0.0;
	n.xy *= bumps;
	if (painted_floor) {
		ground = corner.r;
		at.y = mix(at.y, 0.0, ground);
		n = mix(n, vec3(n.x, 0.85 + n.y * 0.6, 0.42), ground);
	} else {
		n.xy += (corner.rg * 2.0 - 1.0) * vec2(1.0, -1.0) * 1.5;
	}
	n = normalize(n);

	// the even light stands for all that bounces; where that is known, less of it is needed
	vec3 light = night * (1.0 - 0.30 * bounced), shine = vec3(0.0);
	for (int i = 0; i < LAMPS; i++) {
		// z runs away from the viewer, but the relief looks at them
		vec3 way = lamps[i].xyz - at;
		float far = length(way);
		vec3 l = vec3(way.xy, -way.z) / max(far, 0.05);
		float fall = clamp(1.0 - far / lamps[i].w, 0.0, 1.0);
		fall *= fall;
		float hits = max(dot(n, l) * 0.86 + 0.14, 0.0);
		hits = mix(0.62, hits, colours[i].a);
		float open = 1.0;
		if (i == 0) {
			vec2 s = textureLod(shade, (vec2(at.x, at.z - before) - shade_room.xy) / shade_room.zw, 0.0).rg;
			// the top of a low thing throws its edge up the wall behind it
			float top = lamps[0].y + (low - lamps[0].y) * (at.z - lamps[0].z) / max(low_at - lamps[0].z, 0.1);
			float under = 1.0 - smoothstep(top - 0.12, top + 0.18, at.y);
			open = 1.0 - shade_much * (1.0 - min(s.r, 1.0 - (1.0 - s.g) * under));
		}
		light += colours[i].rgb * fall * hits * open;
		vec3 h = normalize(l + vec3(0.0, 0.25, 1.0));
		shine += colours[i].rgb * fall * open * pow(max(dot(n, h), 0.0), 26.0) * (0.10 + 0.22 * ground);
	}
	vec3 c = paint.rgb * light + shine * (0.25 + paint.rgb);
	// what is very bright gets brighter more slowly, so near stones keep their colour
	float top_light = max(c.r, max(c.g, c.b));
	c *= top_light > 0.55 ? (0.55 + (1.0 - exp(-(top_light - 0.55) * 1.6)) * 0.42) / top_light : 1.0;
	if (embers.z > 0.0) {
		float near = 1.0 - smoothstep(70.0, 100.0, length((flat_at - embers.xy) * vec2(1.0, 0.62)));
		c += paint.rgb * near * smoothstep(0.30, 0.62, paint.r - paint.b) * embers.z;
	}
	vec3 around = vec3(0.0);
	if (bounced > 0.0) {
		vec2 there = (seen - bounce_field.xy) / bounce_field.zw;
		around = textureLod(bounce, there, 0.0).rgb * bounced;
		// the paintings are so full of colour that light from them would turn everything red
		around = mix(vec3(dot(around, vec3(0.3, 0.6, 0.1))), around, 0.75);
		vec2 side = textureLod(bounce_way, there, 0.0).xy * vec2(1.0, -1.0);
		float faces = max(0.80 + 1.7 * dot(n.xy, side), 0.12);
		c = pow(pow(c, vec3(2.2)) + pow(paint.rgb, vec3(2.2)) * around * faces * BOUNCE_MUCH, vec3(1.0 / 2.2));
	}
#ifdef FOR_BOUNCE
	COLOR = vec4(min(c, vec3(1.0)), (painted_floor ? mix(thick, thick_floor, ground) : thick) / 8.0);
#else
	// the air between the eye and the wall, thicker near the ground
	float drift = noise(at.xy * vec2(0.9, 1.6) + vec2(TIME * 0.05, 0.0)) * 0.6 + noise(at.xy * 2.7 - vec2(TIME * 0.08, 0.0)) * 0.4;
	float veil = 1.0 - exp(-deep * mist_much * (0.55 + 0.9 * drift) * (1.0 + 0.8 * smoothstep(1.6, 0.0, at.y)));
	c = mix(c, mist * (0.55 + 0.45 * min(light.g * 1.6, 1.6)), veil);
	c = pow(pow(c, vec3(2.2)) + around * (1.0 - exp(-max(deep, 0.0) * BOUNCE_AIR)) * (0.6 + 0.8 * drift), vec3(1.0 / 2.2));
	COLOR = vec4(c, paint.a);
#endif
}
