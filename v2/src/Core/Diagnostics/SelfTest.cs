using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Diagnostics;

public sealed record SelfTestResult(string Name, double Error, double Tolerance, string Detail)
{
    public bool Passed => Error <= Tolerance; // false for NaN
}

/// <summary>
/// Checks the GPU engine against a slow CPU reference that shares none of its FFT, packing or shader code, and
/// against symmetries that must hold exactly in theory.
/// </summary>
public static class SelfTest
{
    private const double StepTolerance = 3e-5;
    private const double SymmetryTolerance = 1e-3;

    public static IReadOnlyList<(string Name, Func<GpuContext, SelfTestResult> Run)> Cases { get; } =
    [
        Step("one channel", Build([64, 64], 1, "bump(u0, 0.4, 0.2)")),
        Step("two channels, wide world", Build([512, 256], 2, "bump(u0, 0.3, 0.2) - 0.2*c0*c1")),
        Step("three channels, tall world", Build([128, 1024], 3, "bump(u0 - u1, 0.1, 0.3) + 0.5*c2")),
        Step("four channels", Build([256, 256], 4, "u0 - u3*c1")),
        Step("skewed kernels", Build([256, 128], 2, "bump(u0, 0.4, 0.3)", """, "skew": { "angle": 30, "amount": 0.7 }""")),
        Step("vector kernels", Chiral([256, 256], 3, NoiseEverywhere)),
        Step("kernel profile formula", Profile()),
        Step("every built-in function", Build([128, 128], 2, AllFunctions)),
        Step("split passes", Chiral([512, 256], 3, NoiseEverywhere), sharedMemoryLimit: 512 * 8),
        Step("two worlds in one batch", Build([256, 512], 2, "bump(u0, 0.3, 0.2) - 0.2*c0*c1"), worlds: 2),
        Step("2048 x 2048", Build([2048, 2048], 2, "bump(u0, 0.4, 0.2)")),
        Step("4096 x 64", Build([4096, 64], 1, "bump(u0, 0.4, 0.2)")),
        ("mirror image of a chiral world", MirrorSymmetry),
        ("quarter turn of a chiral world", RotationSymmetry),
        ("repeated run", Repeatability),
        ("invalid numbers are reported", NanIsVisible),
    ];

    private static (string, Func<GpuContext, SelfTestResult>) Step(string name, Recipe recipe, int worlds = 1, int? sharedMemoryLimit = null) =>
        (name, gpu =>
        {
            var model = new SimulationModel(recipe);
            using var engine = new Engine(gpu, model.Structure, model.Width, model.Height, worlds, sharedMemoryLimit);
            var before = new float[worlds][];
            for (int w = 0; w < worlds; w++)
            {
                recipe.Init.Seed = 100 + w;
                before[w] = model.BuildInitialState();
                engine.Load(w, model, before[w]);
            }
            engine.Step(1);

            double error = 0;
            for (int w = 0; w < worlds; w++)
                error = Math.Max(error, CompareWithReference(model, before[w], engine.ReadState(w), 40));
            return new SelfTestResult(name, error, StepTolerance, $"{engine.DispatchesPerStep} dispatches per step");
        });

    /// <summary>Largest difference between the GPU result and a direct calculation at random cells.</summary>
    private static double CompareWithReference(SimulationModel model, float[] before, float[] after, int probes)
    {
        int width = model.Width, height = model.Height, cells = width * height;
        var recipe = model.Recipe;
        var kernels = model.Structure.Slots.Select(model.SpatialKernel).ToArray();
        var symbols = recipe.Channels.Concat(recipe.Params.Keys).Select(n => new Symbol(n, ValueKind.Scalar, n))
            .Concat(recipe.Potentials.Select(p => new Symbol(p.Key, RecipeValidator.KindOf(recipe, p.Value), p.Key))).ToArray();
        var growth = recipe.Channels.Select(c => Expression.Parse(recipe.Growth[c], symbols)).ToArray();
        var random = new Random(1);
        double worst = 0;
        int unclamped = 0;

        for (int n = 0; n < probes; n++)
        {
            int x = random.Next(width), y = random.Next(height);
            var sums = new double[model.Structure.Potentials];
            for (int k = 0; k < kernels.Length; k++)
            {
                var (kernel, slot) = (kernels[k], model.Structure.Slots[k]);
                for (int dy = -kernel.Radius; dy <= kernel.Radius; dy++)
                    for (int dx = -kernel.Radius; dx <= kernel.Radius; dx++)
                        sums[slot.Potential] += kernel.Components[0][(dy + kernel.Radius) * kernel.Side + dx + kernel.Radius]
                            * before[slot.Channel * cells + (y - dy + height) % height * width + (x - dx + width) % width];
            }

            var values = new Dictionary<string, Value>();
            foreach (var (name, value) in recipe.Params) values[name] = value;
            for (int c = 0; c < recipe.Channels.Length; c++) values[recipe.Channels[c]] = before[c * cells + y * width + x];
            int next = 0;
            foreach (var (name, terms) in recipe.Potentials)
                values[name] = RecipeValidator.KindOf(recipe, terms) == ValueKind.Scalar
                    ? new Value(sums[next++])
                    : new Value(sums[next++], sums[next++]);

            for (int c = 0; c < recipe.Channels.Length; c++)
            {
                int i = c * cells + y * width + x;
                double expected = Math.Clamp(before[i] + recipe.World.Dt * growth[c].Evaluate(v => values[v]).X, 0, 1);
                if (expected is > 0 and < 1) unclamped++;
                double difference = Math.Abs(expected - after[i]);
                if (!(difference <= worst)) worst = difference; // also lets NaN through
            }
        }
        // a formula that saturates everywhere would hide any error
        return unclamped * 2 >= probes * recipe.Channels.Length ? worst : double.NaN;
    }

    /// <summary>A mirrored world with the opposite handedness must stay the mirror image.</summary>
    private static SelfTestResult MirrorSymmetry(GpuContext gpu)
    {
        const int size = 256;
        SimulationModel right = new(Chiral([size, size], 3)), left = new(Chiral([size, size], -3));
        var start = right.BuildInitialState();
        var mirrored = Rearrange(start, size, (x, y) => ((size - x) % size, y));
        return CompareRuns(gpu, "mirror image of a chiral world", right, start, left, mirrored, s => Rearrange(s, size, (x, y) => ((size - x) % size, y)));
    }

    private static SelfTestResult RotationSymmetry(GpuContext gpu)
    {
        const int size = 256;
        var model = new SimulationModel(Chiral([size, size], 3));
        var start = model.BuildInitialState();
        float[] Rotate(float[] s) => Rearrange(s, size, (x, y) => (y, (size - x) % size));
        return CompareRuns(gpu, "quarter turn of a chiral world", model, start, model, Rotate(start), Rotate);
    }

    private static SelfTestResult CompareRuns(
        GpuContext gpu, string name, SimulationModel a, float[] startA, SimulationModel b, float[] startB, Func<float[], float[]> transform)
    {
        const int steps = 10;
        using var first = Engine.Create(gpu, a, startA);
        using var second = Engine.Create(gpu, b, startB);
        first.Step(steps);
        second.Step(steps);
        double moved = Largest(startA, first.ReadState());
        double error = Largest(transform(first.ReadState()), second.ReadState());
        return new SelfTestResult(name, moved > 0.1 ? error : double.NaN, SymmetryTolerance, $"after {steps} steps");
    }

    private static SelfTestResult Repeatability(GpuContext gpu)
    {
        const int steps = 200;
        var model = new SimulationModel(Chiral([256, 256], 3));
        using var once = Engine.Create(gpu, model);
        using var again = Engine.Create(gpu, model);
        once.Step(steps);
        for (int i = 0; i < steps / 10; i++) again.Step(10);
        return new SelfTestResult("repeated run", Largest(once.ReadState(), again.ReadState()), 0, $"after {steps} steps, must be identical");
    }

    private static SelfTestResult NanIsVisible(GpuContext gpu)
    {
        // drivers simplify 0/0 at compile time, so use an overflow that only happens at run time
        var model = new SimulationModel(Build([64, 64], 1, "exp(900 + c0) - exp(901 + c0)"));
        using var engine = Engine.Create(gpu, model);
        engine.Step(1);
        int hidden = engine.ReadState().Count(v => !float.IsNaN(v));
        return new SelfTestResult("invalid numbers are reported", hidden, 0, "infinity - infinity must not be clamped to a number");
    }

    private static double Largest(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs((double)x - y)).Max();

    private static float[] Rearrange(float[] state, int size, Func<int, int, (int X, int Y)> source)
    {
        var result = new float[state.Length];
        for (int i = 0; i < state.Length; i++)
        {
            int cells = size * size, cell = i % cells;
            var (x, y) = source(cell % size, cell / size);
            result[i] = state[i - cell + y * size + x];
        }
        return result;
    }

    // ---------- test recipes ----------

    private const string AllFunctions =
        "0.1*bump(u0, 0.4, 0.2) + 0.1*gauss(u1, 0.3, 0.2) + 0.1*skewbump(u0, 0.4, 0.1, 0.3) + 0.1*plateau(u1, 0.2, 0.5, 0.1)" +
        " + 0.1*sigmoid(u0, 0.4, 0.1) + 0.1*min(u0, u1) + 0.1*max(c0, c1) + 0.1*clamp(u0, 0.35, 0.45) + 0.1*mix(u0, u1, c0)" +
        " + 0.1*step(0.5, c0) + 0.1*abs(u0 - u1) + 0.1*exp(-u0) + 0.1*sqrt(c0) + 0.1*pow(c1, 1.7) + 0.1*sin(3*u0)" +
        " - 0.1*cos(3*u1) - 0.1*tanh(c0) - 0.1*(c0 - 0.5)^3 - 0.1*c1^u0 / (1 + c0) - 1e-1*-u1";

    /// <summary>n channels c0.. with potentials u0.., each mixing two channels through different kernels.</summary>
    private static Recipe Build(int[] size, int channels, string formula, string kernelExtra = "")
    {
        string Join(Func<int, string> item) => string.Join(", ", Enumerable.Range(0, channels).Select(item));
        return RecipeFile.Parse($$"""
            {
              "schema": 1, "name": "self-test", "world": { "size": [{{size[0]}}, {{size[1]}}], "dt": 0.2 },
              "channels": [{{Join(i => $"\"c{i}\"")}}],
              "kernels": {
                "near": { "rings": [ { "r": 3, "width": 1.5, "innerSlope": 2 } ]{{kernelExtra}} },
                "far": { "rings": [ { "r": 5, "width": 1 }, { "r": 8, "width": 2, "weight": -0.4, "outerSlope": 0.5, "cutoff": 11 } ] }
              },
              "potentials": { {{Join(i => $$"""
                "u{{i}}": [ { "kernel": "near", "from": "c{{i}}" }, { "kernel": "far", "from": "c{{(i + 1) % channels}}", "weight": 0.5 } ]
                """)}} },
              "growth": { {{Join(i => $"\"c{i}\": \"{formula}\"")}} },
              "init": { "type": "noise", "density": [1, 1], "grain": [2, 3] }
            }
            """);
    }

    private const string NoiseEverywhere = """{ "type": "noise", "density": [1, 1], "grain": [3, 3] }""";

    private const string Patches = """{ "type": "patches", "count": 40, "radius": [10, 30], "grain": [3, 8] }""";

    private static Recipe Chiral(int[] size, double kappa, string init = Patches) => RecipeFile.Parse(FormattableString.Invariant($$"""
        {
          "schema": 1, "name": "self-test", "world": { "size": [{{size[0]}}, {{size[1]}}], "dt": 0.2 },
          "channels": ["a", "b"],
          "kernels": { "near": { "rings": [ { "r": 4, "width": 2 } ] }, "dir": { "rings": [ { "r": 6, "width": 2 } ], "angular": 1 } },
          "potentials": {
            "u": [ { "kernel": "near", "from": "a" }, { "kernel": "near", "from": "b", "weight": -0.4 } ],
            "v": [ { "kernel": "near", "from": "b" } ],
            "Da": [ { "kernel": "dir", "from": "a" } ], "Db": [ { "kernel": "dir", "from": "b" } ]
          },
          "params": { "kappa": {{kappa}}, "sigma": 0.2 },
          "growth": { "a": "bump(u + kappa*cross(Da, Db), 0.3, sigma)", "b": "bump(v + dot(Da, Db), 0.4, sigma) - 0.1*length(Da - 2*Db)" },
          "init": {{init}}
        }
        """));

    private static Recipe Profile() => RecipeFile.Parse("""
        {
          "schema": 1, "name": "self-test", "world": { "size": [128, 128], "dt": 0.2 }, "channels": ["a"],
          "kernels": { "disc": { "profile": "sigmoid(6 - r, 0, 0.5)", "cutoff": 9 } },
          "potentials": { "u": [ { "kernel": "disc", "from": "a" } ] },
          "growth": { "a": "bump(u, 0.5, 0.1)" }, "init": { "type": "noise" }
        }
        """);
}
