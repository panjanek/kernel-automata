using System.Globalization;
using System.Text;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Generates a Stockham FFT that runs inside one workgroup. The lines live in the shared array S, line l at
/// S[l * n .. l * n + n - 1]. The workgroup has n / 8 invocations, each doing 8 points per stage.
/// </summary>
internal static class FftGlsl
{
    public const string Helpers = """
        vec2 cmul(vec2 a, vec2 b) { return vec2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x); }
        vec2 conjugate(vec2 a) { return vec2(a.x, -a.y); }
        vec2 timesI(vec2 a) { return vec2(-a.y, a.x); }
        void sync() { memoryBarrierShared(); barrier(); }
        void radix4(inout vec2 a, inout vec2 b, inout vec2 c, inout vec2 d, float dir) {
            vec2 s0 = a + c, s1 = a - c, s2 = b + d, s3 = dir * timesI(b - d);
            a = s0 + s2; b = s1 + s3; c = s0 - s2; d = s1 - s3;
        }
        void radix8(inout vec2 v[8], float dir) {
            radix4(v[0], v[2], v[4], v[6], dir);
            radix4(v[1], v[3], v[5], v[7], dir);
            const float h = 0.70710678118654752;
            vec2 o1 = cmul(v[3], vec2(h, dir * h)), o2 = dir * timesI(v[5]), o3 = cmul(v[7], vec2(-h, dir * h));
            vec2 e0 = v[0], e1 = v[2], e2 = v[4], e3 = v[6], o0 = v[1];
            v[0] = e0 + o0; v[1] = e1 + o1; v[2] = e2 + o2; v[3] = e3 + o3;
            v[4] = e0 - o0; v[5] = e1 - o1; v[6] = e2 - o2; v[7] = e3 - o3;
        }
        """;

    /// <summary>A function transforming the given lines of S in place; it ends with a barrier.</summary>
    /// <param name="first">When invocations work on different sets of lines: an expression for the first line of the set.</param>
    public static string Function(string name, int n, bool inverse, int[] lines, string? first = null)
    {
        string start = first == null ? $"lines[k] * {n}" : $"({first} + lines[k]) * {n}";
        string dir = inverse ? "1.0" : "-1.0";
        int invocations = n / 8;
        var code = new StringBuilder();
        code.AppendLine($"void {name}(int id) {{");
        code.AppendLine($"  const int lines[{lines.Length}] = int[]({string.Join(", ", lines)});");
        code.AppendLine($"  vec2 t[{lines.Length * 8}]; vec2 v[8]; vec2 w1, w; int j; float angle;");

        int done = 1;
        foreach (int radix in Radices(n))
        {
            int blocks = 8 / radix;
            code.AppendLine($"  for (int k = 0; k < {lines.Length}; k++) {{ int base = {start};");
            for (int b = 0; b < blocks; b++)
            {
                code.AppendLine($"    j = id + {b * invocations};");
                for (int r = 0; r < radix; r++)
                    code.AppendLine($"    v[{r}] = S[base + j + {r * (n / radix)}];");
                if (done > 1)
                {
                    string span = ((double)done * radix).ToString("0.0", CultureInfo.InvariantCulture);
                    code.AppendLine($"    angle = {dir} * 6.283185307179586 * float(j % {done}) / {span};");
                    code.AppendLine("    w1 = vec2(cos(angle), sin(angle)); w = w1; v[1] = cmul(v[1], w);");
                    for (int r = 2; r < radix; r++)
                        code.AppendLine($"    w = cmul(w, w1); v[{r}] = cmul(v[{r}], w);");
                }
                code.AppendLine(radix switch
                {
                    8 => $"    radix8(v, {dir});",
                    4 => $"    radix4(v[0], v[1], v[2], v[3], {dir});",
                    _ => "    w = v[0] - v[1]; v[0] += v[1]; v[1] = w;",
                });
                for (int r = 0; r < radix; r++)
                    code.AppendLine($"    t[k * 8 + {b * radix + r}] = v[{r}];");
            }
            code.AppendLine("  }");
            code.AppendLine("  sync();");
            code.AppendLine($"  for (int k = 0; k < {lines.Length}; k++) {{ int base = {start};");
            for (int b = 0; b < blocks; b++)
            {
                code.AppendLine($"    j = id + {b * invocations}; j = (j / {done}) * {done * radix} + (j % {done});");
                for (int r = 0; r < radix; r++)
                    code.AppendLine($"    S[base + j + {r * done}] = t[k * 8 + {b * radix + r}];");
            }
            code.AppendLine("  }");
            code.AppendLine("  sync();");
            done *= radix;
        }
        return code.AppendLine("}").ToString();
    }

    private static IEnumerable<int> Radices(int n)
    {
        int bits = int.Log2(n);
        while (bits >= 3 && bits != 4)
        {
            yield return 8;
            bits -= 3;
        }
        while (bits >= 2)
        {
            yield return 4;
            bits -= 2;
        }
        if (bits == 1)
            yield return 2;
    }
}
