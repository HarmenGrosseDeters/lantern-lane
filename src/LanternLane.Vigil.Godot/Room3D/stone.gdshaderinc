// the stone of the rooms, included by stone.gdshader and slabs.gdshader
#ifdef FLOOR_SLABS
const bool FLOOR = true;
#else
const bool FLOOR = false;
#endif

uniform vec3 figures[4];
uniform bool cutaway = false;
// how much nearer than the figure stone must be to open, and the size of the opening: free up to the first distance, closed from the second
uniform float clear_from = 0.7;
uniform vec2 clear_size = vec2(0.55, 1.35);
// how much of the stone goes there; the rest stays as single dots
uniform float clear_most = 0.94;
// the whole piece as a grid, 0 to 1
uniform float open = 0.0;
uniform float gloss = 0.35;
// how much pitted surface stone gets, point by point; only for what never moves, because it goes by the place in the room
uniform float rough = 0.0;
// heavy blows: x, z and strength (w) of each; on the floor UV is the middle of the slab
uniform int marked = 0;
uniform vec4 marks[20];
#ifdef PAINTED
uniform sampler2D paint : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
// slope across and down, height
uniform sampler2D relief : repeat_enable, filter_linear_mipmap_anisotropic;
uniform vec3 mean = vec3(0.2);
uniform float gain = 1.0;
// 1 under a vault: the light of the lantern and the fog stays low, high up everything sinks into the dark
uniform float vault = 0.0;
uniform vec2 metres = vec2(2.0);
uniform float depth = 1.0;
uniform float dull = 0.8;
uniform float metal = 0.0;
uniform float wet = 0.0;
// 1: a second look at the picture, shifted and a little larger, takes over in broad patches, so that what catches the eye does not return in rows
uniform float scatter = 0.0;
// 1: the picture as it is, 0: only the plain colours of the mesh
uniform float painted = 1.0;
// for stone whose own colours were chosen for another room
uniform vec3 tone = vec3(1.0);
// how much darker walls get towards the ground and into the corners of a yard (x0, z0, x1, z1); 0: not at all
uniform float grime = 0.0;
uniform vec4 yard = vec4(0.0);
// how far stretches of a wall lose the picture's contrast, so that the eye can rest; 0: nowhere
uniform float calm = 0.0;
// a piece that is carried about keeps the part of the picture it was cut out of: its middle in the wall
uniform bool loose = false;
uniform vec3 cut_from = vec3(0.0);
varying vec3 spot;
varying vec3 turned;
#endif
varying vec3 world;
varying vec3 facing;

float hash(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

float pits(vec3 p) {
	return 0.55 * noise(p * 17.0) + 0.30 * noise(p * 41.0) + 0.15 * noise(p * 90.0);
}

// slabs around a blow sink and lean towards it; never upwards, where salt and the shapes of attacks lie
void give_way(vec2 slab, inout vec3 v, inout vec3 n) {
	float own = hash(vec3(slab, 1.0));
	float down = 0.0;
	vec2 lean = vec2(0.0);
	for (int i = 0; i < marked; i++) {
		vec2 to = marks[i].xz - slab;
		float w = marks[i].w * (1.0 - smoothstep(0.25, 1.25, length(to)));
		down += 0.026 * w * (0.5 + own);
		lean += w * (0.045 + 0.03 * own) * to / max(length(to), 0.15);
	}
	lean /= max(1.0, length(lean) / 0.07);
	v.y -= clamp(down + dot(v.xz - slab, lean), -0.004, 0.068);
	n = normalize(n + vec3(lean.x, 0.0, lean.y) * 2.5);
}

#ifdef FLOOR_SLABS
// the bell-ringer's waves (x, z, radius, height), how far each reaches in 64 directions, and slabs that stay up (x, z, how far up, direction).
// FloorWaves.cs does the same sum for whoever stands on the floor
uniform int waves = 0;
uniform vec4 wave[3];
uniform float wave_free[192];
uniform int risings = 0;
uniform vec4 risen[8];

void swell(vec2 slab, inout vec3 v, inout vec3 n) {
	float up = 0.0;
	vec2 lean = vec2(0.0);
	for (int i = 0; i < waves; i++) {
		vec2 d = slab - wave[i].xy;
		float far = length(d);
		// the game's north is minus z
		int ray = int(round(atan(-d.y, d.x) / 6.2831853 * 64.0));
		if (far < 0.2 || wave_free[i * 64 + ((ray % 64) + 64) % 64] < far - 0.35) {
			continue;
		}
		float q = (far - wave[i].z) / 0.62;
		float h = wave[i].w * exp(-q * q);
		up += h;
		lean += d / far * (-2.0 * q / 0.62 * h * 0.7);
	}
	for (int i = 0; i < risings; i++) {
		if (distance(risen[i].xy, slab) < 0.05) {
			up += 0.26 * risen[i].z;
			lean -= vec2(cos(risen[i].w), -sin(risen[i].w)) * 0.24 * risen[i].z;
		}
	}
	v.y += max(-0.02, up + dot(v.xz - slab, lean));
	n = normalize(n - vec3(lean.x, 0.0, lean.y) * n.y + vec3(0.0, dot(n.xz, lean), 0.0));
}
#endif

void vertex() {
#ifdef FLOOR_SLABS
	swell(UV, VERTEX, NORMAL);
	give_way(UV, VERTEX, NORMAL);
#endif
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
#ifdef PAINTED
	spot = loose ? VERTEX + cut_from : world;
	turned = loose ? NORMAL : facing;
#endif
}

void fragment() {
	// close to the lens the foot of a wall is in the way too
	if (cutaway && (world.y > 0.55 || -VERTEX.z < 2.2)) {
		// stone between the camera and a figure becomes a fine grid that lets the figure through
		ivec2 q = ivec2(FRAGCOORD.xy) & ivec2(3);
		int order = ((q.x ^ q.y) & 1) * 8 + (q.y & 1) * 4 + (((q.x ^ q.y) >> 1) & 1) * 2 + ((q.y >> 1) & 1);
		float grid = (float(order) + 0.5) / 16.0;
		if (open * 0.82 > grid) {
			discard;
		}
		for (int i = 0; i < 4; i++) {
			vec3 f = (VIEW_MATRIX * vec4(figures[i], 1.0)).xyz;
			// close to the lens one has to reach nearer to the figure
			float from = -VERTEX.z < 3.6 ? min(clear_from, 0.45) : clear_from;
			if (figures[i].y > -50.0 && VERTEX.z > f.z + from) {
				vec2 at = VERTEX.xy * (f.z / VERTEX.z);
				float near = 1.0 - smoothstep(clear_size.x, clear_size.y, distance(at, f.xy));
				// right before the lens a post would fill the picture wherever the figure is
				near = max(near, 1.0 - smoothstep(2.0, 3.6, -VERTEX.z));
				if (near * clear_most > grid) {
					discard;
				}
			}
		}
	}
	// at the edge of a thin triangle a dark mesh colour is carried below zero, pow makes NaN of it and Forward+ spreads that into a white spot
	ALBEDO = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));
#ifdef PAINTED
	ALBEDO *= tone;
	vec3 straight = normalize(turned);
	vec3 share = pow(abs(straight), vec3(6.0));
	share /= share.x + share.y + share.z;
	vec2 ux = vec2(spot.z, -spot.y) / metres, uy = spot.xz / metres, uz = vec2(spot.x, -spot.y) / metres;
	vec3 skin = texture(paint, ux).rgb * share.x + texture(paint, uy).rgb * share.y + texture(paint, uz).rgb * share.z;
	vec3 rx = texture(relief, ux).rgb, ry = texture(relief, uy).rgb, rz = texture(relief, uz).rgb;
	if (scatter > 0.0) {
		float other = scatter * smoothstep(0.44, 0.56, noise(world * 0.62 + 7.0));
		vec2 vx = ux * 0.83 + vec2(0.41, 0.23), vy = uy * 0.83 + vec2(0.41, 0.23), vz = uz * 0.83 + vec2(0.41, 0.23);
		skin = mix(skin, texture(paint, vx).rgb * share.x + texture(paint, vy).rgb * share.y + texture(paint, vz).rgb * share.z, other);
		rx = mix(rx, texture(relief, vx).rgb, other);
		ry = mix(ry, texture(relief, vy).rgb, other);
		rz = mix(rz, texture(relief, vz).rgb, other);
	}
	float height = rx.b * share.x + ry.b * share.y + rz.b * share.z;
	// a second, larger look at the same picture hides that it repeats
	vec2 far = (share.y > 0.5 ? uy : share.x > 0.5 ? ux : uz) * 0.271 + 0.37;
	// only its broad light and dark: sharp, its joints would show as ghosts over the small ones
	float patch = dot(textureLod(paint, far, 6.0).rgb, vec3(0.333)) / dot(mean, vec3(0.333));
	skin *= gain * mix(1.0, patch, 0.55);
	if (calm > 0.0) {
		// the picture's own average, read the same way as the picture
		vec3 even = textureLod(paint, ux, 9.0).rgb * share.x + textureLod(paint, uy, 9.0).rgb * share.y + textureLod(paint, uz, 9.0).rgb * share.z;
		skin = mix(skin, gain * even, calm * smoothstep(0.40, 0.65, noise(world * 0.45)));
	}
	// 0.6 grey on the mesh leaves the picture as it is
	ALBEDO = mix(ALBEDO, skin * ALBEDO / 0.325, painted);
	vec3 slope = vec3(0.0, -(rx.g - 0.5), rx.r - 0.5) * share.x + vec3(ry.r - 0.5, 0.0, ry.g - 0.5) * share.y + vec3(rz.r - 0.5, -(rz.g - 0.5), 0.0) * share.z;
	slope -= straight * dot(straight, slope);
	float damp = 0.0, pool = 0.0, runs = 0.0;
	if (wet > 0.0) {
		damp = wet * mix(0.35, 1.0, smoothstep(0.3, 0.9, straight.y));
		// water stands in the hollows
		pool = wet * smoothstep(0.93, 0.99, straight.y) * smoothstep(0.42, 0.62, 0.65 * noise(world * vec3(0.55, 0.0, 0.55)) + 0.35 * noise(world * vec3(2.1, 0.0, 2.1)) + 0.25 * (0.5 - height));
	}
	vec3 bent = normalize(straight - slope * 2.0 * depth * painted * (1.0 - 0.92 * pool));
	NORMAL = normalize((VIEW_MATRIX * vec4(loose ? mat3(MODEL_MATRIX) * bent : bent, 0.0)).xyz);
	ALBEDO *= 1.0 - 0.22 * damp - 0.25 * pool;
	if (grime > 0.0) {
		float foot = 1.0 - smoothstep(0.0, 3.0, world.y);
		vec2 to = min(abs(world.xz - yard.xy), abs(world.xz - yard.zw));
		float corner = 1.0 - smoothstep(0.0, 2.6, length(to));
		ALBEDO *= 1.0 - grime * max(foot, corner * (1.0 - smoothstep(4.0, 9.0, world.y)));
		// what the weather does to a wall: water runs down in dark, shining tracks, moss sits where it stays wet
		float upright = 1.0 - smoothstep(0.35, 0.75, abs(straight.y));
		float across = dot(world.xz, vec2(1.0));
		float track = smoothstep(0.52, 0.74, 0.62 * noise(vec3(across * 1.9, world.y * 0.13, 2.0)) + 0.38 * noise(vec3(across * 7.0, world.y * 0.35, 8.0))) * upright;
		runs = track;
		float broad = noise(world * vec3(0.55, 0.40, 0.55) + 3.0);
		ALBEDO *= mix(0.88, 1.42, smoothstep(0.30, 0.70, broad)) * (1.0 - 0.42 * track);
		float moss = smoothstep(0.50, 0.72, 0.55 * noise(world * 1.3 + 11.0) + 0.45 * noise(world * 7.0)
			+ 0.20 * (1.0 - smoothstep(0.0, 2.2, world.y)) + 0.16 * smoothstep(0.5, 0.9, straight.y) + 0.08 * track - 0.06) * (0.55 + 0.45 * (1.0 - height));
		ALBEDO = mix(ALBEDO, vec3(0.045, 0.062, 0.018) * (0.6 + 0.9 * noise(world * 23.0)), 0.75 * moss);
	}
	ALBEDO *= mix(1.0, 0.34, vault * smoothstep(2.4, 6.5, world.y));
#endif
	if (rough > 0.0) {
		const float e = 0.012;
		float here = pits(world);
		vec3 slope = vec3(pits(world + vec3(e, 0, 0)), pits(world + vec3(0, e, 0)), pits(world + vec3(0, 0, e))) - here;
		vec3 n = normalize(facing);
		slope -= n * dot(n, slope);
		NORMAL = normalize((VIEW_MATRIX * vec4(normalize(n - slope * rough * 0.9), 0.0)).xyz);
		ALBEDO *= 0.78 + 0.44 * here;
	}
	// only the nearest blow draws its cracks
	float r = 1.5, w = 0.0, seed = 0.0;
	vec3 to = vec3(0.0);
	for (int i = 0; i < marked; i++) {
		vec3 d = world - marks[i].xyz;
		float far = FLOOR ? length(d.xz) : length(d);
		if (far < r && marks[i].w > 0.0) {
			r = far;
			to = d;
			w = marks[i].w;
			seed = marks[i].x * 3.1 + marks[i].z * 7.7;
		}
	}
	if (w > 0.0) {
		float coarse = noise(world * 3.5) - 0.5, fine = noise(world * 11.0) - 0.5, crack, dust = 0.0;
		if (FLOOR) {
			// they run out from the blow in broken lines, each to its own length
			float turn = atan(to.z, to.x) / 6.28318 * 9.0 + 0.70 * coarse + 0.28 * fine;
			float ray = floor(turn);
			float far = 0.70 + 0.80 * hash(vec3(mod(ray + 9.0, 9.0), seed, 2.0));
			float beside = abs(fract(turn) - 0.5) * 6.28318 * r / 9.0;
			crack = (1.0 - smoothstep(0.5, 1.0, beside / (0.045 * (1.0 - r / far) + 0.006))) * step(r, far) * step(0.10, r);
			float ring = abs(r - 0.42 - 0.22 * coarse);
			crack = max(crack, (1.0 - smoothstep(0.010, 0.022, ring)) * step(-0.12, fine));
			dust = 1.0 - smoothstep(0.08, 0.60, r + 0.25 * fine);
		} else {
			float vein = abs(noise(world * vec3(4.2, 3.0, 4.2)) - 0.5) + 0.25 * abs(fine);
			crack = (1.0 - smoothstep(0.012, 0.045, vein)) * (1.0 - smoothstep(0.7, 1.35, r));
		}
		ALBEDO = mix(ALBEDO, vec3(0.50, 0.46, 0.40), 0.55 * dust * w);
		ALBEDO *= 1.0 - 0.90 * crack * w;
	}
#ifdef PAINTED
	ROUGHNESS = mix(mix(1.0 - gloss, mix(min(1.0, dull + 0.12), dull - 0.12, height), painted), 0.34, damp * 0.8);
	ROUGHNESS = mix(mix(ROUGHNESS, 0.05, pool), 0.30, runs * 0.8);
	SPECULAR = mix(0.35, 0.6, damp);
	METALLIC = metal;
#else
	ROUGHNESS = 1.0 - gloss;
	SPECULAR = 0.35;
#endif
}
