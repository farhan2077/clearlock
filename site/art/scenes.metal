// The shapes behind the site's art, as signed distance functions, plus the path tracer that lights them.
// One light setup for everything, so the laptop and every character look like they share a room.
#include <metal_stdlib>
using namespace metal;

struct Uniforms { int2 size; int scene; int sample; float fov; float pitch; float yaw; float4 center; float4 pose; };

// A character's pose. x: the touch, from resting (0) through the wind-up (0.5) to contact (1). y: eyes closed, 0 to 1.
// z: tail, gaze or wing beat, -1 to 1. w: the reaction to being blocked, 0 to 1. The parrot is flying at w = 1 and reacts with z.
typedef float4 Pose;

// d: distance, c: linear color, rough: 0 mirror to 1 matte, metal: 0 or 1, sheen: strength of the glossy coat
struct H { float d; float3 c; float rough; float metal; };

static float3 hex(uint v) {
    float3 s = float3((v >> 16) & 255, (v >> 8) & 255, v & 255) / 255.0;
    return select(pow((s + 0.055) / 1.055, 2.4), s / 12.92, s <= 0.04045);
}
static H mk(float d, float3 c, float rough = 0.55, float metal = 0) { return {d, c, rough, metal}; }
static H un(H a, H b) { return a.d < b.d ? a : b; }
static H sm(H a, H b, float k) {
    float h = clamp(0.5 + 0.5 * (b.d - a.d) / k, 0.0, 1.0);
    float c = smoothstep(0.36, 0.64, h);  // color changes over faster than shape, so edges stay crisp where shapes melt together
    return {mix(b.d, a.d, h) - k * h * (1 - h), mix(b.c, a.c, c), mix(b.rough, a.rough, c), mix(b.metal, a.metal, c)};
}
static float smin(float a, float b, float k) { float h = clamp(0.5 + 0.5 * (b - a) / k, 0.0, 1.0); return mix(b, a, h) - k * h * (1 - h); }
static float smax(float a, float b, float k) { return -smin(-a, -b, k); }
static float sph(float3 p, float3 c, float r) { return length(p - c) - r; }
static float ell(float3 p, float3 c, float3 r) {
    p -= c; float k0 = length(p / r), k1 = length(p / (r * r));
    return k1 < 1e-5 ? -min(r.x, min(r.y, r.z)) : k0 * (k0 - 1) / k1;
}
static float cap(float3 p, float3 a, float3 b, float r) {
    float3 pa = p - a, ba = b - a; return length(pa - ba * clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0)) - r;
}
// Capsule whose radius changes from r1 to r2 along its length
static float con(float3 p, float3 a, float3 b, float r1, float r2) {
    float3 ba = b - a, pa = p - a; float l2 = dot(ba, ba), rr = r1 - r2, a2 = l2 - rr * rr;
    if (a2 < 1e-5) return r1 > r2 ? length(pa) - r1 : length(p - b) - r2;
    float il2 = 1 / l2, y = dot(pa, ba), z = y - l2; float3 xv = pa * l2 - ba * y;
    float x2 = dot(xv, xv), y2 = y * y * l2, z2 = z * z * l2, k = sign(rr) * rr * rr * x2;
    if (sign(z) * a2 * z2 > k) return sqrt(x2 + z2) * il2 - r2;
    if (sign(y) * a2 * y2 < k) return sqrt(x2 + y2) * il2 - r1;
    return (sqrt(x2 * a2 * il2) + y * rr) * il2 - r1;
}
static float box(float3 p, float3 b, float r) { float3 q = abs(p) - b + r; return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0) - r; }
static float box2(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r; }
static float tor(float3 p, float R, float r) { return length(float2(length(p.xz) - R, p.y)) - r; }
static float bez(float3 p, float3 a, float3 b, float3 c, thread float &at) {
    float best = 1e9; at = 0; float3 prev = a;
    for (int i = 1; i <= 14; i++) {
        float s = i / 14.0; float3 q = mix(mix(a, b, s), mix(b, c, s), s), ba = q - prev, pa = p - prev;
        float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0), d = length(pa - ba * h);
        if (d < best) { best = d; at = (i - 1 + h) / 14.0; }
        prev = q;
    }
    return best;
}
static float3 rx(float3 p, float a) { float c = cos(a), s = sin(a); return float3(p.x, c * p.y - s * p.z, s * p.y + c * p.z); }
static float3 ry(float3 p, float a) { float c = cos(a), s = sin(a); return float3(c * p.x + s * p.z, p.y, -s * p.x + c * p.z); }
static float3 rz(float3 p, float a) { float c = cos(a), s = sin(a); return float3(c * p.x - s * p.y, s * p.x + c * p.y, p.z); }
static float ease(float t) { return t * t * (3 - 2 * t); }
// A smooth arc through three poses: resting, wound up and touching
static float3 arc(float3 a, float3 b, float3 c, float t) { return a * (1 - t) * (1 - 2 * t) + b * 4 * t * (1 - t) + c * t * (2 * t - 1); }
static float arc(float a, float b, float c, float t) { return a * (1 - t) * (1 - 2 * t) + b * 4 * t * (1 - t) + c * t * (2 * t - 1); }

// MARK: Laptop. The lid faces the camera squarely, so the page can lay a real, live screen over it.
constant float GLOW = -1;  // a roughness that marks a surface as a light
constant float DECK = 0.34;  // how far the deck tilts toward the camera
static H laptop(float3 p) {
    float3 alu = hex(0xe4e6ea);
    float3 q = p - float3(0, 0, -0.045);
    float lid = max(box2(q.xy, float2(1.56, 1.02), 0.085), abs(q.z) - 0.035);
    H h = mk(lid, alu, 0.34, 1);
    // Glass front: a black bezel around a display that glows, so its light falls on the keyboard
    float glass = max(box2(q.xy, float2(1.547, 1.007), 0.075), abs(q.z - 0.036) - 0.006);
    bool lit = box2(q.xy, float2(1.5, 0.96), 0.03) < 0;
    h = un(h, mk(glass, lit ? hex(0x9cc3ee) : hex(0x07080a), lit ? GLOW : 0.12));
    // Deck, hinged under the lid
    float3 k = rx(p - float3(0, -1.045, -0.03), -DECK);  // k.x right, k.y up from the deck, k.z toward the viewer
    float2 u = float2(k.x, k.z - 1.09);
    float deck = max(box2(u, float2(1.56, 1.09), 0.1), abs(k.y + 0.05) - 0.05);
    float well = box2(u - float2(0, -0.42), float2(1.37, 0.515), 0.035);
    deck = smax(deck, -max(well, -k.y - 0.034), 0.006);
    float pad = box2(u - float2(0, 0.6), float2(0.6, 0.385), 0.035);
    deck = max(deck, -max(abs(pad) - 0.0035, -k.y - 0.008));
    float notch = length(float2(k.x / 2.6, k.z - 2.2)) - 0.075;
    deck = smax(deck, -max(notch, -k.y - 0.05), 0.01);
    float hinge = max(length(float2(k.y + 0.035, k.z + 0.005)) - 0.045, abs(k.x) - 1.28);
    h = un(h, mk(deck, alu, 0.36, 1));
    h = un(h, mk(hinge, hex(0x1a1b1e), 0.4));
    h = un(h, mk(max(well, abs(k.y + 0.03) - 0.006), hex(0x0b0c0e), 0.5));
    // Keys: five equal rows and a bottom row with a space bar
    float2 g = u - float2(0, -0.42); float row = floor((g.y + 0.5) / 0.1667);
    row = clamp(row, 0.0, 5.0); float cy = -0.5 + (row + 0.5) * 0.1667, cx, w;
    if (row < 5) {
        float n = 14, pitch = 2.7 / n, shift = row < 1 ? 0 : 0;
        float i = clamp(floor((g.x + 1.35 - shift) / pitch), 0.0, n - 1); cx = -1.35 + (i + 0.5) * pitch; w = pitch / 2 - 0.011;
        // Wide keys at the ends of the letter rows
        if (row == 3) { if (i < 2) { cx = -1.35 + pitch; w = pitch - 0.011; } if (i > 11) { cx = 1.35 - pitch; w = pitch - 0.011; } }
        if (row == 4) { if (i < 2) { cx = -1.35 + pitch; w = pitch - 0.011; } if (i > 11) { cx = 1.35 - pitch; w = pitch - 0.011; } }
    } else {
        float pitch = 2.7 / 14;
        if (abs(g.x) < pitch * 2.5) { cx = 0; w = pitch * 2.5 - 0.011; }
        else { float i = floor((g.x + 1.35) / pitch); i = clamp(i, 0.0, 13.0); if (i > 3 && i < 5) i = 4; cx = -1.35 + (i + 0.5) * pitch; w = pitch / 2 - 0.011; }
    }
    float key = box(float3(g.x - cx, k.y + 0.006, g.y - cy), float3(w, 0.014, 0.0685), 0.012);
    h = un(h, mk(key, hex(0x17181b), 0.42));
    return h;
}

// MARK: Characters. Heads are about one unit wide; everyone faces +z.
// Closed, a bead eye becomes a short smiling line
static H eyeBead(float3 p, float3 c, float r, float shut = 0) {
    if (shut < 0.5) return mk(sph(p, c, r), hex(0x120d0c), 0.08);
    float3 q = p - c - float3(0, 0, r * 0.62); q.y -= 1.6 / r * 0.22 * q.x * q.x - r * 0.1;
    return mk(cap(q, float3(-r, 0, 0), float3(r, 0, -r * 0.25), r * 0.24) * 0.8, hex(0x120d0c), 0.4);
}

static H hand(float3 p, float3 c, float3 dir, float s, float3 skin, bool point) {
    // Local frame: fingers along dir, palm facing down and forward
    float3 f = normalize(dir), r = normalize(cross(float3(0, 1, 0.15), f)), u = cross(f, r);
    float3 q = float3(dot(p - c, r), dot(p - c, u), dot(p - c, f)) / s;
    float d = ell(q, float3(0, 0, 0.1), float3(0.3, 0.17, 0.34));
    for (int i = 0; i < 4; i++) {
        float x = (i - 1.5) * 0.155, len = (i == 1 || i == 2) ? 0.44 : 0.36;
        float3 a = float3(x, 0, 0.32), b = float3(x * 1.35, -0.03, 0.32 + len);
        if (point && i != 0) { b = float3(x, -0.2, 0.44); }
        if (point && i == 0) { b = float3(x * 0.9, 0.02, 0.98); }
        d = smin(d, con(q, a, b, 0.088, 0.074), 0.05);
        if (point && i != 0) d = smin(d, con(q, b, float3(x, -0.24, 0.2), 0.082, 0.07), 0.03);
    }
    float side = 1;
    d = smin(d, con(q, float3(-0.2 * side, -0.02, 0.05), float3(-0.42 * side, -0.05, 0.36), 0.1, 0.075), 0.08);
    return mk(d * s, skin, 0.5);
}

static H catHead(float3 q, float hunt, float shut, float cross) {
    float3 fur = hex(0xe88a35), dark = hex(0xb95a16), white = hex(0xfff3e2), pink = hex(0xf0929c);
    float head = ell(q, float3(0, 0, 0), float3(1.12, 0.92, 0.88));
    head = smin(head, ell(q, float3(0.52, -0.27, 0.3), float3(0.55, 0.46, 0.5)), 0.3);
    head = smin(head, ell(q, float3(-0.52, -0.27, 0.3), float3(0.55, 0.46, 0.5)), 0.3);
    float ax = abs(q.x);
    float top = smoothstep(0.45, 0.6, q.y) * step(ax, 0.52) * smoothstep(0.35, 0.6, cos(ax * 17));
    float side = smoothstep(0.45, 0.75, sin(q.y * 13 + 1)) * smoothstep(0.82, 0.95, ax) * step(q.y, 0.25);
    float mask = smoothstep(0.1, -0.1, length((float2(ax, q.y) - float2(0.0, -0.42)) / float2(0.5, 0.42)) - 1);
    H hd = mk(head, mix(mix(fur, dark, max(top, side)), white, mask), 0.75);
    float3 m = float3(ax, q.yz);
    float ear = con(m, float3(0.62, 0.52, 0), mix(float3(0.9, 1.28, -0.02), float3(1.42, 0.8, -0.12), cross), 0.42, 0.09);
    float inner = ell(rz(m - mix(float3(0.79, 0.86, 0.36), float3(1.02, 0.7, 0.34), cross), 0.95 * cross), float3(0), float3(0.2, 0.36, 0.22));
    ear = smax(ear, -inner * 0.7, 0.05);
    hd = sm(hd, mk(ear, inner < 0.05 ? pink : fur, 0.75), 0.12);
    // Eyes with heavy, unimpressed lids
    float3 ec = float3(0.42, 0.08, 0.64); float eye = sph(m, ec, 0.275);
    float2 g = float2(q.x, q.y) - float2(sign(q.x) * 0.41 - 0.05 * hunt, 0.03 - 0.03 * hunt);
    float3 iris = mix(hex(0xc9d94a), hex(0x8fae2b), smoothstep(0.0, 0.2, length(g)));
    float3 ecol = length(g / mix(float2(0.085, 0.16), float2(0.165, 0.175), hunt)) < 1 ? hex(0x0d0a09) : (length(g) < 0.215 ? iris : hex(0x2a1a10));
    H eh = mk(eye, ecol, 0.06);
    float lid = max(sph(m, ec, 0.302), -(q.y - mix(0.10 + 0.1 * hunt - 0.02 * cross, -0.24, shut) - (0.06 + 0.3 * cross) * (ax - 0.42)));
    float low = max(sph(m, ec, 0.296), (q.y + 0.14));
    hd = sm(hd, mk(min(lid, low), shut > 0.5 && abs(q.y + 0.1 - 1.2 * (ax - 0.42) * (ax - 0.42)) < 0.02 && ax > 0.2 && ax < 0.64 ? hex(0x3a1c0c) : mix(fur, dark, 0.25), 0.75), 0.03);
    hd = un(hd, eh);
    float muz = ell(m, float3(0.19, -0.33, 0.86), float3(0.27, 0.21, 0.2));
    hd = sm(hd, mk(muz, white, 0.75), 0.05);
    hd = sm(hd, mk(sph(q, float3(0, -0.52, 0.76), 0.17), white, 0.75), 0.06);
    hd = un(hd, mk(ell(q, float3(0, -0.15, 1.03), float3(0.125, 0.085, 0.08)), pink, 0.3));
    for (int i = 0; i < 3; i++)
        hd = un(hd, mk(con(m, float3(0.34, -0.3 - i * 0.05, 0.98), float3(1.42, -0.12 - i * 0.2, 0.82), 0.014, 0.006), white, 0.6));
    return hd;
}

static H cat(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1));
    float3 fur = hex(0xe88a35), dark = hex(0xb95a16), white = hex(0xfff3e2);
    // Body, leaning into the swat
    float3 b = p; float lean = saturate((p.y + 3.3) / 2.4); b.x += lean * (0.16 * up + 0.3 * hit); b.z -= lean * 0.18 * hit;
    float body = con(b, float3(0, -2.75, -0.1), float3(0, -1.25, 0), 1.08, 0.7);
    body = smin(body, ell(b, float3(0.84, -2.98, 0.3), float3(0.54, 0.66, 0.78)), 0.2);
    body = smin(body, ell(b, float3(-0.84, -2.98, 0.3), float3(0.54, 0.66, 0.78)), 0.2);
    body = smax(body, -(p.y + 3.68), 0.1);
    float str = smoothstep(0.62, 0.72, sin(b.y * 7.5 + 0.6 * abs(b.x))) * smoothstep(0.55, 0.65, abs(b.x));
    float chest = smoothstep(0.03, -0.03, length((b.xy - float2(0, -2.0)) / float2(0.5, 1.05)) - 1) * step(0.0, b.z);
    H h = mk(body, mix(mix(fur, dark, str), white, chest), 0.75);
    // Hind paws, peeking out from under the haunches
    for (int i = -1; i <= 1; i += 2) h = sm(h, mk(ell(p, float3(i * 1.02, -3.5, 0.98), float3(0.28, 0.19, 0.4)), white, 0.75), 0.04);
    // Front legs. The one toward the trackpad lifts, then swats
    float3 rk = float3(0.34, -3.4, 1.05), lk = arc(float3(-0.34, -3.4, 1.05), float3(-1.0, -1.75, 1.75), float3(-1.45, -3.3, 1.75), t);
    float3 ls = float3(-0.36 - 0.1 * up - 0.2 * hit, -1.95, 0.6), le = mix(ls, lk, 0.5) + float3(-0.12, -0.12, 0.05) * up;
    float leg = smin(con(p, ls, le, 0.3, 0.255), con(p, le, lk, 0.255, 0.23), 0.06);
    h = sm(h, mk(min(leg, con(p, float3(0.36 - 0.1 * hit, -1.95, 0.6), rk, 0.3, 0.24)), fur, 0.75), 0.08);
    for (int s = 0; s < 2; s++) {
        float3 c = s ? rk : lk; float tip = s ? 0 : up * 0.9; float3 q = rx(p - c, tip);
        float d = ell(q, float3(0, -0.08, 0.14), float3(0.31, 0.22, 0.38));
        for (int i = -1; i <= 1; i++) d = smin(d, sph(q, float3(i * 0.17, -0.1, 0.44), 0.125), 0.04);
        h = sm(h, mk(d, white, 0.75), 0.04);
    }
    // Tail
    float at; float tail = bez(p, float3(0.7, -3.35, -0.4), float3(2.45 + 0.1 * a.z, -3.75, 0.1), float3(1.75 + 0.55 * a.z, -1.95 - 0.12 * abs(a.z), -0.1), at) - mix(0.21, 0.17, at);
    h = sm(h, mk(tail, at > 0.86 ? white : (sin(at * 34) > 0.45 ? dark : fur), 0.75), 0.08);
    // Head, watching the paw
    float3 q = rz(rx(ry(p + float3(0.16 * up + 0.34 * hit, 0.06 * hit, -0.2 * hit), 0.1 * up + 0.2 * hit), 0.05 - 0.04 * up - 0.3 * hit - 0.1 * a.w), 0.05 - 0.02 * up - 0.1 * hit - 0.05 * a.w);
    return sm(h, catHead(q, max(up, 0.7 * hit), a.y, a.w), 0.1);
}

static H dog(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1));
    float3 tan = hex(0xd99a55), brown = hex(0x8a4f26), white = hex(0xfff4e6), black = hex(0x16110f);
    float3 b = p; float lean = saturate((p.y + 3.3) / 2.4); b.x -= lean * (0.1 * up + 0.3 * hit);
    float body = con(b, float3(0, -2.8, -0.35), float3(0, -1.2, -0.1), 1.06, 0.72);
    body = smin(body, ell(b, float3(0.84, -2.98, 0.15), float3(0.56, 0.68, 0.86)), 0.2);
    body = smin(body, ell(b, float3(-0.84, -2.98, 0.15), float3(0.56, 0.68, 0.86)), 0.2);
    body = smax(body, -(p.y + 3.62), 0.1);
    float chest = smoothstep(0.03, -0.03, length((b.xy - float2(0, -2.15)) / float2(0.54, 1.0)) - 1) * step(-0.1, b.z);
    H h = mk(body, mix(tan, white, chest), 0.75);
    for (int i = -1; i <= 1; i += 2) h = sm(h, mk(ell(p, float3(i * 1.05, -3.42, 0.95), float3(0.32, 0.22, 0.46)), white, 0.75), 0.04);
    // Tail, wagging
    float wt; float wag = bez(p, float3(-0.5, -3.15, -1.0), float3(-1.7, -3.3, -1.0), float3(-1.95 + 0.3 * a.z, -2.1 - 0.35 * a.z, -0.8), wt) - mix(0.24, 0.13, wt);
    h = sm(h, mk(wag, wt > 0.72 ? white : tan, 0.75), 0.1);
    // Front legs. The one toward the laptop lifts, then thumps down
    float3 lk = float3(-0.46, -3.3, 1.0), rk = arc(float3(0.46, -3.3, 1.0), float3(1.15, -1.45, 1.6), float3(1.75, -2.25, 1.55), t);
    float3 rs = float3(0.44 + 0.1 * up + 0.25 * hit, -1.95, 0.35), re = mix(rs, rk, 0.5) + float3(0.1, -0.16, 0.05) * (up + 0.4 * hit);
    float leg = smin(con(p, rs, re, 0.35, 0.29), con(p, re, rk, 0.29, 0.26), 0.06);
    h = sm(h, mk(min(leg, con(p, float3(-0.44, -1.95, 0.35), lk, 0.35, 0.27)), tan, 0.75), 0.1);
    for (int s = 0; s < 2; s++) {
        float3 c = s ? rk : lk; float3 q = rx(p - c, s ? up * 0.8 : 0.0);
        float d = ell(q, float3(0, -0.06, 0.12), float3(0.36, 0.26, 0.4));
        for (int i = -1; i <= 1; i++) d = smin(d, sph(q, float3(i * 0.19, -0.1, 0.42), 0.145), 0.04);
        h = sm(h, mk(d, white, 0.75), 0.05);
    }
    // Collar wrapped around the neck, with a tag
    float3 k = rx(b - float3(0, -1.12, -0.02), 0.12);
    h = un(h, mk(smax(body - 0.06, abs(k.y) - 0.1, 0.04), hex(0xe5383b), 0.4));
    h = un(h, mk(max(length(b.xy - float2(0, -1.44)) - 0.17, abs(b.z - 0.76) - 0.035) - 0.012, hex(0xe9f25f), 0.25));
    p = b; float e = 0.5 * up + hit;
    // Head, tilted, following the paw
    float3 q = rz(rx(ry(p, -0.16 * e), -0.06 - 0.03 * up - 0.22 * hit), -0.17 + 0.1 * up + 0.04 * hit + 0.52 * a.w); float ax = abs(q.x); float3 m = float3(ax, q.yz);
    float head = ell(q, float3(0, 0.05, 0), float3(0.98, 0.96, 0.9));
    float blaze = smoothstep(0.05, -0.05, ax - mix(0.13, 0.3, smoothstep(0.7, -0.3, q.y))) * step(0, q.z);
    H hd = mk(head, mix(tan, white, blaze), 0.75);
    float sn = con(q, float3(0, -0.24, 0.55), float3(0, -0.28, 1.12), 0.52, 0.36);
    sn = smin(sn, ell(m, float3(0.2, -0.37, 1.12), float3(0.27, 0.25, 0.3)), 0.1);
    hd = sm(hd, mk(sn, white, 0.75), 0.18);
    // Open mouth
    float jaw = ell(q, float3(0, -0.72, 0.82), float3(0.33, 0.2, 0.46));
    hd = sm(hd, mk(jaw, white, 0.75), 0.05);
    hd = un(hd, mk(ell(q, float3(0, -0.6, 0.9), float3(0.3, 0.1, 0.42)), hex(0x4a1216), 0.6));
    float tg = con(q, float3(0, -0.62, 1.05), float3(0.05, -1.02 - 0.06 * e, 1.36), 0.2, 0.2);
    tg = smax(tg, abs(dot(q - float3(0, -0.8, 1.2), normalize(float3(0, 0.6, 0.8)))) - 0.07, 0.05);
    hd = un(hd, mk(tg, hex(0xf07d8c), 0.25));
    hd = un(hd, mk(ell(q, float3(0, -0.02, 1.43), float3(0.21, 0.15, 0.14)), black, 0.15));
    // Eyes and brows
    hd = un(hd, eyeBead(m, float3(0.4, 0.2, 0.76), 0.155, a.y));
    hd = sm(hd, mk(cap(m, float3(0.32, 0.5 + 0.08 * up + 0.12 * a.w, 0.78), float3(0.5, 0.5 + 0.05 * up + 0.05 * a.w, 0.7), 0.05), brown, 0.75), 0.05);
    // Floppy ears
    float3 top = float3(0.74, 0.62, -0.05), c = float3(1.18 + 0.3 * max(up, 0.6 * a.w), -0.55 + 0.42 * max(up, 0.6 * a.w), 0.12);
    float ear = con(m, top, c, 0.26, 0.4);
    float3 n = normalize(float3(0.75, 0.32, 0.35));
    ear = smax(ear, abs(dot(m - mix(top, c, 0.5), n)) - 0.13, 0.12);
    hd = sm(hd, mk(ear, brown, 0.75), 0.07);
    return sm(h, hd, 0.08);
}

static H toddler(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1)), e = hit;
    float3 skin = hex(0xa9693f), hair = hex(0x23140e), shirt = hex(0xf2c230), white = hex(0xfffaf0);
    // Overalls over a striped shirt
    float body = con(p, float3(0, -2.9, -0.1), float3(0, -1.5, 0), 1.0, 0.72);
    float stripe = smoothstep(-0.1, 0.1, sin(p.y * 15));
    float bib = max(abs(p.x) - 0.52, p.y + 1.72); float strap = max(abs(abs(p.x) - 0.42) - 0.11, -p.y - 1.9);
    H h = mk(body, mix(shirt, white, stripe), 0.8);
    H ov = mk(max(body - 0.05, min(max(bib, -p.z), min(max(strap, p.y + 0.9), p.y + 2.2))), hex(0xee5a45), 0.85);
    h = un(h, ov);
    h = un(h, mk(sph(float3(abs(p.x), p.yz), float3(0.42, -1.86, 0.84), 0.085), hex(0xf5df8a), 0.25, 0.6));
    // Arms: both fly up, then the near one smacks down
    float3 ls = float3(-0.68, -1.55, 0.05), le = float3(-1.3, -1.35 + 0.25 * up, 0.5), lh = float3(-1.5, -0.65 + 0.5 * up, 0.9);
    float3 rs = float3(0.68, -1.55, 0.05), re = arc(float3(1.3, -1.45, 0.5), float3(1.35, -0.85, 0.35), float3(1.45, -1.55, 0.8), t);
    float3 rh = arc(float3(1.6, -0.75, 1.0), float3(1.6, 0.05, 0.6), float3(2.15, -1.5, 1.5), t);
    H arms = mk(min(smin(con(p, ls, le, 0.33, 0.27), con(p, le, mix(le, lh, 0.3), 0.27, 0.26), 0.1),
                    smin(con(p, rs, re, 0.33, 0.27), con(p, re, mix(re, rh, 0.3), 0.27, 0.26), 0.1)), mix(shirt, white, stripe), 0.8);
    h = sm(h, arms, 0.1);
    H fore = mk(min(con(p, le, lh, 0.21, 0.17), con(p, re, rh, 0.21, 0.17)), skin, 0.5);
    h = un(h, fore);
    h = sm(h, hand(p, lh, lh - le + float3(0, 0.1, 0.1), 0.72, skin, false), 0.08);
    h = sm(h, hand(p, rh, normalize(arc(float3(0.15, 0.9, 0.3), float3(0.1, 0.95, -0.1), float3(0.75, -0.12, 0.6), t)), 0.76, skin, false), 0.08);
    // Head
    float3 q = rz(rx(ry(p, -0.12 * hit), -0.1 + 0.08 * up - 0.16 * hit - 0.06 * a.w), 0.06 - 0.04 * up - 0.1 * hit); float ax = abs(q.x); float3 m = float3(ax, q.yz);
    float head = ell(q, float3(0, 0, 0), float3(1.03, 1.0, 0.96));
    head = smin(head, ell(m, float3(0.42, -0.35, 0.42), float3(0.52, 0.45, 0.48)), 0.22);
    float mouth = ell(q, float3(0, -0.36, 0.95), mix(float3(0.34, 0.3 + 0.08 * up, 0.42), float3(0.17, 0.09, 0.3), a.w)); mouth = smax(mouth, q.y + mix(0.31, 0.36, a.w), 0.05);
    head = smax(head, -mouth, 0.03);
    float blush = 0.45 * exp(-8 * dot(m.xy - float2(0.62, -0.22), m.xy - float2(0.62, -0.22)));
    H hd = mk(head, mouth < 0.025 ? hex(0x5a1518) : mix(skin, hex(0xd9684f), blush), 0.5);
    hd = un(hd, mk(ell(q, float3(0, -0.62, 0.78 - 0.35 * a.w), float3(0.24, 0.12, 0.2)), hex(0xe8707a), 0.3));
    hd = un(hd, mk(box(q - float3(0, -0.335, 0.86 - 0.35 * a.w), float3(0.13, 0.06, 0.04), 0.03), white, 0.2));
    float ear = ell(m, float3(1.02, -0.08, -0.02), float3(0.17, 0.24, 0.14)); hd = sm(hd, mk(ear, skin, 0.5), 0.05);
    hd = sm(hd, mk(ell(q, float3(0, -0.1, 0.97), float3(0.14, 0.11, 0.12)), mix(skin, hex(0xd9684f), 0.2), 0.45), 0.06);
    hd = un(hd, eyeBead(m, float3(0.38, 0.12, 0.84), 0.13, a.y));
    hd = sm(hd, mk(cap(m, float3(0.27, 0.4 + 0.06 * up + 0.07 * a.w, 0.87), float3(0.5, 0.4 + 0.04 * up - 0.07 * a.w, 0.78), 0.035), hair, 0.7), 0.02);
    // Hair: curls over a close cap
    float cap0 = smax(ell(q, float3(0, 0.08, -0.08), float3(1.07, 1.03, 1.0)), -(q.y - 0.48 + 0.65 * q.z * step(0, -q.z) * 1.4 - 0.18 * ax * step(0, q.z)), 0.08);
    float curl = 0.035 * sin(q.x * 13) * sin(q.y * 13 + 1) * sin(q.z * 13);
    H hr = mk((cap0 - 0.03 + curl) * 0.85, hair, 0.6);
    hr = sm(hr, mk(sph(q, float3(0.05, 1.12, 0.12), 0.22), hair, 0.6), 0.12);
    hr = sm(hr, mk(sph(q, float3(0.24, 1.22, 0.05), 0.15), hair, 0.6), 0.08);
    hd = un(hd, hr);
    return sm(h, hd, 0.05);
}

static H friendHead(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1)), e = 0.6 * up + hit;
    float3 skin = hex(0xf0bd98), hair = hex(0x8c2f1c), top = hex(0x9b7be0);
    float3 q = rz(rx(ry(p, -0.28 * a.z), 0.06 - 0.14 * e), -0.1 + 0.18 * e + 0.08 * a.z); float ax = abs(q.x); float3 m = float3(ax, q.yz);
    H h = mk(con(p, float3(0, -3.0, -0.4), float3(0, -1.9, -0.3), 1.25, 0.95), top, 0.85);
    h = un(h, mk(con(p, float3(0, -1.6, -0.2), float3(0, -0.7, -0.1), 0.42, 0.42), skin, 0.5));
    float head = ell(q, float3(0, 0, 0), float3(0.93, 1.03, 0.92));
    head = smin(head, ell(q, float3(0, -0.62, 0.28), float3(0.52, 0.42, 0.5)), 0.25);
    float blush = 0.5 * exp(-9 * dot(m.xy - float2(0.56, -0.28), m.xy - float2(0.56, -0.28)));
    H hd = mk(head, mix(skin, hex(0xe8745c), blush), 0.5);
    hd = sm(hd, mk(ell(q, float3(0, -0.18, 0.93), float3(0.12, 0.14, 0.15)), mix(skin, hex(0xe8745c), 0.15), 0.45), 0.08);
    // Wide eyes looking down at the screen
    float3 ec = float3(0.36, 0.08, 0.7); float2 g = q.xy - float2(sign(q.x) * 0.35 + 0.07 * a.z, -0.01 - 0.06 * e);
    float r = length(g);
    H eye = mk(sph(m, ec, 0.235), r < 0.075 ? hex(0x0b0807) : (r < 0.135 ? hex(0x3c7a5a) : hex(0xfffdf8)), 0.06);
    hd = un(hd, eye);
    hd = sm(hd, mk(max(sph(m, ec, 0.258), -(q.y - mix(0.2 + 0.05 * e, -0.2, a.y))), a.y > 0.5 && abs(q.y + 0.08 - 1.2 * (ax - 0.36) * (ax - 0.36)) < 0.022 && ax > 0.15 ? hair * 0.4 : skin, 0.5), 0.02);
    hd = un(hd, mk(cap(m, float3(0.22, 0.41 + 0.07 * e, 0.87), float3(0.52, 0.42 + 0.07 * e, 0.75), 0.038), hair, 0.7));
    // A closed smile that opens into a small "ooh"
    if (e < 0.35) hd = un(hd, mk(cap(m, float3(0.0, -0.53, 0.86), float3(0.15, -0.49, 0.83), 0.032), hex(0xb4453d), 0.4));
    else hd = un(hd, mk(ell(q, float3(0, -0.53, 0.82), float3(0.1, 0.06 + 0.06 * e, 0.09)), length((q.xy - float2(0, -0.53)) / float2(0.062, 0.022 + 0.06 * e)) < 1 ? hex(0x4a1216) : hex(0xb4453d), 0.4));
    hd = sm(hd, mk(ell(m, float3(0.93, -0.08, 0), float3(0.12, 0.2, 0.13)), skin, 0.5), 0.04);
    hd = un(hd, mk(sph(m, float3(0.98, -0.36, 0.05), 0.075), hex(0xe9f25f), 0.2));
    // Hair pulled back into a bun, with grooves for strands
    float groove = 0.007 * sin(atan2(q.x, q.y + 0.25) * 34);
    float cap0 = smax(ell(q, float3(0, 0.1, -0.1), float3(1.0, 1.06, 1.0)), -(q.y - 0.66 + 0.8 * ax * ax * step(0, q.z) + min(q.z, 0.0) * 1.8), 0.06);
    H hr = mk((cap0 + groove) * 0.9, hair, 0.45);
    float3 bq = q - float3(0, 1.26, -0.1);
    hr = sm(hr, mk((ell(bq, float3(0), float3(0.43, 0.37, 0.4)) + 0.014 * sin(atan2(bq.y, bq.x) * 3 + length(bq.xy) * 26)) * 0.9, hair, 0.45), 0.05);
    hr = un(hr, mk(tor(q - float3(0, 1.0, -0.1), 0.27, 0.065), hex(0xeef773), 0.5));
    hd = un(hd, hr);
    return sm(h, hd, 0.02);
}

// Fingers folded over the top edge of the lid, drawn in front of the laptop
// One of them lifts a finger and taps the glass.
static H friendHands(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1));
    float3 skin = hex(0xf0bd98); float side = sign(p.x); float3 m = float3(abs(p.x), p.yz); float d = 1e9; H h = mk(1e9, skin, 0.5);
    for (int i = 0; i < 4; i++) {
        bool taps = side > 0 && i == 0;
        float x = 1.1 + i * 0.205, l = (i == 1 || i == 2) ? 0.32 : 0.26;
        float3 k = float3(x, -0.96, 0.1), e = float3(x, -0.98 - l, 0.16);
        if (taps) { k = float3(x - 0.03 * up, -0.94 + 0.1 * up, 0.16 + 0.2 * up); e = arc(e, float3(x - 0.16, -1.02, 0.85), float3(x - 0.14, -1.5, 0.3), t); }
        float f = smin(con(m, float3(x, -1.02, -0.2), k, 0.105, 0.102), con(m, k, e, 0.1, 0.084), 0.03);
        d = smin(d, f, 0.012);
        float3 n = normalize(e - k), o = normalize(float3(0, 0, 1) - n * n.z);
        h = un(h, mk(ell(m, e - n * 0.005 + o * 0.074, float3(0.052, 0.065, 0.024)), hex(0x7d5be0), 0.15));
    }
    return un(h, mk(d, skin, 0.5));
}

static H coworker(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1)), e = hit;
    p.x += 0.16 * hit * saturate((p.y + 3.6) / 2.0) - 0.08 * up;
    float3 skin = hex(0xe3a981), hair = hex(0x3b2318), shirt = hex(0x1f8a78), white = hex(0xfdfcf8);
    float body = con(p, float3(0, -5.6, -0.15), float3(0, -2.05, -0.1), 1.4, 0.95);
    body = smin(body, ell(p, float3(0, -1.85, -0.1), float3(1.15, 0.42, 0.55)), 0.25);
    H h = mk(body, shirt, 0.85);
    h = un(h, mk(con(p, float3(0, -1.7, -0.05), float3(0, -0.8, 0), 0.4, 0.38), skin, 0.5));
    // Collar, lanyard and badge
    h = sm(h, mk(max(tor(rx(p - float3(0, -1.42, 0.02), 0.25), 0.44, 0.1), -p.z - 0.35), shirt * 0.8, 0.85), 0.03);
    float3 m0 = float3(abs(p.x), p.yz);
    float ln = min(cap(m0, float3(0.38, -1.4, 0.38), float3(0.31, -1.85, 0.86), 0.035), cap(m0, float3(0.31, -1.85, 0.86), float3(0.05, -2.48, 1.08), 0.035));
    h = un(h, mk(ln, hex(0xeef773), 0.6));
    h = un(h, mk(box(rx(p - float3(0, -2.75, 1.13), -0.12), float3(0.24, 0.31, 0.03), 0.03), (length(p.xy - float2(0, -2.68)) < 0.1) ? hex(0x2f6feb) : white, 0.3));
    // Arms: one at his side, one reaching to tap the screen (to his right, screen left)
    float3 rs = float3(-0.98, -1.95, 0), re = arc(float3(-1.6, -2.75, 0.5), float3(-1.75, -2.6, 0.3), float3(-2.05, -1.7, 0.75), t), rh = arc(float3(-1.95, -1.85, 1.25), float3(-1.8, -1.45, 1.0), float3(-3.05, -0.85, 1.25), t);
    H sl = mk(smin(con(p, rs, re, 0.4, 0.31), con(p, re, mix(re, rh, 0.66), 0.31, 0.24), 0.12), shirt, 0.85);
    h = sm(h, sl, 0.15);
    h = un(h, mk(con(p, mix(re, rh, 0.66), mix(re, rh, 0.74), 0.225, 0.22), white, 0.7));
    h = un(h, mk(con(p, mix(re, rh, 0.6), rh, 0.2, 0.17), skin, 0.5));
    h = sm(h, hand(p, rh, normalize(arc(float3(-0.75, 0.6, 0.35), float3(-0.7, 0.75, 0.25), float3(-1, 0.16, 0.12), t)), 0.85, skin, true), 0.06);
    h = sm(h, mk(con(p, float3(1.0, -1.95, 0), float3(1.5, -4.2, 0.2), 0.4, 0.33), shirt, 0.85), 0.15);
    // Head
    float3 q = rz(rx(ry(p, 0.08 * up + 0.12 * hit - 0.42 * a.w), -0.03 + 0.04 * up - 0.06 * hit), 0.04 - 0.05 * up + 0.12 * hit); float ax = abs(q.x); float3 m = float3(ax, q.yz);
    float head = ell(q, float3(0, 0.05, 0), float3(0.88, 1.03, 0.9));
    head = smin(head, ell(q, float3(0, -0.5, 0.15), float3(0.68, 0.55, 0.65)), 0.2);
    H hd = mk(head, skin, 0.5);
    // Beard with a smiling mouth cut in
    float beard = smax(ell(q, float3(0, -0.52, 0.13), float3(0.8, 0.68, 0.79)), q.y + 0.2 - 0.95 * smoothstep(0.32, 0.85, ax) * 0.55, 0.07);
    float mo = smax(ell(q, float3(0, -0.42, 0.9), float3(0.27, 0.22, 0.32)), q.y + 0.4, 0.03);
    H bd = mk(smax(beard + 0.01 * sin(q.x * 26) * sin(q.y * 26), -mo, 0.03) * 0.9, mo < 0.03 ? hex(0x4a1216) : hair, 0.75);
    hd = un(hd, bd);
    hd = un(hd, mk(max(ell(q, float3(0, -0.4, 0.72), float3(0.23, 0.12, 0.16)), q.y + 0.4), white, 0.2));
    hd = sm(hd, mk(ell(q, float3(0, -0.1, 0.93), float3(0.15, 0.17, 0.18)), skin, 0.45), 0.08);
    hd = sm(hd, mk(ell(m, float3(0.88, -0.02, 0), float3(0.13, 0.22, 0.14)), skin, 0.5), 0.04);
    hd = un(hd, eyeBead(m, float3(0.34, 0.12, 0.8), 0.105, a.y));
    hd = un(hd, mk(cap(m, float3(0.2, 0.42 + 0.1 * a.w, 0.89), float3(0.5, 0.45 + 0.07 * up - 0.03 * e + 0.07 * a.w, 0.77), 0.05), hair, 0.7));
    // Round glasses
    float3 gq = m - float3(0.36, 0.11, 0.98); float ring = length(float2(length(gq.xy) - 0.245, gq.z + 0.1 * gq.x)) - 0.028;
    ring = min(ring, cap(m, float3(0, 0.15, 1.02), float3(0.12, 0.15, 1.0), 0.026));
    ring = min(ring, cap(m, float3(0.6, 0.13, 0.95), float3(0.9, 0.1, 0.05), 0.026));
    hd = un(hd, mk(ring, hex(0x15161b), 0.2));
    // Hair with a side sweep
    float line = q.y - 0.55 - 0.18 * sin(q.x * 1.6 + 0.5) + min(q.z, 0.0) * 1.5;
    float cap0 = smax(ell(q, float3(0.03, 0.2, -0.08), float3(0.97, 1.05, 1.0)), -line, 0.1);
    cap0 = smin(cap0, ell(rz(q, -0.25), float3(-0.05, 1.02, 0.38), float3(0.68, 0.28, 0.48)), 0.18);
    hd = un(hd, mk((cap0 + 0.012 * sin(q.x * 24 + q.y * 9)) * 0.9, hair, 0.5));
    return sm(h, hd, 0.02);
}

static H parrot(float3 p, Pose a) {
    float t = a.x, up = 4 * t * (1 - t), hit = max(0.0, t * (2 * t - 1)), fly = a.w;
    float3 red = hex(0xe23b3b), blue = hex(0x2f6feb), yel = hex(0xffc928), white = hex(0xfffaf2), black = hex(0x1b1a1e);
    // Rears back, then tips toward the viewer to peck
    float3 b = rx(p - float3(0, -2.05, 0), -mix(arc(0.1, -0.12, 1.2, t), 0.3, fly));
    H h = mk(con(b, float3(0, 0, 0), float3(0, 1.05, 0.05), 0.8, 0.6), red, 0.7);
    float belly = smoothstep(0.03, -0.03, length((b.xy - float2(0, 0.0)) / float2(0.5, 0.62)) - 1) * step(0, b.z); h.c = mix(h.c, hex(0xf2604e), belly);
    // Wings: folded at the sides, or spread and beating
    float3 mb = float3(abs(b.x), b.yz); float beat = mix(0.14 + 0.35 * up, 1.65 + 0.75 * a.z, fly);
    float3 w = rz(mb - float3(0.6, 0.95, -0.08), -beat);
    float wing = ell(w, float3(0.02, -0.78, 0), mix(float3(0.2, 0.95, 0.5), float3(0.5, 1.05, 0.13), fly));
    // Feathers at the tip
    for (int i = -1; i <= 1; i++) {
        float3 o = mix(float3(0, 0, i * 0.2), float3(i * 0.26 + 0.05, 0, 0), fly);
        wing = smin(wing, con(w, float3(0.02, -1.1, 0) + o, float3(0.02, -1.72 + 0.12 * abs(i), 0) + o * 1.25, 0.15, 0.085), 0.06);
    }
    float3 wc = w.y > -0.62 ? red : (w.y > -1.0 ? yel : blue);
    h = sm(h, mk(wing * 0.85, wc, 0.65), 0.03);
    h = sm(h, mk(con(b, float3(0, -0.35, -0.5), float3(0, -0.85, -1.35), 0.34, 0.16), blue, 0.65), 0.06);
    // Feet on the edge, tucked back in the air
    float3 mp = float3(abs(p.x), p.yz);
    float feet = 1e9; for (int i = -1; i <= 1; i++) feet = min(feet, con(mix(mp, mp - float3(0, 0.12, -0.45), fly), float3(0.36, -2.8, 0.15), float3(0.36 + i * 0.16, -2.93, 0.55), 0.09, 0.07));
    h = un(h, mk(feet, hex(0x4a4650), 0.5));
    // Head
    float3 q = rx(b - float3(0, 1.5, 0.12), mix(0.1 + 0.12 * up + 0.3 * hit, 0.25, fly)); q = rz(q, (0.14 * (1 - hit) + 0.5 * a.z) * (1 - fly) - 0.2 * up); float ax = abs(q.x); float3 m = float3(ax, q.yz);
    H hd = mk(ell(q, float3(0), float3(0.78, 0.76, 0.76)), red, 0.7);
    float patch = ell(m, float3(0.46, 0.0, 0.46), float3(0.27, 0.29, 0.28)); hd = sm(hd, mk(patch, white, 0.6), 0.04);
    hd = un(hd, eyeBead(m, float3(0.53, 0.05, 0.65), 0.13, a.y));
    // The beak: a hooked curve, smoothed with extra steps
    float bk = 0, beak = 1e9; float3 prev = float3(0, 0.05, 0.6);
    for (int i = 1; i <= 9; i++) {
        float s = i / 9.0; float3 at = mix(mix(float3(0, 0.05, 0.6), float3(0, 0.14, 1.18), s), mix(float3(0, 0.14, 1.18), float3(0, -0.46, 1.06), s), s);
        beak = smin(beak, con(q, prev, at, mix(0.3, 0.07, s - 0.11), mix(0.3, 0.07, s)), 0.02); prev = at;
    }
    bk = saturate((0.2 - q.y) / 0.6);
    hd = un(hd, mk(beak * 0.8, mix(hex(0xfff0d0), hex(0xf2d7a4), bk), 0.25));
    hd = un(hd, mk(ell(q, float3(0, -0.3, 0.7), float3(0.17, 0.13, 0.2)), black, 0.3));
    for (int i = -1; i <= 1; i++) hd = sm(hd, mk(con(q, float3(i * 0.08, 0.62, 0.05), float3(i * 0.2, 1.08 - 0.1 * abs(i) + 0.08 * up, -0.3 - 0.25 * fly), 0.12, 0.05), i == 0 ? yel : red, 0.7), 0.05);
    return sm(h, hd, 0.12);
}

// A duck in a toy racing car: the cartoon playing on the locked screen
static H racer(float3 p) {
    float3 red = hex(0xe5383b), yel = hex(0xffd23d), white = hex(0xfffaf2), black = hex(0x17181c); p = ry(p, -0.9);
    float3 c = p - float3(0, -0.55, 0);
    float car = box(c, float3(0.72, 0.36, 1.75), 0.34);
    car = smin(car, ell(c, float3(0, -0.05, 1.45), float3(0.66, 0.33, 0.95)), 0.2);
    car = smin(car, ell(c, float3(0, 0.42, -0.95), float3(0.5, 0.42, 0.75)), 0.25);
    car = smax(car, -ell(c, float3(0, 0.5, 0.05), float3(0.5, 0.42, 0.62)), 0.06);
    H h = mk(car, abs(c.x) < 0.16 ? white : red, 0.18);
    float side = max(length(c.yz - float2(0.0, 0.35)) - 0.27, abs(abs(c.x) - 0.7) - 0.06); h = un(h, mk(side - 0.01, white, 0.25));
    float3 w = float3(abs(p.x), p.y + 0.92, abs(p.z) - 1.1);
    float wheel = length(float2(length(w.yz) - 0.3, max(abs(w.x - 0.85) - 0.12, 0.0))) - 0.15;
    h = un(h, mk(wheel, black, 0.6)); h = un(h, mk(max(length(w.yz) - 0.24, abs(w.x - 0.87) - 0.1) - 0.02, yel, 0.25));
    float3 g = c - float3(0, 0.55, 0.72); h = un(h, mk(box(rx(g, 0.35), float3(0.42, 0.17, 0.02), 0.02), hex(0xbfe6ff), 0.08));
    float3 q = p - float3(0, 0.62, -0.05);
    H d = mk(con(p, float3(0, -0.35, -0.05), float3(0, 0.1, -0.05), 0.42, 0.36), yel, 0.7);
    d = sm(d, mk(ell(q, float3(0), float3(0.56, 0.55, 0.54)), yel, 0.7), 0.12);
    d = sm(d, mk(ell(q, float3(0, -0.12, 0.56), float3(0.24, 0.085, 0.27)), hex(0xff8a2b), 0.35), 0.03);
    float ax = abs(q.x); d = un(d, eyeBead(float3(ax, q.yz), float3(0.27, 0.1, 0.45), 0.085));
    float helm = smax(ell(q, float3(0, 0.08, -0.05), float3(0.63, 0.6, 0.6)), -(q.y - 0.2 + 0.35 * min(q.z, 0.0)), 0.04);
    d = un(d, mk(helm, abs(q.x) < 0.1 ? white : hex(0x2f6feb), 0.15));
    float at; float sc = bez(p, float3(0, 0.2, -0.4), float3(0.1, 0.35, -1.2), float3(-0.1, 0.05, -1.9), at) - mix(0.13, 0.07, at);
    d = un(d, mk(sc, hex(0xeef773), 0.75));
    return un(h, d);
}

static H scene(float3 p, int id, Pose t) {
    switch (id) {
        case 0: return laptop(p);
        case 1: return cat(p, t);
        case 2: return dog(p, t);
        case 3: return toddler(p, t);
        case 4: return friendHead(p, t);
        case 5: return friendHands(p, t);
        case 6: return coworker(p, t);
        case 7: return parrot(p, t);
        default: return racer(p);
    }
}

// MARK: Path tracer
static uint pcg(thread uint &s) { s = s * 747796405u + 2891336453u; uint w = ((s >> ((s >> 28u) + 4u)) ^ s) * 277803737u; return (w >> 22u) ^ w; }
static float rnd(thread uint &s) { return float(pcg(s)) * (1.0 / 4294967296.0); }

// Studio: a soft warm room, a big softbox above left, a strip light on the right
static float3 studio(float3 d, bool boxes) {
    float3 c = mix(float3(0.42, 0.40, 0.42), float3(0.86, 0.9, 1.0), smoothstep(-0.5, 0.9, d.y));
    if (boxes) {
        float3 l = normalize(float3(-0.55, 0.85, 0.75)); c += 5.0 * smoothstep(0.90, 0.95, dot(d, l));
        c += 2.6 * smoothstep(0.10, 0.04, abs(d.x - 0.86)) * smoothstep(0.75, 0.55, abs(d.y - 0.1));
    }
    return c;
}
static bool march(float3 o, float3 d, float far, int id, Pose t, thread float3 &hit, thread H &h) {
    float s = 0;
    for (int i = 0; i < 180; i++) {
        h = scene(o + d * s, id, t);
        if (h.d < 0.0006) { hit = o + d * s; return true; }
        s += h.d * 0.85;
        if (s > far) return false;
    }
    hit = o + d * s; return h.d < 0.01;
}
static float3 normal(float3 p, int id, Pose t) {
    float e = 0.0008; float2 k = float2(1, -1);
    return normalize(k.xyy * scene(p + k.xyy * e, id, t).d + k.yyx * scene(p + k.yyx * e, id, t).d +
                     k.yxy * scene(p + k.yxy * e, id, t).d + k.xxx * scene(p + k.xxx * e, id, t).d);
}
static float3 around(float3 n, thread uint &s) {
    float a = 6.2831853 * rnd(s), z = 2 * rnd(s) - 1, r = sqrt(max(0.0, 1 - z * z));
    return normalize(n + 0.999 * float3(r * cos(a), r * sin(a), z));
}

kernel void trace(device float4 *out [[buffer(0)]], constant Uniforms &u [[buffer(1)]], uint2 id [[thread_position_in_grid]]) {
    uint seed = id.x * 1973u + id.y * 9277u + uint(u.sample) * 26699u + 1u; pcg(seed); pcg(seed);
    float2 px = (float2(id) + float2(rnd(seed), rnd(seed)) - 0.5 * float2(u.size)) / float(u.size.y) * 2; px.y = -px.y;
    float dist = u.center.w; float3 ro = float3(0, 0, dist), rd = normalize(float3(px * u.fov, -dist));
    ro = ry(rx(ro, -u.pitch), -u.yaw); rd = ry(rx(rd, -u.pitch), -u.yaw); ro += u.center.xyz;
    float3 through = 1, light = 0; float alpha = 0; float3 p; H h;
    float3 key = ry(rx(normalize(float3(-0.55, 0.85, 0.75)), -u.pitch), -u.yaw);
    // Studio lights stay fixed to the camera, so every render is lit from the same side
    #define CAM(v) rx(ry(v, u.yaw), u.pitch)
    if (march(ro, rd, 40, u.scene, u.pose, p, h)) {
        alpha = 1;
        for (int bounce = 0; bounce < 4; bounce++) {
            if (h.rough < -0.5) { light += through * h.c * 0.95; break; }
            float3 n = normal(p, u.scene, u.pose); if (dot(n, rd) > 0) n = -n;
            float3 o = p + n * 0.004; float f0 = 0.04, fr = f0 + (1 - f0) * pow(1 - max(0.0, dot(n, -rd)), 5.0);
            fr *= mix(1.0, 0.25, h.rough);
            bool mirror = h.metal > rnd(seed) || rnd(seed) < fr;
            if (mirror) {
                if (h.metal > 0.5) through *= h.c;
                float3 r = reflect(rd, n); rd = normalize(mix(r, around(n, seed), h.rough * h.rough * 1.6));
                if (dot(rd, n) <= 0) rd = around(n, seed);
            } else {
                through *= h.c;
                // The softbox, sampled directly for clean soft shadows
                float3 l = normalize(key + 0.24 * (float3(rnd(seed), rnd(seed), rnd(seed)) * 2 - 1));
                float wrap = max(0.0, (dot(n, l) + 0.12) / 1.12); float3 hp; H hh;
                if (wrap > 0 && !march(o, l, 14, u.scene, u.pose, hp, hh)) light += through * 1.05 * wrap * float3(1.0, 0.97, 0.92);
                rd = around(n, seed);
            }
            float3 np;
            if (!march(o, rd, 14, u.scene, u.pose, np, h)) { light += through * studio(CAM(rd), mirror) * (mirror ? 1.0 : 0.72); break; }
            p = np;
        }
        light = min(light, 2.2);
    }
    out[id.y * uint(u.size.x) + id.x] += float4(light * alpha, alpha);
}
