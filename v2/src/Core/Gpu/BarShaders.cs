using KernelAutomata.Core.Output;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// The shader behind <see cref="BarPainter"/>. Lengths are in cells; x points right and y down as in the flat picture, and z up
/// from the plane.
/// </summary>
internal static class BarShaders
{
    public static string Paint(int channels, BarShape shape) => $$"""
        #version 450
        {{Canvas.Header}}
        layout(binding = 0) uniform sampler2D first;
        layout(binding = 1) uniform sampler2D second;
        layout(binding = 2) uniform sampler2D tops;
        layout(binding = 3) uniform sampler2D inks;
        layout(binding = 4) uniform sampler2D relief;
        uniform vec3 eye, ahead, right, over, background;
        uniform vec3 eyeMoves, aheadMoves, rightMoves, overMoves; // while the shutter is open
        uniform vec2 world, middle;
        uniform float lens, high, haze, light, levels, fog, lines, ruled, focus, aperture;
        const int CHANNELS = {{channels}};
        const vec3 LAMP = normalize(vec3(-0.55, -0.45, 0.62)); // towards the lamp
        // Bars stand without gaps, because otherwise one could look between the rows up to the horizon. A groove is drawn instead.
        const float GROOVE = {{(shape == BarShape.Square ? "0.05" : "0.0")}};

        struct Hit { float t; vec3 normal; vec2 cell; float top; };

        // the colour of the flat picture, with every value multiplied by a share
        vec3 ink(vec2 place, float level, float share) {
            vec4 a = textureLod(first, place / world, level) * share;
            {{(channels > 4 ? "vec4 b = textureLod(second, place / world, level) * share;" : "")}}
            vec3 rest = vec3(1.0);
            {{string.Concat(Enumerable.Range(0, channels).Select(c => $"rest *= textureLod(inks, vec2(clamp({(c < 4 ? $"a[{c}]" : $"b[{c - 4}]")}, 0.0, 1.0) * 1023.0 / 1024.0 + 0.5 / 1024.0, {c}.5 / 8.0), 0.0).rgb; "))}}
            return light > 0.5 ? background * rest : 1.0 - (1.0 - background) * rest;
        }
        float top(vec2 cell, int level) { return texelFetch(tops, ivec2(mod(cell, world / exp2(float(level)))), level).r * high; }

        """ + shape switch
    {
        BarShape.Square => Square,
        BarShape.Round => Round,
        BarShape.Smooth => Smooth,
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    } + Look + Canvas.Main;

    private const string Square = """
        const bool SURFACE = false;
        bool meets(vec3 o, vec3 d, float from, float to, vec2 cell, float size, float height, out Hit hit) {
            vec3 a = (vec3(cell * size, -1.0) - o) / d, b = (vec3((cell + 1.0) * size, height) - o) / d;
            vec3 low = min(a, b), last = max(a, b);
            float t = max(low.x, max(low.y, low.z));
            if (t < from - 1e-3 || t >= min(last.x, min(last.y, last.z))) return false;
            vec3 side = t == low.x ? vec3(1, 0, 0) : t == low.y ? vec3(0, 1, 0) : vec3(0, 0, 1);
            hit = Hit(t, -sign(d) * side, cell, height);
            return true;
        }

        """;

    private const string Round = """
        const bool SURFACE = false;
        bool meets(vec3 o, vec3 d, float from, float to, vec2 cell, float size, float height, out Hit hit) {
            float radius = 0.5 * size;
            vec2 center = (cell + 0.5) * size, p = o.xy - center;
            float a = dot(d.xy, d.xy), b = dot(p, d.xy), h = b * b - a * (dot(p, p) - radius * radius);
            if (h <= 0.0) return false;
            float side = (-b - sqrt(h)) / a, last = (-b + sqrt(h)) / a, lid = (height - o.z) / d.z;
            float t = d.z < 0.0 ? max(side, lid) : side;
            if (t < from - 1e-3 || t >= last || o.z + d.z * t > height + 1e-3) return false;
            vec3 n = t > side ? vec3(0, 0, 1) : vec3((p + d.xy * t) / radius, 0.0);
            hit = Hit(t, n, cell, height);
            return true;
        }

        """;

    // One surface over all cells, made of cubic splines: neither its slope nor its curvature jumps anywhere, so that no ripples
    // appear on steep walls. A cell reaches two cells far, which the tops already take into account.
    private const string Smooth = """
        const bool SURFACE = true;
        float ground(vec2 p) {
            vec2 q = p - 0.5, c = floor(q), f = q - c, g = 1.0 - f;
            vec2 a = g * g * g / 6.0, b = (4.0 - 6.0 * f * f + 3.0 * f * f * f) / 6.0, e = f * f * f / 6.0, low = a + b;
            // four mixed reads instead of sixteen single ones
            vec2 one = (c - 0.5 + b / low) / world, two = (c + 1.5 + e / (1.0 - low)) / world;
            return high * mix(mix(textureLod(relief, two, 0.0).r, textureLod(relief, vec2(one.x, two.y), 0.0).r, low.x),
                mix(textureLod(relief, vec2(two.x, one.y), 0.0).r, textureLod(relief, one, 0.0).r, low.x), low.y);
        }
        // the slope exactly; mixed reads are too coarse for it
        vec2 rise(vec2 p) {
            vec2 q = p - 0.5, c = floor(q), f = q - c, g = 1.0 - f;
            mat4x2 w = mat4x2(g * g * g / 6.0, (4.0 - 6.0 * f * f + 3.0 * f * f * f) / 6.0, (4.0 - 6.0 * g * g + 3.0 * g * g * g) / 6.0, f * f * f / 6.0);
            mat4x2 d = mat4x2(-0.5 * g * g, 1.5 * f * f - 2.0 * f, 2.0 * g - 1.5 * g * g, 0.5 * f * f);
            vec2 sum = vec2(0.0);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    sum += texelFetch(relief, ivec2(mod(c + vec2(x - 1, y - 1), world)), 0).r * vec2(d[x].x * w[y].y, w[x].x * d[y].y);
            return high * sum;
        }
        bool meets(vec3 o, vec3 d, float from, float to, vec2 cell, float size, float height, out Hit hit) {
            const int STEPS = 4;
            float before = from;
            for (int i = 1; i <= STEPS; i++) {
                float t = mix(from, to, float(i) / float(STEPS));
                vec3 p = o + d * t;
                if (p.z < ground(p.xy)) {
                    for (int k = 0; k < 6; k++) {
                        float middle = 0.5 * (before + t);
                        vec3 q = o + d * middle;
                        if (q.z < ground(q.xy)) t = middle; else before = middle;
                    }
                    p = o + d * t;
                    float g = ground(p.xy);
                    if (g < 0.004 * high) return false; // the floor
                    hit = Hit(t, normalize(vec3(-rise(p.xy), 1.0)), p.xy, g);
                    return true;
                }
                before = t;
            }
            return false;
        }

        """;

    private const string Look = """
        // Follows a ray over the plane. It looks at large blocks first and jumps over those that lie below it.
        bool follow(vec3 o, vec3 d, float far, float blur, out Hit hit) {
            d += vec3(equal(d, vec3(0.0))) * 1e-6;
            float t = 0.0, last = far;
            if (o.z > high) {
                if (d.z >= 0.0) return false;
                t = (high - o.z) / d.z;
            }
            last = min(last, d.z < 0.0 ? -o.z / d.z : (high - o.z) / d.z);
            int level = min(3, int(levels));
            for (int i = 0; i < 600 && t < last; i++) {
                float size = exp2(float(level)), tiny = 1e-4 + 2e-7 * t;
                vec2 block = floor((o.xy + d.xy * (t + tiny)) / size);
                vec2 way = ((block + step(0.0, d.xy)) * size - o.xy) / d.xy;
                float leave = max(min(way.x, way.y), t + tiny), end = min(leave, last);
                float height = top(block, level);
                if (height < 0.004 * high || min(o.z + d.z * t, o.z + d.z * end) >= height) {
                    t = leave;
                    level = min(level + 1, int(levels));
                } else if (level > 0) level--;
                else {
                    if (meets(o, d, t, end, block, 1.0, height, hit)) return true;
                    t = leave;
                }
            }
            return false;
        }

        // the sky at the horizon, where the plane ends
        vec3 horizon() { return light > 0.5 ? background * 0.97 : background + vec3(0.040, 0.048, 0.066); }
        vec3 sky(vec3 ray) { return mix(horizon(), background * (light > 0.5 ? 1.0 : 0.6), smoothstep(0.0, 0.5, ray.z)); }

        // how much of the sky is open above a place
        float open(vec3 p) {
            float hidden = 0.0;
            for (int level = 1; level < 5 && level <= int(levels); level++) {
                float around = 1.0 - exp(-1.6 * dot(textureLod(first, p.xy / world, float(level)) + (CHANNELS > 4 ? textureLod(second, p.xy / world, float(level)) : vec4(0.0)), vec4(1.0)));
                hidden += clamp((around * high - p.z) / exp2(float(level)), 0.0, 1.0) * 0.4;
            }
            return exp(-hidden);
        }

        // How much of a pixel the lines of the grid cover, t away from the camera. Lines thinner than a pixel become fainter instead.
        float grid(vec2 p, vec3 ray, float t, float blur) {
            if (lines <= 0.0) return 0.0;
            float thin = 0.012 * lines;
            vec2 wide = blur * t * max(vec2(1.0), abs(ray.xy) / max(abs(ray.z), 0.02)), off = abs(fract(p / lines + 0.5) - 0.5) * lines;
            vec2 cover = thin / max(vec2(thin), 0.5 * wide) * (1.0 - smoothstep(vec2(thin), thin + wide, off));
            return ruled * max(cover.x, cover.y);
        }
        const vec3 LINE = vec3(0.10, 0.12, 0.165);
        // very bright places keep their colour instead of turning white
        vec3 bounded(vec3 c) {
            float most = max(c.r, max(c.g, c.b));
            return most > 0.8 ? c * (1.0 - 0.2 * exp(-(most - 0.8) / 0.2)) / most : c;
        }

        vec3 color(Hit hit, vec3 o, vec3 ray, float blur) {
            vec3 p = o + ray * hit.t;
            vec2 place = SURFACE ? hit.cell : hit.cell + 0.5;
            float share = clamp(p.z / hit.top, 0.0, 1.0), level = clamp(log2(blur * hit.t), 0.0, 4.0);
            vec3 own = ink(place, level, SURFACE ? 1.0 : share);
            Hit other;
            float lit = follow(p + hit.normal * (SURFACE ? 0.08 : 0.01), LAMP, 12.0 * high, blur, other) ? 0.0 : 1.0;
            float bright = 0.42 * mix(0.35, 1.0, open(p)) + 0.75 * lit * max(dot(hit.normal, LAMP), 0.0);
            float shine = lit * pow(max(dot(hit.normal, normalize(LAMP - ray)), 0.0), 30.0);
            if (GROOVE > 0.0) {
                vec2 border = abs(fract(p.xy) - 0.5) * (1.0 - abs(hit.normal.xy)); // 0.5 on an edge between two bars
                float wide = 0.5 * blur * hit.t / max(abs(dot(ray, hit.normal)), 0.1); // of a pixel on this face
                float line = smoothstep(0.5 - GROOVE - wide, 0.5 - GROOVE + wide, max(border.x, border.y));
                bright *= 1.0 - 0.45 * line * (1.0 - smoothstep(0.1, 0.5, wide));
            }
            // the lines of the plane climb over a surface and show its shape
            float line = SURFACE ? 0.6 * hit.normal.z * grid(p.xy, ray, hit.t, blur) : 0.0;
            // on a dark background matter also shines by itself
            return light > 0.5 ? own * (0.62 + 0.80 * bright) + 0.10 * shine - line * LINE : bounded(own * (0.28 + 0.85 * bright) + 0.22 * shine * own + line * LINE);
        }

        // the polished floor at a place, seen along a ray that is t long
        vec3 plane(vec3 p, vec3 ray, float t, float blur) {
            Hit other;
            float lit = follow(p + vec3(0, 0, 0.01), LAMP, 12.0 * high, blur, other) ? 0.0 : 1.0;
            vec3 tile = light > 0.5 ? background * (0.80 + 0.12 * lit + 0.08 * open(p)) : background + vec3(0.020, 0.024, 0.033) * (0.4 + 0.6 * lit) * open(p);
            tile += (light > 0.5 ? -1.0 : 1.0) * grid(p.xy, ray, t, blur) * LINE;
            vec3 up = vec3(ray.xy, -ray.z);
            float mirror = 0.05 + 0.40 * pow(1.0 - up.z, 5.0);
            vec3 image = follow(p, up, 6.0 * haze, blur, other) ? color(other, p, up, blur) : sky(up);
            return mix(tile, image, mirror);
        }

        vec3 look(vec2 at) {
            vec2 place = (at - 0.5 * size) / (0.5 * size.y);
            vec3 r = right + moment * rightMoves, o = over + moment * overMoves;
            vec3 way = ahead + moment * aheadMoves + lens * (place.x * r - place.y * o), shift = aperture * (opening.x * r + opening.y * o), from = eye + moment * eyeMoves + shift;
            vec3 ray = normalize(way - shift / focus); // all rays of a pixel meet at the distance that is in focus
            float blur = 2.0 * lens / size.y; // width of a pixel at distance 1
            const float NOWHERE = 1e5;
            float far = min(ray.z < 0.0 ? -from.z / ray.z : NOWHERE, 4.0 * haze);
            Hit hit;
            float t = far;
            vec3 seen;
            if (follow(from, ray, far, blur, hit)) {
                t = hit.t;
                seen = color(hit, from, ray, blur);
                // a very thin layer lets the floor through, or its edge would show around every faint trail
                float thick = SURFACE ? smoothstep(0.004, 0.02, hit.top / high) : 1.0;
                if (thick < 1.0) seen = mix(plane(vec3((from + ray * t).xy, hit.top + 0.01), ray, t, blur), seen, thick);
            } else if (ray.z < 0.0 && far < 4.0 * haze) {
                seen = plane(from + ray * far, ray, far, blur);
            } else return sky(ray);
            float clear = exp(-pow(t / haze, 2.0) * 1.2);
            if (fog > 0.0) clear *= 1.0 - smoothstep(0.35 * fog, fog, length((from + ray * t).xy - middle));
            return mix(horizon(), seen, clear);
        }

        """;
}
