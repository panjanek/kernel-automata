using System.Text;
using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Shader sources for one simulation step.
///
/// Two real fields travel in one complex transform, so N inputs (channels and signals) need (N + 1) / 2 complex "lanes"
/// on the way in and P potentials need (P + 1) / 2 lanes on the way out. Lanes are interleaved in the work buffer Z.
///
/// Between steps Z holds the row transforms of the state. A step is
///   columns: forward FFT, mixing by the kernel spectra, inverse FFT
///   rows:    inverse FFT, growth, forward FFT
/// Each of these is one dispatch if its lines fit into shared memory; otherwise it is split into three. When matter flows,
/// <see cref="FlowShaders"/> take the place of growth.
/// </summary>
internal sealed class StepShaders(ModelStructure model, int width, int height)
{
    public int InputLanes { get; } = (model.Inputs + 1) / 2;

    public int OutputLanes { get; } = (model.Potentials + 1) / 2;

    public int Lanes => Math.Max(InputLanes, OutputLanes);

    public int MergedColumnBytes => 2 * Lanes * height * 8;

    public int MergedRowBytes => Lanes * width * 8;

    /// <summary>Largest shared memory needed when everything is split.</summary>
    public int MinimumBytes => Math.Max(width, height) * 8;

    // ---------- whole passes ----------

    /// <summary>Dispatch (width / 2, worlds, 1). Group g handles columns g and W - g, which are conjugate partners.</summary>
    public string MergedColumns()
    {
        int[] Both(int lanes) => [.. Enumerable.Range(0, lanes), .. Enumerable.Range(Lanes, lanes)];
        return Header(height / 8, 2 * Lanes * height) + MixFunction()
            + FftGlsl.Function("forward", height, false, Both(InputLanes))
            + FftGlsl.Function("inverse", height, true, Both(OutputLanes)) + $$"""
            void main() {
                int id = int(gl_LocalInvocationID.x), g = int(gl_WorkGroupID.x), world = int(gl_WorkGroupID.y);
                int columnA = g, columnB = g == 0 ? W / 2 : W - g;
                for (int b = 0; b < 8; b++) { int y = id + b * (H / 8);
                    for (int s = 0; s < IN; s++) { S[s * H + y] = Z[AT(world, columnA, y, s)]; S[(LANES + s) * H + y] = Z[AT(world, columnB, y, s)]; } }
                sync();
                forward(id);

                vec2 resultA[8 * OUT], resultB[8 * OUT];
                vec2 z[IN], partner[IN], u[OUT], uPartner[OUT];
                for (int b = 0; b < 8; b++) { int ky = id + b * (H / 8), mirrored = (H - ky) % H;
                    if (g != 0) {
                        for (int s = 0; s < IN; s++) { z[s] = S[s * H + ky]; partner[s] = S[(LANES + s) * H + mirrored]; }
                        mixKernels(world, g, ky, z, partner, u, uPartner);
                        for (int s = 0; s < OUT; s++) { resultA[b * OUT + s] = u[s]; resultB[b * OUT + s] = uPartner[s]; }
                    } else { // columns 0 and W/2 are their own partners
                        for (int s = 0; s < IN; s++) { z[s] = S[s * H + ky]; partner[s] = S[s * H + mirrored]; }
                        mixKernels(world, 0, ky, z, partner, u, uPartner);
                        for (int s = 0; s < OUT; s++) resultA[b * OUT + s] = u[s];
                        for (int s = 0; s < IN; s++) { z[s] = S[(LANES + s) * H + ky]; partner[s] = S[(LANES + s) * H + mirrored]; }
                        mixKernels(world, W / 2, ky, z, partner, u, uPartner);
                        for (int s = 0; s < OUT; s++) resultB[b * OUT + s] = u[s];
                    } }
                sync();
                for (int b = 0; b < 8; b++) { int ky = id + b * (H / 8), other = g != 0 ? (H - ky) % H : ky;
                    for (int s = 0; s < OUT; s++) { S[s * H + ky] = resultA[b * OUT + s]; S[(LANES + s) * H + other] = resultB[b * OUT + s]; } }
                sync();
                inverse(id);
                for (int b = 0; b < 8; b++) { int y = id + b * (H / 8);
                    for (int s = 0; s < OUT; s++) { Z[AT(world, columnA, y, s)] = S[s * H + y]; Z[AT(world, columnB, y, s)] = S[(LANES + s) * H + y]; } }
            }
            """;
    }

    /// <summary>Dispatch (height, worlds, 1).</summary>
    public string MergedRows() =>
        Header(width / 8, Lanes * width) + Builtins.Glsl + "\n" + PackFunction(model) + GrowthFunction()
        + FftGlsl.Function("inverse", width, true, [.. Enumerable.Range(0, OutputLanes)])
        + FftGlsl.Function("forward", width, false, [.. Enumerable.Range(0, InputLanes)]) + $$"""
        void main() {
            int id = int(gl_LocalInvocationID.x), y = int(gl_WorkGroupID.x), world = int(gl_WorkGroupID.y);
            for (int b = 0; b < 8; b++) { int x = id + b * (W / 8);
                for (int s = 0; s < OUT; s++) S[s * W + x] = Z[AT(world, x, y, s)]; }
            sync();
            inverse(id);
            for (int b = 0; b < 8; b++) { int x = id + b * (W / 8);
                vec2 u[OUT], lanes[IN];
                for (int s = 0; s < OUT; s++) u[s] = S[s * W + x];
                grow(world, x, y, u, lanes);
                for (int s = 0; s < IN; s++) S[s * W + x] = lanes[s]; }
            sync();
            forward(id);
            for (int b = 0; b < 8; b++) { int x = id + b * (W / 8);
                for (int s = 0; s < IN; s++) Z[AT(world, x, y, s)] = S[s * W + x]; }
        }
        """;

    // ---------- split passes ----------

    /// <summary>One FFT over all rows or columns of one lane. Dispatch (number of lines, worlds, lanes).</summary>
    public string SingleFft(bool alongRows, bool inverse)
    {
        int n = alongRows ? width : height;
        string address = alongRows ? "AT(world, i, line, lane)" : "AT(world, line, i, lane)";
        return Header(n / 8, n) + FftGlsl.Function("transform", n, inverse, [0]) + $$"""
            void main() {
                int id = int(gl_LocalInvocationID.x), line = int(gl_WorkGroupID.x), world = int(gl_WorkGroupID.y), lane = int(gl_WorkGroupID.z);
                for (int b = 0; b < 8; b++) { int i = id + b * {{n / 8}}; S[i] = Z[{{address}}]; }
                sync();
                transform(id);
                for (int b = 0; b < 8; b++) { int i = id + b * {{n / 8}}; Z[{{address}}] = S[i]; }
            }
            """;
    }

    /// <summary>Dispatch (height / 64, width / 2 + 1, worlds).</summary>
    public string SeparateMix() => Header(64, 0) + MixFunction() + """
        void main() {
            int ky = int(gl_GlobalInvocationID.x), kx = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z);
            int kyMirrored = (H - ky) % H, kxMirrored = (W - kx) % W;
            if ((kx == 0 || kx == W / 2) && ky > H / 2) return; // done by its partner
            vec2 z[IN], partner[IN], u[OUT], uPartner[OUT];
            for (int s = 0; s < IN; s++) { z[s] = Z[AT(world, kx, ky, s)]; partner[s] = Z[AT(world, kxMirrored, kyMirrored, s)]; }
            mixKernels(world, kx, ky, z, partner, u, uPartner);
            for (int s = 0; s < OUT; s++) { Z[AT(world, kx, ky, s)] = u[s]; Z[AT(world, kxMirrored, kyMirrored, s)] = uPartner[s]; }
        }
        """;

    /// <summary>Dispatch (width / 64, height, worlds).</summary>
    public string SeparateGrowth() => Header(64, 0) + Builtins.Glsl + "\n" + PackFunction(model) + GrowthFunction() + """
        void main() {
            int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z);
            vec2 u[OUT], lanes[IN];
            for (int s = 0; s < OUT; s++) u[s] = Z[AT(world, x, y, s)];
            grow(world, x, y, u, lanes);
            for (int s = 0; s < IN; s++) Z[AT(world, x, y, s)] = lanes[s];
        }
        """;

    /// <summary>Copies the state into Z before the very first row transform. Dispatch (width / 64, height, worlds).</summary>
    public string Pack() => Header(64, 0) + Builtins.Glsl + "\n" + PackFunction(model) + """
        void main() {
            int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z);
            float a[C], g[max(CARRIED, 1)];
            vec2 lanes[IN];
            for (int c = 0; c < C; c++) a[c] = A[CELL(world, c, x, y)];
            g[0] = 0.0;
            for (int p = 0; p < CARRIED; p++) g[p] = A[CELL(world, C + p, x, y)];
            pack(world, a, g, lanes);
            for (int s = 0; s < IN; s++) Z[AT(world, x, y, s)] = lanes[s];
        }
        """;

    public int AttractionRowBytes => OutputLanes * width * 8;

    /// <summary>Inverse FFT of the rows, then growth and attraction for moving matter. Dispatch (height, worlds, 1).</summary>
    public string MergedAttraction(bool toState) =>
        Header(width / 8, OutputLanes * width) + Builtins.Glsl + "\n" + Flow!.AttractFunction(toState)
        + FftGlsl.Function("inverse", width, true, [.. Enumerable.Range(0, OutputLanes)]) + """
        void main() {
            int id = int(gl_LocalInvocationID.x), y = int(gl_WorkGroupID.x), world = int(gl_WorkGroupID.y);
            for (int b = 0; b < 8; b++) { int x = id + b * (W / 8);
                for (int s = 0; s < OUT; s++) S[s * W + x] = Z[AT(world, x, y, s)]; }
            sync();
            inverse(id);
            for (int b = 0; b < 8; b++) { int x = id + b * (W / 8);
                vec2 u[OUT];
                for (int s = 0; s < OUT; s++) u[s] = S[s * W + x];
                attract(world, x, y, u); }
        }
        """;

    /// <summary>Dispatch (width / 64, height, worlds).</summary>
    public string SeparateAttraction(bool toState) => Header(64, 0) + Builtins.Glsl + "\n" + Flow!.AttractFunction(toState) + """
        void main() {
            int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z);
            vec2 u[OUT];
            for (int s = 0; s < OUT; s++) u[s] = Z[AT(world, x, y, s)];
            attract(world, x, y, u);
        }
        """;

    /// <summary>Null when nothing flows.</summary>
    public FlowShaders? Flow { get; } = model.Flow == null ? null : new FlowShaders(model, model.Flow, invocations => Header(model, width, height, invocations, 0));

    /// <summary>Packs the sum of some channels into one byte per cell. Dispatch (width / 64, height, worlds).</summary>
    public string Matter(IEnumerable<int> channels) => Header(16, 0) + $$"""
        layout(std430, binding = 4) writeonly buffer MatterBuffer { uint M[]; };
        void main() {
            int word = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z);
            vec4 total = vec4(0.0);
            for (int i = 0; i < 4; i++)
                total[i] = {{string.Join(" + ", channels.Select(c => $"A[CELL(world, {c}, 4 * word + i, y)]"))}};
            M[(world * H + y) * (W / 4) + word] = packUnorm4x8(total);
        }
        """;

    // ---------- shared pieces ----------

    private string Header(int invocations, int sharedPoints) => Header(model, width, height, invocations, sharedPoints);

    private static string Header(ModelStructure model, int width, int height, int invocations, int sharedPoints)
    {
        int input = (model.Inputs + 1) / 2, output = (model.Potentials + 1) / 2;
        return $$"""
        #version 450
        layout(local_size_x = {{invocations}}) in;
        layout(std430, binding = 0) buffer StateBuffer { float A[]; };
        layout(std430, binding = 1) buffer WorkBuffer { vec2 Z[]; };
        layout(std430, binding = 2) readonly buffer KernelBuffer { float K[]; };
        layout(std430, binding = 3) readonly buffer ParamBuffer { float params[]; };
        const int W = {{width}}, H = {{height}}, C = {{model.Channels}}, CARRIED = {{model.Carried}}, P = {{model.Potentials}};
        const int IN = {{input}}, OUT = {{output}}, LANES = {{Math.Max(input, output)}};
        #define AT(world, x, y, lane) ((((world) * H + (y)) * W + (x)) * LANES + (lane))
        #define CELL(world, channel, x, y) ((((world) * {{model.Planes}} + (channel)) * H + (y)) * W + (x))
        #define PAR(i) params[world * {{model.Params}} + (i)]
        {{(sharedPoints > 0 ? $"shared vec2 S[{sharedPoints}];" : "")}}
        {{FftGlsl.Helpers}}

        """;
    }

    /// <summary>Limits that keep NaN visible instead of turning it into something plausible.</summary>
    public const string Limits = """
        float bounded(float v, float low, float high) { return (floatBitsToUint(v) & 0x7fffffffu) > 0x7f800000u ? v : clamp(v, low, high); }
        float limit(float v) { return bounded(v, 0.0, 1.0); }
        float positive(float v) { return bounded(v, 0.0, 1e30); }

        """;

    /// <summary>pack: what the kernels see of one cell, two numbers per lane.</summary>
    public static string PackFunction(ModelStructure model) => $$"""
        void pack(int world, float a[C], float g[max(CARRIED, 1)], out vec2 lanes[IN]) {
            float seen[2 * IN];
            seen[2 * IN - 1] = 0.0;
            for (int c = 0; c < C; c++) seen[c] = a[c];
        {{string.Join("\n", model.SignalGlsl.Select((s, i) => $"    seen[{model.Channels + i}] = {s};"))}}
            for (int s = 0; s < IN; s++) lanes[s] = vec2(seen[2 * s], seen[2 * s + 1]);
        }

        """;

    /// <summary>
    /// mixKernels: takes the packed spectrum at (kx, ky) and at its mirror frequency, separates the channels,
    /// applies the kernels and packs the potentials again for both frequencies.
    /// </summary>
    private string MixFunction()
    {
        var sums = new StringBuilder();
        foreach (var slot in model.Slots)
        {
            string term = slot.Kind switch
            {
                SpectrumKind.Real => $"K[k + {slot.Offset}] * F[{slot.Input}]",
                SpectrumKind.Imaginary => $"K[k + {slot.Offset}] * timesI(F[{slot.Input}])",
                _ => $"cmul(vec2(K[k + {slot.Offset}], K[k + {slot.Offset + 1}]), F[{slot.Input}])",
            };
            sums.AppendLine($"    U[{slot.Potential}] += {term};");
        }

        return $$"""
            void mixKernels(int world, int kx, int ky, vec2 z[IN], vec2 partner[IN], out vec2 u[OUT], out vec2 uPartner[OUT]) {
                vec2 F[2 * IN], U[2 * OUT];
                for (int s = 0; s < IN; s++) {
                    vec2 q = conjugate(partner[s]), d = 0.5 * (z[s] - q);
                    F[2 * s] = 0.5 * (z[s] + q);
                    F[2 * s + 1] = vec2(d.y, -d.x);
                }
                for (int p = 0; p < 2 * OUT; p++) U[p] = vec2(0.0);
                int k = ((world * (W / 2 + 1) + kx) * H + ky) * {{model.FloatsPerFrequency}};
            {{sums}}
                for (int s = 0; s < OUT; s++) {
                    u[s] = U[2 * s] + timesI(U[2 * s + 1]);
                    uPartner[s] = conjugate(U[2 * s]) + timesI(conjugate(U[2 * s + 1]));
                }
            }

            """;
    }

    /// <summary>grow: evaluates the formulas for one cell, stores the new state and returns it packed.</summary>
    private string GrowthFunction()
    {
        var growth = string.Join("\n", model.GrowthGlsl.Select((g, c) => $"    next[{c}] = limit(a[{c}] + PAR(0) * ({g}));"));
        return Limits + $$"""
            void grow(int world, int x, int y, vec2 u[OUT], out vec2 lanes[IN]) {
                float U[2 * OUT], a[C], next[C], g[max(CARRIED, 1)];
                g[0] = 0.0;
                for (int s = 0; s < OUT; s++) { U[2 * s] = u[s].x; U[2 * s + 1] = u[s].y; }
                for (int c = 0; c < C; c++) a[c] = A[CELL(world, c, x, y)];
            {{growth}}
                for (int c = 0; c < C; c++) A[CELL(world, c, x, y)] = next[c];
                pack(world, next, g, lanes);
            }

            """;
    }
}
