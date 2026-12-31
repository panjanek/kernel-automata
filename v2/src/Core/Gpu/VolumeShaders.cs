using KernelAutomata.Core.Output;

namespace KernelAutomata.Core.Gpu;

/// <summary>The shaders behind <see cref="VolumePainter"/>. Lengths are in pixels of the state.</summary>
internal static class VolumeShaders
{
    public const int ShadeSteps = 256;

    /// <summary>The amount of light at the end of the table of shades; 1 is full light.</summary>
    public const float BrightestShade = 1.6f;

    private static string Scene(int channels) => $$"""
        #version 450
        layout(binding = 0) uniform sampler3D first;
        layout(binding = 1) uniform sampler3D second;
        layout(binding = 3) uniform sampler2D shades;
        uniform vec3 world, corner, extent, background;
        uniform float density, full, light, endless, alone;
        const int CHANNELS = {{channels}};
        const vec3 LAMP = normalize(vec3(-0.45, -0.8, -0.4)); // towards the lamp

        // how much of every channel is there, from 0 to 1 and a little more
        void matter(vec3 p, float level, out float m[CHANNELS]) {
            vec4 a = max(textureLod(first, p / world, level) / full, 0.0);
            {{(channels > 4 ? "vec4 b = max(textureLod(second, p / world, level) / full, 0.0);" : "")}}
            {{string.Concat(Enumerable.Range(0, channels).Select(c => $"m[{c}] = {(c < 4 ? $"a[{c}]" : $"b[{c - 4}]")}; "))}}
        }
        float amount(vec3 p, float level) {
            float m[CHANNELS], sum = 0.0;
            matter(p, level, m);
            for (int c = 0; c < CHANNELS; c++) sum += m[c];
            return sum;
        }
        // thin traces around a creature are not part of its body
        float opacity(float m) { return density * smoothstep(0.06, 0.55, m) * (0.35 + m); }

        """;

    public static string Shadow(int channels) => Scene(channels) + """
        layout(local_size_x = 4, local_size_y = 4, local_size_z = 4) in;
        layout(binding = 0, r16f) uniform writeonly image3D result;
        uniform float most; // so far from matter its shadow ends; 0: a shadow has no soft end
        void main() {
            ivec3 size = imageSize(result), at = ivec3(gl_GlobalInvocationID);
            if (any(greaterThanEqual(at, size))) return;
            vec3 p = (vec3(at) + 0.5) / vec3(size) * world;
            // matter outside of the drawn box throws no shadow
            vec3 inside = mod(p - corner, world) + corner;
            float passed = 0.0, step = max(1.5, max(extent.x, max(extent.y, extent.z)) / 48.0);
            float longest = most > 0.0 ? most : 40.0 * step;
            for (float t = step; t < longest; t += step) {
                vec3 q = inside + LAMP * t;
                if (alone > 0.5 && (any(lessThan(q, corner)) || any(greaterThan(q, corner + extent)))) break;
                passed += opacity(amount(q, 1.0)) * step * (most > 0.0 ? 1.0 - t / most : 1.0);
            }
            imageStore(result, at, vec4(exp(-0.55 * passed)));
        }
        """;

    /// <summary>
    /// march() goes along a ray and adds what it sees to color; passed is the share of the light behind that still gets through.
    /// </summary>
    public static string Paint(int channels, Material material) => Scene(channels) + Canvas.Header + Common + material switch
    {
        Material.Soft => Soft,
        Material.Solid => Field + Surface,
        Material.Layers => LayerField + Surface,
        Material.Glass => Field + Glass,
        Material.Glow => Glow,
        Material.Beads => Lattice + Beads,
        Material.Dots => Lattice + Dots,
        _ => throw new ArgumentOutOfRangeException(nameof(material)),
    } + Look + Canvas.Main;

    private const string Common = """
        layout(binding = 2) uniform sampler3D shadows;
        uniform vec3 ahead, right;
        uniform float frame, wires, grain, distance, lens, reach, fog, aperture;
        vec3 seat, sight; // where the present ray starts and where it goes

        // the mixed colour of the matter at p in this much light
        vec3 shade(vec3 p, float bright) {
            float m[CHANNELS], total = 1e-5;
            matter(p, 0.0, m);
            vec3 sum = vec3(0.0);
            for (int c = 0; c < CHANNELS; c++) {
                float along = clamp(bright / 1.6, 0.0, 1.0) * 255.0 / 256.0 + 0.5 / 256.0;
                sum += m[c] * textureLod(shades, vec2(along, (float(c) + 0.5) / 8.0), 0.0).rgb;
                total += m[c];
            }
            return sum / total;
        }
        vec3 slope(vec3 p) {
            return vec3(amount(p + vec3(1, 0, 0), 0.0) - amount(p - vec3(1, 0, 0), 0.0), amount(p + vec3(0, 1, 0), 0.0) - amount(p - vec3(0, 1, 0), 0.0),
                amount(p + vec3(0, 0, 1), 0.0) - amount(p - vec3(0, 0, 1), 0.0));
        }
        // A little different in every pixel. Rays that all look at the same distances would draw rings.
        float start(vec2 at) { return fract(52.9829189 * fract(dot(floor(at), vec2(0.06711056, 0.00583715)))); }
        // how far the ray can jump over an empty block of 8 x 8 x 8, or 0
        float jump(vec3 p, vec3 ray) {
            if (amount(p, 3.0) > 1e-4) return 0.0;
            vec3 way = ((floor(p / 8.0) + step(0.0, ray)) * 8.0 - p) / ray;
            return min(way.x, min(way.y, way.z)) + 0.01;
        }
        // among endless copies: things fade with the distance, and what is right in front of the camera does not block the view
        float clear(float t) { return endless < 0.5 ? 1.0 : 1.0 - smoothstep(0.3, 1.0, t / reach); }
        float present(float t) {
            if (endless < 0.5) return 1.0;
            float near = smoothstep(0.45, 0.80, t / distance);
            return fog > 0.0 ? near * (1.0 - smoothstep(0.55, 1.0, length(seat + sight * t - corner - 0.5 * extent) / fog)) : near;
        }

        // what matter that shines by itself adds; on a light background, what it takes away
        vec3 ray_color(vec3 p, float m) { return light > 0.5 ? 1.02 - shade(p, 1.0) : 1.25 * pow(shade(p, 0.35 + 0.45 * m), vec3(1.5)); }
        void shine(vec3 sum, inout vec3 color, inout vec3 passed) {
            if (light > 0.5) passed *= exp(-1.3 * sum);
            else {
                // one factor for all three colours, so that bright places do not turn white
                float most = max(sum.r, max(sum.g, sum.b));
                color += sum * (most > 1e-5 ? (1.0 - exp(-most)) / most : 0.0) + 0.12 * (1.0 - exp(-0.25 * sum));
                passed *= exp(-0.5 * most);
            }
        }

        // light on a closed surface at p with the direction n
        vec3 surface(vec3 p, vec3 n, vec3 ray, float gloss) {
            float hidden = 0.0;
            for (float d = 2.0; d < 20.0; d *= 2.0) hidden += min(amount(p + n * d, log2(d)), 1.0) * 0.45;
            float open = exp(-1.3 * hidden), lit = texture(shadows, (p + 2.0 * n) / world).r;
            float facing = max(dot(-ray, n), 0.0);
            float bright = (0.20 + 0.12 * (1.0 - n.y)) * open + 0.95 * lit * max(dot(n, LAMP), 0.0) + 0.22 * open * pow(1.0 - facing, 3.0);
            float shine = lit * pow(max(dot(n, normalize(LAMP - ray)), 0.0), 60.0) * gloss;
            return shade(p - n, bright) + shine;
        }

        """;

    private const string Soft = """
        void march(vec2 at, vec3 eye, vec3 ray, float near, float far, vec3 back, inout vec3 color, inout vec3 passed) {
            const float STEP = 0.5;
            float t = near + start(at) * STEP;
            for (int i = 0; i < 3000 && t < far && passed.x > 0.01; i++, t += STEP) {
                vec3 p = eye + ray * t;
                float m = amount(p, 0.0);
                if (m < 0.06) { t += jump(p, ray); continue; }
                float thickness = opacity(m) * STEP * present(t);
                vec3 steepest = slope(p);
                float steep = length(steepest);
                vec3 normal = steep > 1e-5 ? -steepest / steep : -ray;
                float facing = abs(dot(normal, ray)), skin = clamp(4.0 * steep, 0.0, 1.0);
                thickness *= 1.0 + 1.5 * skin * (1.0 - facing) * (1.0 - facing); // skins seen edge-on
                float lit = texture(shadows, p / world).r, crowded = smoothstep(0.0, 0.9, amount(p, 3.0));
                float diffuse = mix(0.6, 0.5 + 0.5 * dot(normal, LAMP), skin);
                float shine = skin * lit * pow(max(dot(normal, normalize(LAMP - ray)), 0.0), 40.0);
                vec3 seen = shade(p, 0.24 * (1.0 - 0.6 * crowded) + 1.05 * lit * diffuse + 0.25 * pow(1.0 - facing, 3.0) * skin) + 0.35 * shine;
                float share = 1.0 - exp(-thickness);
                color += passed * share * mix(back, seen, clear(t));
                passed *= 1.0 - share;
            }
        }

        """;

    private const string Field = """
        const float STEP = 0.5, EDGE = 0.35;
        float field(vec3 p) { return amount(p, 0.0); }
        vec3 outwards(vec3 p) { return -slope(p); }

        """;

    private const string LayerField = """
        const float STEP = 0.25, EDGE = 0.35;
        float plate(vec3 p) { return min(1.0, 4.0 * (0.55 - abs(fract(p.y / (3.0 * grain)) - 0.5) * 2.0) * grain); }
        float field(vec3 p) { return amount(p, 0.0) * clamp(plate(p), 0.0, 1.0); }
        vec3 outwards(vec3 p) {
            const vec2 D = vec2(0.3, 0.0);
            return vec3(field(p - D.xyy) - field(p + D.xyy), field(p - D.yxy) - field(p + D.yxy), field(p - D.yyx) - field(p + D.yyx));
        }

        """;

    private const string Surface = """
        void march(vec2 at, vec3 eye, vec3 ray, float near, float far, vec3 back, inout vec3 color, inout vec3 passed) {
            float t = near + 0.01;
            for (int i = 0; i < 6000 && t < far; i++, t += STEP) {
                vec3 p = eye + ray * t;
                if (field(p) < EDGE) { t += jump(p, ray); continue; }
                bool cut = i == 0; // the box cuts through a body
                if (!cut) {
                    float outside = t - STEP, inside = t;
                    for (int k = 0; k < 6; k++) {
                        float middle = 0.5 * (outside + inside);
                        if (field(eye + ray * middle) < EDGE) outside = middle; else inside = middle;
                    }
                    t = inside;
                    p = eye + ray * t;
                }
                vec3 n = cut ? vec3(0.0) : outwards(p);
                vec3 seen = length(n) < 1e-5 ? shade(p, 0.75) : surface(p, normalize(n), ray, 0.45);
                float share = present(t);
                color += passed * share * mix(back, seen, clear(t));
                passed *= 1.0 - share;
                if (share > 0.99) return;
                t += 1.0;
            }
        }

        """;

    private const string Glass = """
        // a dim room with one large window
        vec3 room(vec3 d) {
            float window = smoothstep(0.80, 0.90, dot(d, LAMP)), sky = smoothstep(-0.3, 1.0, -d.y), strip = smoothstep(0.90, 0.97, dot(d, normalize(vec3(0.9, -0.2, -0.5))));
            return light > 0.5 ? mix(background * 0.75, vec3(1.0), 0.5 * sky + 0.5 * window) : vec3(0.04, 0.05, 0.07) + vec3(0.35, 0.42, 0.52) * sky + 2.2 * window + 0.8 * strip;
        }
        void march(vec2 at, vec3 eye, vec3 ray, float near, float far, vec3 back, inout vec3 color, inout vec3 passed) {
            float t = near + 0.01;
            bool within = field(eye + ray * t) > EDGE;
            for (int i = 0; i < 4000 && t < far && passed.y > 0.01; i++, t += STEP) {
                vec3 p = eye + ray * t;
                float m = field(p);
                if (m < 0.02) { t += jump(p, ray); within = false; continue; }
                if ((m > EDGE) != within) {
                    within = !within;
                    float a = t - STEP, b = t;
                    for (int k = 0; k < 5; k++) {
                        float middle = 0.5 * (a + b);
                        if ((field(eye + ray * middle) > EDGE) != within) a = middle; else b = middle;
                    }
                    vec3 q = eye + ray * b, n = normalize(outwards(q) + 1e-6);
                    float facing = abs(dot(n, ray)), mirror = (0.10 + 0.80 * pow(1.0 - facing, 2.5)) * present(t);
                    vec3 seen = room(reflect(ray, dot(n, ray) > 0.0 ? -n : n)) + shade(q - n, 0.9) * 0.4;
                    color += passed * mirror * mix(back, seen, clear(t));
                    passed *= 1.0 - mirror;
                }
                if (m > 0.2) {
                    // deep matter holds back the other colours and shines a little in its own
                    vec3 own = shade(p, 0.80);
                    float share = 1.0 - exp(-density * 0.22 * m * m * STEP * present(t));
                    color += passed * share * mix(back, own * (0.40 + 0.75 * texture(shadows, p / world).r), clear(t));
                    passed *= exp(-density * 0.30 * m * STEP * present(t) * (1.02 - own));
                }
            }
        }

        """;

    private const string Glow = """
        void march(vec2 at, vec3 eye, vec3 ray, float near, float far, vec3 back, inout vec3 color, inout vec3 passed) {
            const float STEP = 0.7;
            vec3 sum = vec3(0.0);
            float t = near + start(at) * STEP;
            for (int i = 0; i < 3000 && t < far; i++, t += STEP) {
                vec3 p = eye + ray * t;
                float m = amount(p, 0.0);
                if (m < 0.01) { t += jump(p, ray); continue; }
                sum += density * 0.22 * STEP * m * m * present(t) * clear(t) * ray_color(p, m);
            }
            shine(sum, color, passed);
        }

        """;

    // goes from cell to cell of a lattice; every cell holds one ball or one speck
    private const string Lattice = """
        uint scramble(uint v) { v = v * 747796405u + 2891336453u; v = ((v >> ((v >> 28u) + 4u)) ^ v) * 277803737u; return (v >> 22u) ^ v; }
        vec3 chance(ivec3 cell) { // the same in every copy of the world
            uvec3 c = uvec3(mod(vec3(cell), round(world / grain)));
            uint a = scramble(c.x + scramble(c.y + scramble(c.z))), b = scramble(a), d = scramble(b);
            return vec3(a, b, d) / 4294967295.0;
        }

        """;

    private const string Beads = """
        void march(vec2 at, vec3 eye, vec3 ray, float near, float far, vec3 back, inout vec3 color, inout vec3 passed) {
            float t = near + 1e-3;
            for (int i = 0; i < 3000 && t < far; i++) {
                vec3 p = eye + ray * t;
                float over = jump(p, ray);
                if (over > 0.0) { t += over; continue; }
                vec3 cell = floor(p / grain), center = (cell + 0.5) * grain;
                float m = amount(center, max(log2(grain), 0.0)), radius = 0.5 * grain * pow(smoothstep(0.08, 0.75, m), 0.4);
                vec3 way = ((cell + step(0.0, ray)) * grain - eye) / ray;
                float leave = min(way.x, min(way.y, way.z));
                if (radius > 0.05 * grain) {
                    vec3 from = eye - center;
                    float b = dot(from, ray), h = b * b - dot(from, from) + radius * radius;
                    float hit = -b - sqrt(max(h, 0.0));
                    if (h > 0.0 && hit > near) {
                        vec3 q = eye + ray * hit, n = (q - center) / radius, away = -slope(center);
                        float hidden = 0.0;
                        vec3 up = length(away) > 1e-4 ? normalize(away) : n;
                        for (float d = 2.0; d < 20.0; d *= 2.0) hidden += min(amount(center + (up + n) * 0.5 * d, log2(d)), 1.0) * 0.45;
                        float open = exp(-1.1 * hidden), lit = texture(shadows, (center + 2.0 * up) / world).r;
                        float bright = 0.30 * open + 0.95 * lit * max(dot(n, LAMP), 0.0) + 0.15 * open * pow(1.0 - max(dot(n, -ray), 0.0), 3.0);
                        vec3 seen = shade(center, bright) + 0.35 * lit * pow(max(dot(n, normalize(LAMP - ray)), 0.0), 40.0);
                        float share = present(hit);
                        color += passed * share * mix(back, seen, clear(hit));
                        passed *= 1.0 - share;
                        if (share > 0.99) return;
                    }
                }
                t = max(leave, t) + 1e-3;
            }
        }

        """;

    private const string Dots = """
        void march(vec2 at, vec3 eye, vec3 ray, float near, float far, vec3 back, inout vec3 color, inout vec3 passed) {
            const float SIZE = 0.22;
            vec3 sum = vec3(0.0);
            float t = near + 1e-3;
            for (int i = 0; i < 3000 && t < far; i++) {
                vec3 p = eye + ray * t;
                float over = jump(p, ray);
                if (over > 0.0) { t += over; continue; }
                vec3 cell = floor(p / grain), way = ((cell + step(0.0, ray)) * grain - eye) / ray;
                vec3 center = (cell + SIZE + (1.0 - 2.0 * SIZE) * chance(ivec3(cell))) * grain;
                float m = amount(center, 0.0);
                if (m > 0.03) {
                    vec3 from = eye - center;
                    float b = dot(from, ray), off = (dot(from, from) - b * b) / (SIZE * SIZE * grain * grain);
                    if (off < 1.0) {
                        sum += density * 3.2 * m * m * (1.0 - off) * (1.0 - off) * present(t) * clear(t) * ray_color(center, m);
                    }
                }
                t = max(min(way.x, min(way.y, way.z)), t) + 1e-3;
            }
            shine(sum, color, passed);
        }

        """;

    private const string Look = """
        // distance to the nearest edge of the box, for a point on its surface
        float edge(vec3 p) {
            vec3 d = min(p - corner, corner + extent - p);
            float low = min(d.x, min(d.y, d.z)), high = max(d.x, max(d.y, d.z));
            return d.x + d.y + d.z - low - high;
        }
        vec3 look(vec2 at) {
            vec3 middle = corner + 0.5 * extent, down = cross(ahead, right), eye = middle - ahead * distance;
            vec2 place = (at - 0.5 * size) / (0.5 * min(size.x, size.y));
            vec3 way = ahead + lens * (place.x * right + place.y * down), shift = aperture * (opening.x * right + opening.y * down);
            vec3 ray = normalize(way - shift / distance); // all rays of a pixel meet at the distance that is in focus
            eye += shift;
            seat = eye;
            sight = ray;
            float blur = 2.0 * lens / min(size.x, size.y); // width of a pixel at distance 1

            // a little light in the middle of the background gives depth
            float vignette = dot(place, place);
            vec3 back = light > 0.5 ? background * (1.0 - 0.10 * min(vignette, 2.0)) : background + vec3(0.030, 0.036, 0.050) * exp(-1.2 * vignette);

            vec3 a = (corner - eye) / ray, b = (corner + extent - eye) / ray;
            vec3 low = min(a, b), high = max(a, b);
            float near = max(max(low.x, max(low.y, low.z)), 0.0), far = min(high.x, min(high.y, high.z));
            if (endless > 0.5) { near = 0.0; far = reach; }
            if (fog > 0.0) { // nothing is visible outside of a ball
                vec3 off = eye - middle;
                float b = dot(off, ray), h = b * b - dot(off, off) + fog * fog;
                near = max(near, -b - sqrt(max(h, 0.0)));
                far = h > 0.0 ? min(far, -b + sqrt(h)) : near;
            }
            vec3 color = vec3(0.0), passed = vec3(1.0);
            // the edges are faint lines, or wires that are thicker where they are nearer
            bool wired = wires > 0.0;
            vec3 line = wired ? (light > 0.5 ? background * 0.45 : vec3(0.52)) : light > 0.5 ? background * 0.55 : vec3(0.30, 0.34, 0.42);
            if (near < far) {
                float thick = wired ? max(wires, 0.9 * blur * near) : 0.9 * blur * near;
                float front = frame * (wired ? 1.0 : 0.55) * (1.0 - smoothstep(thick - 0.4 * blur * near, thick + 0.6 * blur * near, edge(eye + ray * near)));
                color = line * front;
                passed = vec3(1.0 - front);
                march(at, eye, ray, near, far, back, color, passed);
                thick = wired ? max(wires, 0.9 * blur * far) : 0.9 * blur * far;
                float behind = frame * (wired ? 0.6 : 0.35) * (1.0 - smoothstep(thick - 0.4 * blur * far, thick + 0.6 * blur * far, edge(eye + ray * far)));
                color += passed * behind * line;
                passed *= 1.0 - behind;
            }
            return color + passed * back;
        }

        """;
}
