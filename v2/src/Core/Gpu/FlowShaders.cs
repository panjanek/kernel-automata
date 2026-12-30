using System.Text;
using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Shader parts that move matter from cell to cell. They work in two passes, because a cell must know what all its
/// neighbours send before anything changes:
///   judge: every cell decides how much of its matter goes to each of its 8 neighbours, by the rule its matter carries
///   move:  every cell adds up what arrives, and chance decides whose rule holds there from now on
/// What is sent and what is received is the same stored number, so nothing gets lost.
/// </summary>
internal sealed class FlowShaders(ModelStructure model, FlowStructure flow, Func<int, string> header)
{
    private readonly int[] flowing = [.. Enumerable.Range(0, model.Channels).Where(c => flow.AttractionGlsl[c] != null)];
    private readonly int[] staying = [.. Enumerable.Range(0, model.Channels).Where(c => flow.AttractionGlsl[c] == null)];

    /// <summary>Numbers per cell in the buffer between the passes: 9 per flowing channel (8 neighbours, what stays), 1 per other channel, strength, what is carried.</summary>
    public int FloatsPerCell => 9 * flowing.Length + staying.Length + (model.Carried > 0 ? 1 + model.Carried : 0);

    private int Strength => 9 * flowing.Length + staying.Length;

    /// <summary>Dispatch (width / 64, height, worlds).</summary>
    /// <param name="first">Growth happens once per step, before the first move.</param>
    public string Judge(bool first)
    {
        var code = new StringBuilder();
        for (int c = 0; c < model.Channels; c++)
        {
            string value = first ? $"{(flow.AttractionGlsl[c] == null ? "limit" : "positive")}(a[{c}] + PAR(0) * ({model.GrowthGlsl[c]}))" : $"a[{c}]";
            code.AppendLine($"    next[{c}] = {value};");
        }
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
        if (model.Carried > 0) code.AppendLine($$"""
                V[at + {{Strength}}] = exp(bounded({{flow.StrengthGlsl}}, -30.0, 30.0));
                for (int p = 0; p < CARRIED; p++) V[at + {{Strength + 1}} + p] = g[p];
            """);

        return header(64) + Shared + Builtins.Glsl + "\n" + StepShaders.Limits + $$"""
            const float SHARE[8] = float[8](2.0 / 3.0, 1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0);

            void look(int world, int x, int y, out float U[2 * OUT], out float a[C]) {
                for (int s = 0; s < OUT; s++) { vec2 u = Z[AT(world, x, y, s)]; U[2 * s] = u.x; U[2 * s + 1] = u.y; }
                for (int c = 0; c < C; c++) a[c] = A[CELL(world, c, x, y)];
            }

            void attract(int world, float U[2 * OUT], float a[C], float g[max(CARRIED, 1)], out float result[{{flowing.Length}}]) {
            {{string.Join("\n", flowing.Select((c, f) => $"    result[{f}] = {flow.AttractionGlsl[c]};"))}}
            }

            // hops per move for a difference in attraction: d / (1 - exp(-d)), which moves flat matter exactly at the speed of
            // the slope and leaves matter in peace that is spread as exp(attraction / spread)
            float hops(float d) { return abs(d) < 0.01 ? 1.0 + 0.5 * d + d * d / 12.0 : d / (1.0 - exp(-bounded(d, -80.0, 1e30))); }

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
        if (model.Carried > 0)
        {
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
        }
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

    private string Shared => $$"""
        layout(std430, binding = 5) buffer FlowBuffer { float V[]; };
        #define FROM(world, x, y) ((((world) * H + (y)) * W + (x)) * {{FloatsPerCell}})
        const int DX[8] = int[8](1, 1, 0, -1, -1, -1, 0, 1), DY[8] = int[8](0, 1, 1, 1, 0, -1, -1, -1);
        #define HOPS PAR({{model.Params - 3}})
        #define STEEPNESS PAR({{model.Params - 2}})

        """;
}
