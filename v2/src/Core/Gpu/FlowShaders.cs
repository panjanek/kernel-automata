using System.Text;
using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Shader parts that move matter from cell to cell. A cell must know what all its neighbours send before anything
/// changes, so this takes several passes. If all matter follows the same rule:
///   attract: every cell calculates how attractive it is
///   outflow: every cell finds out which share of its matter leaves
///   flow:    every cell adds up what arrives; it can calculate that itself
/// If matter carries its rule, places look different to different matter:
///   judge: every cell decides how much of its matter goes to each of its 8 neighbours, by the rule its matter carries
///   move:  every cell adds up what arrives, and chance decides whose rule holds there from now on
/// </summary>
internal sealed class FlowShaders(ModelStructure model, FlowStructure flow, Func<int, string> header)
{
    private readonly int[] flowing = [.. Enumerable.Range(0, model.Channels).Where(c => flow.AttractionGlsl[c] != null)];
    private readonly int[] staying = [.. Enumerable.Range(0, model.Channels).Where(c => flow.AttractionGlsl[c] == null)];

    public bool SameRule => model.Carried == 0;

    /// <summary>
    /// Numbers per cell in the buffer between the passes. Same rule: attraction, share that leaves, matter for every
    /// flowing channel. Else: 9 per flowing channel (8 neighbours, what stays), 1 per other channel, strength, what is carried.
    /// </summary>
    public int FloatsPerCell => SameRule ? 3 * flowing.Length : 9 * flowing.Length + staying.Length + 1 + model.Carried;

    // ---------- all matter follows the same rule ----------

    /// <summary>attract: growth, then the attraction of a cell for everything that flows.</summary>
    /// <param name="toState">Where the first move expects the matter; else in the buffer.</param>
    public string AttractFunction(bool toState) => Shared + StepShaders.Limits + $$"""
        void attract(int world, int x, int y, vec2 u[OUT]) {
            float U[2 * OUT], a[C], next[C], g[1];
            int at = FROM(world, x, y);
            for (int s = 0; s < OUT; s++) { U[2 * s] = u[s].x; U[2 * s + 1] = u[s].y; }
            for (int c = 0; c < C; c++) a[c] = A[CELL(world, c, x, y)];
        {{Growth()}}
        {{string.Join("\n", staying.Select(c => $"    A[CELL(world, {c}, x, y)] = next[{c}];"))}}
        {{string.Join("\n", flowing.Select((c, f) => $"    V[at + {3 * f}] = {flow.AttractionGlsl[c]}; {(toState ? $"A[CELL(world, {c}, x, y)]" : $"V[at + {3 * f + 2}]")} = next[{c}];"))}}
        }

        """;

    /// <summary>Dispatch (width / 64, height, worlds).</summary>
    public string Outflow() => header(64) + Shared + StepShaders.Limits + Hops + $$"""
        void main() {
            int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z), at = FROM(world, x, y);
            int to[8];
            for (int d = 0; d < 8; d++) to[d] = FROM(world, (x + DX[d] + W) % W, (y + DY[d] + H) % H);
            for (int f = 0; f < {{3 * flowing.Length}}; f += 3) {
                float here = V[at + f], total = 0.0;
                for (int d = 0; d < 8; d++) total += SHARE[d] * hops((V[to[d] + f] - here) * STEEPNESS);
                total *= HOPS;
                V[at + f + 1] = total > 0.0 ? tanh(total) / total : total; // nearly 1; keeps more from leaving than there is
            }
        }
        """;

    /// <summary>Moves matter from the buffer to the state or back. Dispatch (width / 64, height, worlds).</summary>
    /// <param name="pack">Prepares the next transform; only after the last move.</param>
    public string Flow(bool toState, bool pack)
    {
        string Matter(bool inState, int f, string x, string y, string at) => inState ? $"A[CELL(world, {flowing[f]}, {x}, {y})]" : $"V[{at} + {3 * f + 2}]";
        var code = new StringBuilder();
        for (int f = 0; f < flowing.Length; f++)
            code.AppendLine($$"""
                    {
                        float here = V[at + {{3 * f}}], leaves = 0.0, arrives = 0.0;
                        for (int d = 0; d < 8; d++) {
                            int nx = (x + DX[d] + W) % W, ny = (y + DY[d] + H) % H, from = FROM(world, nx, ny);
                            float difference = (V[from + {{3 * f}}] - here) * STEEPNESS, away = hops(difference);
                            leaves += SHARE[d] * away;
                            arrives += SHARE[d] * (away - difference) * V[from + {{3 * f + 1}}] * {{Matter(!toState, f, "nx", "ny", "from")}}; // hops(-d) = hops(d) - d
                        }
                        a[{{flowing[f]}}] = {{Matter(!toState, f, "x", "y", "at")}} * (1.0 - V[at + {{3 * f + 1}}] * HOPS * leaves) + HOPS * arrives;
                        {{Matter(toState, f, "x", "y", "at")}} = a[{{flowing[f]}}];
                    }
                """);
        if (pack) code.AppendLine($$"""
            {{string.Join(" ", staying.Select(c => $"    a[{c}] = A[CELL(world, {c}, x, y)];"))}}
                vec2 lanes[IN]; pack(world, a, g, lanes); for (int s = 0; s < IN; s++) Z[AT(world, x, y, s)] = lanes[s];
            """);
        return header(64) + Shared + Builtins.Glsl + "\n" + StepShaders.Limits + StepShaders.PackFunction(model) + Hops + $$"""
            void main() {
                int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z), at = FROM(world, x, y);
                float a[C], g[1];
                g[0] = 0.0;
            {{code}}
            }
            """;
    }

    private string Growth() => string.Join("\n", Enumerable.Range(0, model.Channels).Select(c =>
        $"    next[{c}] = {(flow.AttractionGlsl[c] == null ? "limit" : "positive")}(a[{c}] + PAR(0) * ({model.GrowthGlsl[c]}));"));

    // ---------- matter carries its rule ----------

    private int Strength => 9 * flowing.Length + staying.Length;

    /// <summary>Dispatch (width / 64, height, worlds).</summary>
    /// <param name="first">Growth happens once per step, before the first move.</param>
    public string Judge(bool first)
    {
        var code = new StringBuilder();
        code.AppendLine(first ? Growth() : "    next = a;");
        for (int s = 0; s < staying.Length; s++) code.AppendLine($"    V[at + {9 * flowing.Length + s}] = next[{staying[s]}];");
        for (int f = 0; f < flowing.Length; f++)
            code.AppendLine($$"""
                    {
                        float total = 0.0, stays;
                        for (int d = 0; d < 8; d++) total += rate[d][{{f}}];
                        stays = 1.0 - tanh(total); // nearly 1 - total, but never negative
                        float each = total > 0.0 ? next[{{flowing[f]}}] * tanh(total) / total : total;
                        for (int d = 0; d < 8; d++) V[at + {{9 * f}} + d] = each * rate[d][{{f}}];
                        V[at + {{9 * f + 8}}] = next[{{flowing[f]}}] * stays;
                    }
                """);
        code.AppendLine($$"""
                V[at + {{Strength}}] = exp(bounded(PAR({{model.Params - 2}}) * ({{flow.StrengthGlsl}}), -30.0, 30.0));
                for (int p = 0; p < CARRIED; p++) V[at + {{Strength + 1}} + p] = g[p];
            """);

        return header(64) + Shared + Builtins.Glsl + "\n" + StepShaders.Limits + Hops + $$"""
            void look(int world, int x, int y, out float U[2 * OUT], out float a[C]) {
                for (int s = 0; s < OUT; s++) { vec2 u = Z[AT(world, x, y, s)]; U[2 * s] = u.x; U[2 * s + 1] = u.y; }
                for (int c = 0; c < C; c++) a[c] = A[CELL(world, c, x, y)];
            }

            void attract(int world, float U[2 * OUT], float a[C], float g[max(CARRIED, 1)], out float result[{{flowing.Length}}]) {
            {{string.Join("\n", flowing.Select((c, f) => $"    result[{f}] = {flow.AttractionGlsl[c]};"))}}
            }

            void main() {
                int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z), at = FROM(world, x, y);
                float U[2 * OUT], a[C], g[max(CARRIED, 1)], next[C], here[{{flowing.Length}}], there[{{flowing.Length}}], rate[8][{{flowing.Length}}];
                g[0] = 0.0;
                for (int p = 0; p < CARRIED; p++) g[p] = A[CELL(world, C + p, x, y)];
                look(world, x, y, U, a);
                attract(world, U, a, g, here);
                for (int d = 0; d < 8; d++) {
                    float Un[2 * OUT], an[C];
                    look(world, (x + DX[d] + W) % W, (y + DY[d] + H) % H, Un, an);
                    attract(world, Un, an, g, there);
                    for (int f = 0; f < {{flowing.Length}}; f++) rate[d][f] = HOPS * SHARE[d] * hops((there[f] - here[f]) * STEEPNESS);
                }
            {{code}}
            }
            """;
    }

    /// <summary>Dispatch (width / 64, height, worlds).</summary>
    /// <param name="last">Only after the last move the new state is packed for the next transform, because until then the potentials are still needed.</param>
    public string Move(bool last)
    {
        var code = new StringBuilder();
        for (int s = 0; s < staying.Length; s++) code.AppendLine($"    a[{staying[s]}] = V[own + {9 * flowing.Length + s}];");
        for (int f = 0; f < flowing.Length; f++)
            code.AppendLine($"    a[{flowing[f]}] = V[own + {9 * f + 8}]; for (int d = 0; d < 8; d++) a[{flowing[f]}] += V[from[d] + {9 * f} + d];");
        string Mass(string cell, string slot) => string.Join(" + ", Enumerable.Range(0, flowing.Length).Select(f => $"V[{cell} + {9 * f} + {slot}]"));
        code.AppendLine($$"""
                    float chance[9], total = 0.0;
                    chance[8] = ({{Mass("own", "8")}}) * V[own + {{Strength}}];
                    for (int d = 0; d < 8; d++) chance[d] = ({{Mass("from[d]", "d")}}) * V[from[d] + {{Strength}}];
                    for (int d = 0; d < 9; d++) total += chance[d];
                    float left = dice(x, y, floatBitsToUint(PAR({{model.Params - 1}}))) * total;
                    int winner = own; // also when nothing is here
                    for (int d = 0; d < 9; d++) if (left >= 0.0 && chance[d] > 0.0) { winner = d == 8 ? own : from[d]; left -= chance[d]; }
                    for (int p = 0; p < CARRIED; p++) g[p] = V[winner + {{Strength + 1}} + p];
                    for (int p = 0; p < CARRIED; p++) A[CELL(world, C + p, x, y)] = g[p];
                """);
        if (last) code.AppendLine("    vec2 lanes[IN]; pack(world, a, g, lanes); for (int s = 0; s < IN; s++) Z[AT(world, x, y, s)] = lanes[s];");

        return header(64) + Shared + Builtins.Glsl + "\n" + StepShaders.PackFunction(model) + $$"""
            layout(location = 0) uniform uint clock;

            uint scramble(uint v) { v = v * 747796405u + 2891336453u; v = ((v >> ((v >> 28u) + 4u)) ^ v) * 277803737u; return (v >> 22u) ^ v; }
            float dice(int x, int y, uint seed) { return float(scramble(uint(x) + scramble(uint(y) + scramble(clock + scramble(seed)))) >> 8u) / 16777216.0; }

            void main() {
                int x = int(gl_GlobalInvocationID.x), y = int(gl_WorkGroupID.y), world = int(gl_WorkGroupID.z), own = FROM(world, x, y), from[8];
                for (int d = 0; d < 8; d++) from[d] = FROM(world, (x - DX[d] + W) % W, (y - DY[d] + H) % H);
                float a[C], g[max(CARRIED, 1)];
                g[0] = 0.0;
            {{code}}
                for (int c = 0; c < C; c++) A[CELL(world, c, x, y)] = a[c];
            }
            """;
    }

    // ---------- shared pieces ----------

    /// <summary>
    /// hops: hops per move for a difference in attraction, d / (1 - exp(-d)). That moves flat matter exactly at the speed of
    /// the slope and leaves matter in peace that is spread as exp(attraction / spread).
    /// </summary>
    private const string Hops = """
        const float SHARE[8] = float[8](2.0 / 3.0, 1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0);
        float hops(float d) { return abs(d) < 0.01 ? 1.0 + 0.5 * d + d * d / 12.0 : d / (1.0 - exp(-bounded(d, -80.0, 1e30))); }

        """;

    private string Shared => $$"""
        layout(std430, binding = 5) buffer FlowBuffer { float V[]; };
        #define FROM(world, x, y) ((((world) * H + (y)) * W + (x)) * {{FloatsPerCell}})
        const int DX[8] = int[8](1, 1, 0, -1, -1, -1, 0, 1), DY[8] = int[8](0, 1, 1, 1, 0, -1, -1, -1);
        #define HOPS PAR({{model.Params - 4}})
        #define STEEPNESS PAR({{model.Params - 3}})

        """;
}
