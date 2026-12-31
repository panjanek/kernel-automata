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
///
/// A volume is stored like a flat world of height * depth rows, so everything that works along rows or on single cells is
/// the same. Instead of columns it has
///   lines along y: forward FFT
///   lines along z: forward FFT, mixing, inverse FFT
///   lines along y: inverse FFT
/// </summary>
internal sealed class StepShaders(ModelStructure model, Grid grid)
{
    private readonly int width = grid.Width, height = grid.Height;

    /// <summary>The lines along which kernels are mixed in: columns, or lines along z.</summary>
    private int MixedLength => grid.IsFlat ? grid.Height : grid.Depth;

    public int InputLanes { get; } = (model.Inputs + 1) / 2;

    public int OutputLanes { get; } = (model.Potentials + 1) / 2;

    public int Lanes => Math.Max(InputLanes, OutputLanes);

    public int MergedColumnBytes => 2 * Lanes * MixedLength * 8;

    public int MergedRowBytes => Lanes * width * 8;

    /// <summary>Shared memory needed at least, when everything that can be split is split.</summary>
    public int MinimumBytes => grid.IsFlat ? Math.Max(width, height) * 8 : Math.Max(MergedColumnBytes, Math.Max(MergedRowBytes, Lanes * height * 8));

    // ---------- whole passes ----------

    /// <summary>
    /// Every group handles two lines, which are conjugate partners unless they are their own partners. Dispatch
    /// (width / 2, 1, worlds) for columns and (width / 2, height, worlds) for lines along z.
    /// </summary>
    public string MergedMix()
    {
        int[] Both(int lanes) => [.. Enumerable.Range(0, lanes), .. Enumerable.Range(Lanes, lanes)];
        // frequencies (kx, ky) and (-kx, -ky) are partners
        string lines = grid.IsFlat ? """
                bool own = g == 0;
                int xA = g, xB = own ? W / 2 : W - g, lineA = xA, lineB = xB;
            """ : """
                int h = int(gl_WorkGroupID.y);
                bool edge = g == 0, own = edge && h % (H / 2) == 0; // the planes kx = 0 and kx = W/2 contain both partners
                int xA = edge ? (h < H / 2 ? 0 : W / 2) : g, xB = edge ? xA : W - g;
                int yA = edge ? h % (H / 2) : h, yB = own ? H / 2 : (H - yA) % H;
                int lineA = xA * H + yA, lineB = xB * H + yB;
            """;
        string Address(string line) => grid.IsFlat ? $"AT(world, x{line}, i, s)" : $"AT(world, x{line}, i * H + y{line}, s)";
        return Header(MixedLength / 8, 2 * Lanes * MixedLength) + MixFunction()
            + FftGlsl.Function("forward", MixedLength, false, Both(InputLanes))
            + FftGlsl.Function("inverse", MixedLength, true, Both(OutputLanes)) + $$"""
            void main() {
                const int N = {{MixedLength}};
                int id = int(gl_LocalInvocationID.x), g = int(gl_WorkGroupID.x), world = int(gl_WorkGroupID.z);
            {{lines}}
                for (int b = 0; b < 8; b++) { int i = id + b * (N / 8);
                    for (int s = 0; s < IN; s++) { S[s * N + i] = Z[{{Address("A")}}]; S[(LANES + s) * N + i] = Z[{{Address("B")}}]; } }
                sync();
                forward(id);

                vec2 resultA[8 * OUT], resultB[8 * OUT];
                vec2 z[IN], partner[IN], u[OUT], uPartner[OUT];
                for (int b = 0; b < 8; b++) { int k = id + b * (N / 8), mirrored = (N - k) % N;
                    if (!own) {
                        for (int s = 0; s < IN; s++) { z[s] = S[s * N + k]; partner[s] = S[(LANES + s) * N + mirrored]; }
                        mixKernels(world, lineA, k, z, partner, u, uPartner);
                        for (int s = 0; s < OUT; s++) { resultA[b * OUT + s] = u[s]; resultB[b * OUT + s] = uPartner[s]; }
                    } else {
                        for (int s = 0; s < IN; s++) { z[s] = S[s * N + k]; partner[s] = S[s * N + mirrored]; }
                        mixKernels(world, lineA, k, z, partner, u, uPartner);
                        for (int s = 0; s < OUT; s++) resultA[b * OUT + s] = u[s];
                        for (int s = 0; s < IN; s++) { z[s] = S[(LANES + s) * N + k]; partner[s] = S[(LANES + s) * N + mirrored]; }
                        mixKernels(world, lineB, k, z, partner, u, uPartner);
                        for (int s = 0; s < OUT; s++) resultB[b * OUT + s] = u[s];
                    } }
                sync();
                for (int b = 0; b < 8; b++) { int k = id + b * (N / 8), other = own ? k : (N - k) % N;
                    for (int s = 0; s < OUT; s++) { S[s * N + k] = resultA[b * OUT + s]; S[(LANES + s) * N + other] = resultB[b * OUT + s]; } }
                sync();
                inverse(id);
                for (int b = 0; b < 8; b++) { int i = id + b * (N / 8);
                    for (int s = 0; s < OUT; s++) { Z[{{Address("A")}}] = S[s * N + i]; Z[{{Address("B")}}] = S[(LANES + s) * N + i]; } }
            }
            """;
    }

    /// <summary>
    /// One FFT along y for all lanes of a volume. Every group handles some neighbouring lines, because they lie side by side
    /// in memory. Dispatch (width / beams, depth, worlds).
    /// </summary>
    public string LinesAlongY(bool inverse, int beams)
    {
        int lanes = inverse ? OutputLanes : InputLanes;
        return Header(height / 8, beams * lanes * height, beams) + FftGlsl.Function("transform", height, inverse, [.. Enumerable.Range(0, lanes)], $"int(gl_LocalInvocationID.y) * {lanes}") + $$"""
            void main() {
                int id = int(gl_LocalInvocationID.x), beam = int(gl_LocalInvocationID.y), first = beam * {{lanes}};
                int x = int(gl_WorkGroupID.x) * {{beams}} + beam, front = int(gl_WorkGroupID.y) * H, world = int(gl_WorkGroupID.z);
                for (int b = 0; b < 8; b++) { int y = id + b * (H / 8);
                    for (int s = 0; s < {{lanes}}; s++) S[(first + s) * H + y] = Z[AT(world, x, front + y, s)]; }
                sync();
                transform(id);
                for (int b = 0; b < 8; b++) { int y = id + b * (H / 8);
                    for (int s = 0; s < {{lanes}}; s++) Z[AT(world, x, front + y, s)] = S[(first + s) * H + y]; }
            }
            """;
    }

    /// <summary>Dispatch (height, depth, worlds).</summary>
    public string MergedRows() =>
        Header(width / 8, Lanes * width) + Builtins.Glsl + "\n" + PackFunction(model) + GrowthFunction()
        + FftGlsl.Function("inverse", width, true, [.. Enumerable.Range(0, OutputLanes)])
        + FftGlsl.Function("forward", width, false, [.. Enumerable.Range(0, InputLanes)]) + $$"""
        void main() {
            int id = int(gl_LocalInvocationID.x), y = int(gl_WorkGroupID.y) * H + int(gl_WorkGroupID.x), world = int(gl_WorkGroupID.z);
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

    /// <summary>One FFT over all rows or columns of one lane. Dispatch (number of lines, depth, worlds * lanes).</summary>
    public string SingleFft(bool alongRows, bool inverse)
    {
        int n = alongRows ? width : height, lanes = inverse ? OutputLanes : InputLanes;
        string address = alongRows ? "AT(world, i, line, lane)" : "AT(world, line, i, lane)";
        return Header(n / 8, n) + FftGlsl.Function("transform", n, inverse, [0]) + $$"""
            void main() {
                int id = int(gl_LocalInvocationID.x), line = int(gl_WorkGroupID.y) * H + int(gl_WorkGroupID.x);
                int world = int(gl_WorkGroupID.z) / {{lanes}}, lane = int(gl_WorkGroupID.z) % {{lanes}};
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

    /// <summary>Copies the state into Z before the very first row transform. Dispatch (width / 64, height, depth * worlds).</summary>
    public string Pack() => Header(64, 0) + Builtins.Glsl + "\n" + PackFunction(model) + """
        void main() {
            int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.z) % D * H + int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z) / D;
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
    public FlowShaders? Flow { get; } = model.Flow == null ? null : new FlowShaders(model, model.Flow, invocations => Header(model, grid, invocations, 0));

    /// <summary>Packs the sum of some channels into one byte per cell. Dispatch (width / 64, height, depth * worlds).</summary>
    public string Matter(IEnumerable<int> channels) => Header(16, 0) + $$"""
        layout(std430, binding = 4) writeonly buffer MatterBuffer { uint M[]; };
        void main() {
            int word = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.z) % D * H + int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z) / D;
            vec4 total = vec4(0.0);
            for (int i = 0; i < 4; i++)
                total[i] = {{string.Join(" + ", channels.Select(c => $"A[CELL(world, {c}, 4 * word + i, y)]"))}};
            M[(world * ROWS + y) * (W / 4) + word] = packUnorm4x8(total);
        }
        """;

    // ---------- shared pieces ----------

    private string Header(int invocations, int sharedPoints, int beams = 1) => Header(model, grid, invocations, sharedPoints, beams);

    /// <summary>In the macros y is a row, which counts on from layer to layer in a volume.</summary>
    private static string Header(ModelStructure model, Grid grid, int invocations, int sharedPoints, int beams = 1)
    {
        int input = (model.Inputs + 1) / 2, output = (model.Potentials + 1) / 2;
        return $$"""
        #version 450
        layout(local_size_x = {{invocations}}, local_size_y = {{beams}}) in;
        layout(std430, binding = 0) buffer StateBuffer { float A[]; };
        layout(std430, binding = 1) buffer WorkBuffer { vec2 Z[]; };
        layout(std430, binding = 2) readonly buffer KernelBuffer { float K[]; };
        layout(std430, binding = 3) readonly buffer ParamBuffer { float params[]; };
        const int W = {{grid.Width}}, H = {{grid.Height}}, D = {{grid.Depth}}, ROWS = H * D, C = {{model.Channels}}, CARRIED = {{model.Carried}}, P = {{model.Potentials}};
        const int IN = {{input}}, OUT = {{output}}, LANES = {{Math.Max(input, output)}};
        #define AT(world, x, y, lane) ((((world) * ROWS + (y)) * W + (x)) * LANES + (lane))
        #define CELL(world, channel, x, y) ((((world) * {{model.Planes}} + (channel)) * ROWS + (y)) * W + (x))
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
    /// mixKernels: takes the packed spectrum at one frequency and at its mirror frequency, separates the channels,
    /// applies the kernels and packs the potentials again for both frequencies. A frequency is a place k on a line:
    /// line kx in a flat world, kx * H + ky in a volume.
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
            void mixKernels(int world, int line, int along, vec2 z[IN], vec2 partner[IN], out vec2 u[OUT], out vec2 uPartner[OUT]) {
                vec2 F[2 * IN], U[2 * OUT];
                for (int s = 0; s < IN; s++) {
                    vec2 q = conjugate(partner[s]), d = 0.5 * (z[s] - q);
                    F[2 * s] = 0.5 * (z[s] + q);
                    F[2 * s + 1] = vec2(d.y, -d.x);
                }
                for (int p = 0; p < 2 * OUT; p++) U[p] = vec2(0.0);
                int k = ((world * (W / 2 + 1){{(grid.IsFlat ? "" : " * H")}} + line) * {{MixedLength}} + along) * {{model.FloatsPerFrequency}};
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
        static string Rule(IReadOnlyList<string> formulas) => string.Join("\n", formulas.Select((g, c) => $"    next[{c}] = limit(a[{c}] + PAR(0) * ({g}));"));
        string growth = model.Rules == null ? Rule(model.GrowthGlsl)
            : $"    switch (int(PAR({model.Params - 1}))) {{\n{string.Join("\n", model.Rules.Select((r, i) => $"    case {i}:\n{Rule(r)}\n    break;"))}\n    }}";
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
