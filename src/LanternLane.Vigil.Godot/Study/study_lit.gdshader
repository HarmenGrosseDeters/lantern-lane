shader_type canvas_item;
render_mode unshaded;

// Style study. Light for polygon facets and glass panes.
// mask: R = lantern, G = ghost, B = shrine, each the averaged Visibility2d polygons of an area light.
// Facets: UV = facet normal (x right, y down); figures add 3 to x, they carry the lantern at breast height. Glass: UV = pane centre in world pixels.
// COLOR.rgb = own colour, COLOR.a = height above the floor / 4 units.
uniform sampler2D mask : filter_linear, repeat_disable;
uniform vec2 uv_per_px;
uniform vec2 lantern;
uniform vec2 aim = vec2(1.0, 0.0);
uniform vec2 ghost;
uniform vec2 shrine;
uniform float lift = 22.0;
uniform float ppu = 48.0;
uniform bool glass = false;
uniform float ghost_power = 1.0;
varying vec2 wp;
varying flat vec2 data;

float hash21(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1, 0)), u.x), mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), u.x), u.y);
}

void vertex() { wp = VERTEX; data = UV; }

float seen(vec2 suv, vec2 at, vec2 from, vec2 light, int channel) {
    vec2 d = light - at;
    vec2 q = at + normalize(d + vec2(0.001)) * min(length(d), 11.0);
    return texture(mask, suv + (q - from) * uv_per_px)[channel];
}

float beam(vec2 at) {
    vec2 d = at - lantern; float r = length(d);
    float c = dot(d / max(r, 1.0), aim);
    float cone = smoothstep(0.76, 0.90, c);
    float reach = pow(clamp(1.0 - r / (12.5 * ppu), 0.0, 1.0), 1.25);
    float halo = pow(clamp(1.0 - r / (3.6 * ppu), 0.0, 1.0), 2.0);
    return cone * reach * 1.55 + halo * 1.0;
}
float pool(vec2 at, vec2 l, float radius) { return pow(clamp(1.0 - length(at - l) / (radius * ppu), 0.0, 1.0), 2.0); }

void fragment() {
    float h = COLOR.a * 4.0;
    vec3 own = COLOR.rgb;
    vec2 base = wp + vec2(0.0, h * lift);
    vec3 lit;
    vec3 warm = vec3(1.0, 0.66, 0.30), cold = vec3(0.30, 0.78, 1.0), amber = vec3(1.0, 0.56, 0.22);
    if (!glass) {
        bool figure = data.x > 1.5;
        vec2 nxy = figure ? data - vec2(3.0, 0.0) : data;
        float lh = figure ? 0.15 : h;
        vec3 n = vec3(nxy, sqrt(max(0.0, 1.0 - dot(nxy, nxy))));
        vec3 l1 = normalize(vec3(lantern - base + (figure ? vec2(26.0, 22.0) : vec2(0.0)), (1.35 - lh) * ppu));
        vec3 l2 = normalize(vec3(ghost - base, (1.2 - lh) * ppu));
        vec3 l3 = normalize(vec3(shrine - base, (1.1 - lh) * ppu));
        vec3 moon = normalize(vec3(-0.55, -0.62, 0.62));
        float grain = 0.90 + 0.20 * noise(wp * 0.16) - 0.10 * noise(wp * 0.6);
        lit = vec3(0.055, 0.075, 0.135) * (0.55 + 0.45 * n.z) + vec3(0.13, 0.19, 0.36) * pow(max(0.0, dot(n, moon)), 1.5);
        lit += (figure ? 1.5 : 1.0) * warm * 2.9 * beam(base) * max(0.0, dot(n, l1)) * seen(SCREEN_UV, base, wp, lantern, 0);
        lit += cold * 1.25 * ghost_power * pool(base, ghost, 4.6) * max(0.0, dot(n, l2)) * seen(SCREEN_UV, base, wp, ghost, 1);
        lit += amber * 2.2 * pool(base, shrine, 4.4) * max(0.0, dot(n, l3)) * seen(SCREEN_UV, base, wp, shrine, 2);
        vec3 c = own * lit * grain;
        // a small highlight along edges that face the lantern
        vec3 hv = normalize(l1 + vec3(0.0, 0.25, 1.0));
        c += warm * 0.30 * pow(max(0.0, dot(n, hv)), 28.0) * beam(base) * seen(SCREEN_UV, base, wp, lantern, 0);
        COLOR = vec4(1.0 - exp(-c * 1.45), 1.0);
    } else {
        vec2 centre = data + vec2(0.0, h * lift);
        float a = mix(beam(base), beam(centre), 0.55) * mix(seen(SCREEN_UV, base, wp, lantern, 0), seen(SCREEN_UV, centre, wp, lantern, 0), 0.35);
        float b = mix(pool(base, ghost, 4.4), pool(centre, ghost, 4.4), 0.7) * seen(SCREEN_UV, base, wp, ghost, 1);
        float s = mix(pool(base, shrine, 5.2), pool(centre, shrine, 5.2), 0.7) * seen(SCREEN_UV, base, wp, shrine, 2);
        // hand-made glass: streaks, a brighter heart and a darker seam at the lead
        vec2 w = wp * 0.030 + vec2(hash21(data) * 40.0);
        float streak = 0.78 + 0.44 * noise(vec2(w.x * 0.8 + noise(w * 2.0) * 1.6, w.y * 3.6));
        float heart = 1.10 - 0.35 * smoothstep(0.0, 46.0, length(wp - data));
        vec3 glow = vec3(0.16, 0.18, 0.25) + warm * 2.4 * a + cold * 0.7 * ghost_power * b + amber * 1.8 * s;
        vec3 c = own * glow * streak * heart;
        c += warm * vec3(1.0, 0.82, 0.62) * a * 0.34 * streak * heart;
        COLOR = vec4(1.0 - exp(-c * 1.5), 1.0);
    }
}
