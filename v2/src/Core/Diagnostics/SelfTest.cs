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
        // must stay first: it finds passes that go wrong only when they are the first of their kind in a process
        Step("volume, four channels, right after the start", Build([64, 128, 64], 4, "u0 - u3*c1")),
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
        Step("volume, one channel", Build([64, 64, 64], 1, "bump(u0, 0.4, 0.2)")),
        Step("volume, three channels, all sides different", Build([64, 256, 128], 3, "bump(u0 - u1, 0.1, 0.3) + 0.5*c2")),
        Step("volume, two worlds, skewed kernels", Build([128, 64, 64], 2, "bump(u0, 0.4, 0.3)", """, "skew": { "angle": 30, "amount": 0.7 }"""), worlds: 2),
        Step("volume, vector kernels", ChiralVolume(40, NoiseEverywhere)),
        Step("256 x 256 x 256", Build([256, 256, 256], 1, "bump(u0, 0.4, 0.2)")),
        Flow("moving matter", Moving("""
            "flow": { "spread": 0.3, "attraction": { "a": "6*bump(u, 0.3, 0.1) - 2*c^2 + 3*dot(v, v)", "b": "-4*u" } }
            """)),
        Flow("matter that moves and grows", Moving("""
            "growth": { "a": "0.5*a*b - 0.1*a", "b": "bump(u, 0.3, 0.1)" },
            "flow": { "spread": 0.8, "attraction": { "a": "6*bump(u, 0.3, 0.1) - 2*c^2" } }
            """)),
        Flow("matter that moves in many small steps", Moving("""
            "flow": { "spread": 1.2, "attraction": { "a": "6*bump(u, 0.3, 0.1) - 2*c^2", "b": "6*u" } }
            """)),
        Flow("moving matter, split passes", Moving("""
            "flow": { "spread": 0.3, "attraction": { "a": "6*bump(u, 0.3, 0.1) - 2*c^2 + 3*dot(v, v)", "b": "-4*u" } }
            """), sharedMemoryLimit: 64 * 8),
        Flow("matter that carries its rule", Moving("""
            "species": { "red": { "mu": 0.2, "tag": 1 }, "blue": { "mu": 0.4, "tag": -1 }, "green": { "tag": 0.3 } },
            "signals": { "scent": "a*tag" },
            "flow": { "spread": 0.3, "attraction": { "a": "6*bump(u, mu, 0.1) + 2*s*tag - 2*c^2", "b": "tag*u" }, "strength": "tag*s*6" }
            """, """, "s": [ { "kernel": "near", "from": "scent" } ]""")),
        ("matter stays the same amount", gpu => Conservation(gpu, "matter stays the same amount", new SimulationModel(Species(256, sameRule: true)))),
        ("species keep the same amount", gpu => Conservation(gpu, "species keep the same amount", new SimulationModel(Species(256)))),
        ("chance decides fairly between species", FairDice),
        ("mirror image of species", SpeciesSymmetry),
        ("repeated run of species", SpeciesRepeatability),
        ("mirror image of a chiral world", MirrorSymmetry),
        ("quarter turn of a chiral world", RotationSymmetry),
        ("mirror image of a chiral volume", gpu => VolumeSymmetry(gpu, "mirror image of a chiral volume", -1, (x, y, z) => ((VolumeSize - x) % VolumeSize, y, z))),
        ("turned chiral volume", gpu => VolumeSymmetry(gpu, "turned chiral volume", 1, (x, y, z) => (y, z, x))),
        ("repeated run", Repeatability),
        ("invalid numbers are reported", NanIsVisible),
    ];

    private static (string, Func<GpuContext, SelfTestResult>) Step(string name, Recipe recipe, int worlds = 1, int? sharedMemoryLimit = null) =>
        (name, gpu =>
        {
            var model = new SimulationModel(recipe);
            using var engine = new Engine(gpu, model.Structure, model.Grid, worlds, sharedMemoryLimit);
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
        int width = model.Width, height = model.Height, depth = model.Grid.Depth, cells = model.Grid.Cells;
        var recipe = model.Recipe;
        bool volume = recipe.World.IsVolume;
        var kernels = model.Structure.Slots.Select(model.SpatialKernel).ToArray();
        var symbols = recipe.Channels.Concat(recipe.Params.Keys).Select(n => new Symbol(n, ValueKind.Scalar, n))
            .Concat(recipe.Potentials.Select(p => new Symbol(p.Key, RecipeValidator.KindOf(recipe, p.Value), p.Key))).ToArray();
        var growth = recipe.Channels.Select(c => Expression.Parse(recipe.Growth[c], symbols, volume)).ToArray();
        var random = new Random(1);
        double worst = 0;
        int unclamped = 0;

        for (int n = 0; n < probes; n++)
        {
            int x = random.Next(width), y = random.Next(height), z = volume ? random.Next(depth) : 0;
            var sums = new double[model.Structure.Potentials];
            for (int k = 0; k < kernels.Length; k++)
            {
                var (kernel, slot) = (kernels[k], model.Structure.Slots[k]);
                for (int dz = -kernel.DepthRadius; dz <= kernel.DepthRadius; dz++)
                    for (int dy = -kernel.Radius; dy <= kernel.Radius; dy++)
                        for (int dx = -kernel.Radius; dx <= kernel.Radius; dx++)
                            sums[slot.Potential] += kernel.Components[0][kernel.IndexOf(dx, dy, dz)]
                                * before[slot.Input * cells + ((z - dz + depth) % depth * height + (y - dy + height) % height) * width + (x - dx + width) % width];
            }

            var values = new Dictionary<string, Value>();
            foreach (var (name, value) in recipe.Params) values[name] = value;
            for (int c = 0; c < recipe.Channels.Length; c++) values[recipe.Channels[c]] = before[c * cells + (z * height + y) * width + x];
            int next = 0;
            foreach (var (name, terms) in recipe.Potentials)
                values[name] = RecipeValidator.KindOf(recipe, terms) == ValueKind.Scalar
                    ? new Value(sums[next++])
                    : new Value(sums[next++], sums[next++], volume ? sums[next++] : 0);

            for (int c = 0; c < recipe.Channels.Length; c++)
            {
                int i = c * cells + (z * height + y) * width + x;
                double expected = Math.Clamp(before[i] + recipe.World.Dt * growth[c].Evaluate(v => values[v]).X, 0, 1);
                if (expected is > 0 and < 1) unclamped++;
                double difference = Math.Abs(expected - after[i]);
                if (!(difference <= worst)) worst = difference; // also lets NaN through
            }
        }
        // a formula that saturates everywhere would hide any error
        return unclamped * 2 >= probes * recipe.Channels.Length ? worst : double.NaN;
    }

    private static (string, Func<GpuContext, SelfTestResult>) Flow(string name, Recipe recipe, int? sharedMemoryLimit = null) =>
        (name, gpu =>
        {
            var model = new SimulationModel(recipe);
            var before = model.BuildInitialState();
            using var engine = new Engine(gpu, model.Structure, model.Grid, 1, sharedMemoryLimit);
            engine.Load(0, model, before);
            engine.Step(1);
            var after = engine.ReadState();
            var (matter, arrivals) = new FlowReference(model).Step(before);
            double error = 0, moved = 0;
            for (int i = 0; i < matter.Length; i++)
            {
                double difference = Math.Abs(matter[i] - after[i]);
                if (!(difference <= error)) error = difference; // also lets NaN through
                moved = Math.Max(moved, Math.Abs(matter[i] - before[i]));
            }
            // the rule in a cell must be the one of some matter that arrived there, or the old one where nothing arrived
            int strangers = arrivals.Where((from, i) => model.Carried.Length > 0 && !(from.Any(f => f.Chance > 0)
                ? from.Any(f => f.Chance > 0 && SameRule(model, before, f.From, after, i)) : SameRule(model, before, i, after, i))).Count();
            return new SelfTestResult(name, moved > 0.05 && strangers == 0 ? error : double.NaN, StepTolerance,
                $"{engine.DispatchesPerStep} dispatches per step, {strangers} cells with a rule from nowhere");
        });

    private static bool SameRule(SimulationModel model, float[] a, int cellA, float[] b, int cellB)
    {
        int cells = model.Width * model.Height;
        return Enumerable.Range(model.Recipe.Channels.Length, model.Carried.Length).All(p => a[p * cells + cellA] == b[p * cells + cellB]);
    }

    private static SelfTestResult Conservation(GpuContext gpu, string name, SimulationModel model)
    {
        const int steps = 2000;
        var before = model.BuildInitialState();
        using var engine = Engine.Create(gpu, model, before);
        engine.Step(steps);
        int cells = model.Width * model.Height;
        double Mass(float[] state) => state.Take(cells).Sum(v => (double)v);
        var after = engine.ReadState();
        return new SelfTestResult(name, Math.Abs(Mass(after) / Mass(before) - 1), 1e-4, $"share gained or lost after {steps} steps");
    }

    /// <summary>In many cells that both species reach, each must win as often as its mass and strength say.</summary>
    private static SelfTestResult FairDice(GpuContext gpu)
    {
        var model = new SimulationModel(Species(64));
        int cells = model.Width * model.Height;
        var reference = new FlowReference(model);
        var state = model.BuildInitialState();
        using var engine = Engine.Create(gpu, model, state);
        const int steps = 25, groups = 5;
        double[] expected = new double[groups], variance = new double[groups], seen = new double[groups];
        for (int n = 0; n < steps; n++)
        {
            var (_, arrivals) = reference.Step(state);
            engine.Step(1);
            var after = engine.ReadState();
            for (int i = 0; i < cells; i++)
            {
                double total = arrivals[i].Sum(f => f.Chance), red = arrivals[i].Where(f => state[cells + f.From] > 0).Sum(f => f.Chance) / total;
                if (!(total > 0) || red is < 0.001 or > 0.999) continue;
                int group = (int)(red * groups);
                expected[group] += red;
                variance[group] += red * (1 - red);
                if (after[cells + i] > 0) seen[group]++;
            }
            state = after;
        }
        double worst = Enumerable.Range(0, groups).Max(g => variance[g] < 20 ? double.NaN : Math.Abs(seen[g] - expected[g]) / Math.Sqrt(variance[g]));
        return new SelfTestResult("chance decides fairly between species", worst, 3.5,
            $"standard deviations between {string.Join(", ", expected.Select(v => v.ToString("0")))} expected and {string.Join(", ", seen)} seen wins");
    }

    /// <summary>Matter that carries different rules but never meets has no use for dice, so its mirror image must stay exact.</summary>
    private static SelfTestResult SpeciesSymmetry(GpuContext gpu)
    {
        const int size = 256;
        var recipe = Species(size);
        recipe.Init = new SpotsInit
        {
            Spots = [Spot(60, 70, 14, "red"), Spot(170, 90, 11, "blue"), Spot(100, 190, 12, "red"), Spot(128, 220, 10, "red")],
        };
        var model = new SimulationModel(recipe);
        var start = model.BuildInitialState();
        float[] Mirror(float[] s) => Rearrange(s, size, (x, y) => ((size - x) % size, y));
        // what empty cells carry depends on faint traces, so only matter is compared
        return CompareRuns(gpu, "mirror image of species", model, start, model, Mirror(start), s => Mirror(s)[..(size * size)]);

        static SpotSpec Spot(double x, double y, double radius, string species) =>
            new() { X = x, Y = y, Radius = radius, Species = species, Values = new() { ["a"] = 0.7 } };
    }

    private static SelfTestResult SpeciesRepeatability(GpuContext gpu)
    {
        const int steps = 200;
        var model = new SimulationModel(Species(256));
        using var once = Engine.Create(gpu, model);
        using var again = Engine.Create(gpu, model);
        once.Step(steps);
        for (int i = 0; i < steps / 10; i++) again.Step(10);
        return new SelfTestResult("repeated run of species", Largest(once.ReadState(), again.ReadState()), 0, $"after {steps} steps, must be identical");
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

    private const int VolumeSize = 64;

    /// <param name="hand">-1: the world has the opposite handedness.</param>
    private static SelfTestResult VolumeSymmetry(GpuContext gpu, string name, int hand, Func<int, int, int, (int X, int Y, int Z)> source)
    {
        var model = new SimulationModel(ChiralVolume(100, PatchesInVolume));
        var other = hand == 1 ? model : new SimulationModel(ChiralVolume(-100, PatchesInVolume));
        var start = model.BuildInitialState();
        return CompareRuns(gpu, name, model, start, other, Move(start), Move);

        float[] Move(float[] state)
        {
            const int cells = VolumeSize * VolumeSize * VolumeSize;
            var result = new float[state.Length];
            for (int i = 0; i < state.Length; i++)
            {
                int cell = i % cells;
                var (x, y, z) = source(cell % VolumeSize, cell / VolumeSize % VolumeSize, cell / VolumeSize / VolumeSize);
                result[i] = state[i - cell + (z * VolumeSize + y) * VolumeSize + x];
            }
            return result;
        }
    }

    /// <summary>Also fails when nothing happens, or when two different rules do the same, because then the comparison would prove nothing.</summary>
    private static SelfTestResult CompareRuns(
        GpuContext gpu, string name, SimulationModel a, float[] startA, SimulationModel b, float[] startB, Func<float[], float[]> transform)
    {
        const int steps = 10;
        using var first = Engine.Create(gpu, a, startA);
        using var second = Engine.Create(gpu, b, startB);
        first.Step(steps);
        second.Step(steps);
        double moved = Largest(startA, first.ReadState());
        if (a != b)
        {
            using var untransformed = Engine.Create(gpu, b, startA);
            untransformed.Step(steps);
            moved = Math.Min(moved, Largest(untransformed.ReadState(), first.ReadState()));
        }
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
              "schema": 1, "name": "self-test", "world": { "size": [{{string.Join(", ", size)}}], "dt": 0.2 },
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

    private const string PatchesInVolume = """{ "type": "patches", "count": 12, "radius": [10, 20], "grain": [3, 8] }""";

    /// <summary>Handedness in a volume needs three directions.</summary>
    private static Recipe ChiralVolume(double kappa, string init) => RecipeFile.Parse(FormattableString.Invariant($$"""
        {
          "schema": 1, "name": "self-test", "world": { "size": [{{VolumeSize}}, {{VolumeSize}}, {{VolumeSize}}], "dt": 0.2 },
          "channels": ["a", "b"],
          "kernels": {
            "near": { "rings": [ { "r": 4, "width": 2 } ] },
            "dir": { "rings": [ { "r": 4, "width": 2 } ], "angular": 1 }, "far": { "rings": [ { "r": 9, "width": 1.5 } ], "angular": 1 }
          },
          "potentials": {
            "u": [ { "kernel": "near", "from": "a" }, { "kernel": "near", "from": "b", "weight": -0.4 } ],
            "v": [ { "kernel": "near", "from": "b" } ],
            "Da": [ { "kernel": "dir", "from": "a" } ], "Db": [ { "kernel": "dir", "from": "b" } ], "Fa": [ { "kernel": "far", "from": "a" } ]
          },
          "params": { "kappa": {{kappa}}, "sigma": 0.2 },
          "growth": {
            "a": "bump(u + kappa*triple(Da, Db, Fa), 0.3, sigma)",
            "b": "bump(v + dot(Da, Db), 0.4, sigma) - 0.1*length(Da - 2*Db) + 0.3*length(cross(Da, 3*Fa))"
          },
          "init": {{init}}
        }
        """));

    /// <summary>Two channels a and b in a small world, for the slow reference.</summary>
    private static Recipe Moving(string rule, string potentials = "") => RecipeFile.Parse($$"""
        {
          "schema": 1, "name": "self-test", "world": { "size": [64, 64], "dt": 0.4 }, "channels": ["a", "b"],
          "kernels": { "near": { "rings": [ { "r": 5, "width": 2 } ] }, "dir": { "rings": [ { "r": 4, "width": 2 } ], "angular": 1 }, "here": { "rings": [ { "r": 0, "width": 1 } ] } },
          "potentials": { "c": [ { "kernel": "here", "from": "a" } ], "u": [ { "kernel": "near", "from": "a" }, { "kernel": "near", "from": "b", "weight": 0.3 } ], "v": [ { "kernel": "dir", "from": "b" } ]{{potentials}} },
          "params": { "mu": 0.3 },
          {{rule}},
          "init": { "type": "patches", "count": 9, "radius": [8, 16], "grain": [2, 5] }
        }
        """);

    /// <summary>Two species that share one channel and meet.</summary>
    private static Recipe Species(int size, bool sameRule = false) => RecipeFile.Parse($$"""
        {
          "schema": 1, "name": "self-test", "world": { "size": [{{size}}, {{size}}], "dt": 0.3 }, "channels": ["a"],
          "kernels": { "near": { "rings": [ { "r": 5, "width": 2 } ] }, "here": { "rings": [ { "r": 0, "width": 1 } ] } },
          "potentials": { "c": [ { "kernel": "here", "from": "a" } ], "u": [ { "kernel": "near", "from": "a" } ], "s": [ { "kernel": "near", "from": "scent" } ] },
          "params": { "mu": 0.3, "tag": 1 },
          "signals": { "scent": "a*tag" },
          {{(sameRule ? "" : """ "species": { "red": { "tag": 1 }, "blue": { "tag": -1, "mu": 0.2 } }, """)}}
          "flow": { "spread": 0.3, "attraction": { "a": "4*bump(u, mu, 0.1) - 2*c^2" }{{(sameRule ? "" : """, "strength": "2*tag*s" """)}} },
          "init": { "type": "patches", "count": {{size * size / 400}}, "radius": [8, 16], "grain": [2, 5] }
        }
        """);

    private static Recipe Profile() => RecipeFile.Parse("""
        {
          "schema": 1, "name": "self-test", "world": { "size": [128, 128], "dt": 0.2 }, "channels": ["a"],
          "kernels": { "disc": { "profile": "sigmoid(6 - r, 0, 0.5)", "cutoff": 9 } },
          "potentials": { "u": [ { "kernel": "disc", "from": "a" } ] },
          "growth": { "a": "bump(u, 0.5, 0.1)" }, "init": { "type": "noise" }
        }
        """);
}
