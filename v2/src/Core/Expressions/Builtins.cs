using static System.Math;

namespace KernelAutomata.Core.Expressions;

public enum ValueKind { Scalar, Vector }

/// <summary>A number, or a vector with as many components as the world has dimensions.</summary>
public readonly record struct Value(double X, double Y = 0, double Z = 0)
{
    public static implicit operator Value(double x) => new(x);
}

/// <summary>A function usable in formulas, with matching GLSL and CPU implementations.</summary>
public sealed record Builtin(string Name, string Signature, ValueKind[] Arguments, Func<Value[], Value> Evaluate)
{
    public ValueKind Result { get; init; } = ValueKind.Scalar;

    public string GlslName => "ka_" + Name;
}

public static class Builtins
{
    private const ValueKind S = ValueKind.Scalar, V = ValueKind.Vector;

    private static readonly Dictionary<string, Builtin> Flat = new Builtin[]
    {
        new("bump", "bump(x, mu, sigma)", [S, S, S], a => 2 * Gauss(a[0].X, a[1].X, a[2].X) - 1),
        new("gauss", "gauss(x, mu, sigma)", [S, S, S], a => Gauss(a[0].X, a[1].X, a[2].X)),
        new("skewbump", "skewbump(x, mu, sigmaLeft, sigmaRight)", [S, S, S, S],
            a => 2 * Gauss(a[0].X, a[1].X, a[0].X < a[1].X ? a[2].X : a[3].X) - 1),
        new("plateau", "plateau(x, low, high, softness)", [S, S, S, S],
            a => 2 * Sigmoid(a[0].X, a[1].X, a[3].X) * (1 - Sigmoid(a[0].X, a[2].X, a[3].X)) - 1),
        new("sigmoid", "sigmoid(x, center, width)", [S, S, S], a => Sigmoid(a[0].X, a[1].X, a[2].X)),
        new("min", "min(a, b)", [S, S], a => Min(a[0].X, a[1].X)),
        new("max", "max(a, b)", [S, S], a => Max(a[0].X, a[1].X)),
        new("clamp", "clamp(x, low, high)", [S, S, S], a => Min(Max(a[0].X, a[1].X), a[2].X)),
        new("mix", "mix(a, b, t)", [S, S, S], a => a[0].X + (a[1].X - a[0].X) * a[2].X),
        new("step", "step(edge, x)", [S, S], a => a[1].X < a[0].X ? 0 : 1),
        new("abs", "abs(x)", [S], a => Abs(a[0].X)),
        new("exp", "exp(x)", [S], a => Exp(a[0].X)),
        new("sqrt", "sqrt(x), 0 for negative x", [S], a => Sqrt(Max(a[0].X, 0))),
        new("pow", "pow(x, y), 0 for negative x", [S, S], a => Pow(Max(a[0].X, 0), a[1].X)),
        new("sin", "sin(x)", [S], a => Sin(a[0].X)),
        new("cos", "cos(x)", [S], a => Cos(a[0].X)),
        new("tanh", "tanh(x)", [S], a => Tanh(a[0].X)),
        new("dot", "dot(v, w)", [V, V], a => Dot(a[0], a[1])),
        new("cross", "cross(v, w)", [V, V], a => a[0].X * a[1].Y - a[0].Y * a[1].X),
        new("length", "length(v)", [V], a => Sqrt(Dot(a[0], a[0]))),
    }.ToDictionary(b => b.Name);

    /// <summary>In a volume two vectors cannot tell left from right, it takes three: triple changes its sign in the mirror.</summary>
    private static readonly Dictionary<string, Builtin> Volume = new(Flat)
    {
        ["cross"] = new("cross", "cross(v, w)", [V, V], a => Cross(a[0], a[1])) { Result = V },
        ["triple"] = new("triple", "triple(u, v, w)", [V, V, V], a => Dot(Cross(a[0], a[1]), a[2])),
    };

    /// <summary>All names, whatever the world; some functions exist only in volumes.</summary>
    public static IReadOnlyDictionary<string, Builtin> All => Volume;

    public static IReadOnlyDictionary<string, Builtin> For(bool volume) => volume ? Volume : Flat;

    /// <summary>GLSL definitions; every function here must agree with its Evaluate delegate above.</summary>
    public const string Glsl = """
        float ka_gauss(float x, float m, float s) { float d = (x - m) / s; return exp(-0.5 * d * d); }
        float ka_bump(float x, float m, float s) { return 2.0 * ka_gauss(x, m, s) - 1.0; }
        float ka_skewbump(float x, float m, float l, float r) { return 2.0 * ka_gauss(x, m, x < m ? l : r) - 1.0; }
        float ka_sigmoid(float x, float c, float w) { return 1.0 / (1.0 + exp(-clamp((x - c) / w, -40.0, 40.0))); }
        float ka_plateau(float x, float a, float b, float s) { return 2.0 * ka_sigmoid(x, a, s) * (1.0 - ka_sigmoid(x, b, s)) - 1.0; }
        float ka_min(float a, float b) { return min(a, b); }
        float ka_max(float a, float b) { return max(a, b); }
        float ka_clamp(float x, float a, float b) { return min(max(x, a), b); }
        float ka_mix(float a, float b, float t) { return a + (b - a) * t; }
        float ka_step(float e, float x) { return x < e ? 0.0 : 1.0; }
        float ka_abs(float x) { return abs(x); }
        float ka_exp(float x) { return exp(x); }
        float ka_sqrt(float x) { return sqrt(max(x, 0.0)); }
        float ka_pow(float x, float y) { return x <= 0.0 ? (y == 0.0 ? 1.0 : 0.0) : pow(x, y); }
        float ka_sin(float x) { return sin(x); }
        float ka_cos(float x) { return cos(x); }
        float ka_tanh(float x) { return tanh(clamp(x, -20.0, 20.0)); }
        float ka_dot(vec2 a, vec2 b) { return a.x * b.x + a.y * b.y; }
        float ka_cross(vec2 a, vec2 b) { return a.x * b.y - a.y * b.x; }
        float ka_length(vec2 a) { return sqrt(a.x * a.x + a.y * a.y); }
        float ka_dot(vec3 a, vec3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        vec3 ka_cross(vec3 a, vec3 b) { return vec3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
        float ka_triple(vec3 a, vec3 b, vec3 c) { return ka_dot(ka_cross(a, b), c); }
        float ka_length(vec3 a) { return sqrt(a.x * a.x + a.y * a.y + a.z * a.z); }
        """;

    private static double Dot(Value a, Value b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static Value Cross(Value a, Value b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static double Gauss(double x, double mu, double sigma)
    {
        double d = (x - mu) / sigma;
        return Exp(-0.5 * d * d);
    }

    private static double Sigmoid(double x, double center, double width) =>
        1 / (1 + Exp(-Clamp((x - center) / width, -40, 40)));
}
