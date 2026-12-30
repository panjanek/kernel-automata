using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Tests;

/// <summary>Worlds with three dimensions.</summary>
public class VolumeTests
{
    /// <summary>Like <see cref="TestRecipes.Minimal"/>, with one more axis.</summary>
    private const string Minimal = """
        {
          "schema": 1, "name": "volume", "world": { "size": [128, 64, 64], "dt": 0.1 },
          "channels": ["a", "b"],
          "kernels": { "shell": { "rings": [ { "r": 5, "width": 1.5 } ] }, "arrow": { "rings": [ { "r": 5, "width": 1.5 } ], "angular": 1 } },
          "potentials": { "u": [ { "kernel": "shell", "from": "a" } ], "to_a": [ { "kernel": "arrow", "from": "a" } ], "to_b": [ { "kernel": "arrow", "from": "b" } ] },
          "params": { "mu": 0.2, "sigma": 0.03 },
          "growth": { "a": "bump(u, mu, sigma)", "b": "triple(to_a, to_b, cross(to_a, to_b)) - b" },
          "init": { "type": "patches", "seed": 7, "count": 6, "radius": [5, 12] }
        }
        """;

    private static SampledKernel Sample(double scale, int angular = 0, SkewSpec? skew = null) =>
        KernelSampler.Sample(new KernelSpec { Rings = [new RingSpec { R = 5, Width = 1.5 }], Angular = angular, Skew = skew }, scale, volume: true);

    [Test]
    public void ShellKernelAddsUpToItsWeight([Values(1, 2)] double scale)
    {
        var kernel = Sample(scale);
        Assert.That(kernel.Components[0], Has.Length.EqualTo(kernel.Side * kernel.Side * kernel.Side));
        Assert.That(kernel.Components[0].Sum(), Is.EqualTo(1).Within(1e-9));
    }

    [Test]
    public void VectorKernelPointsTowardsMatterAlongEveryAxis()
    {
        var kernel = Sample(1, angular: 1);
        Assert.That(kernel.Components, Has.Length.EqualTo(3));
        // a cell sees matter at x - dx, so matter on the side of larger coordinates has a negative offset
        Assert.That(new[] { kernel.Components[0][kernel.IndexOf(-5, 0, 0)], kernel.Components[1][kernel.IndexOf(0, -5, 0)], kernel.Components[2][kernel.IndexOf(0, 0, -5)] },
            Has.All.GreaterThan(0).And.All.EqualTo(kernel.Components[0][kernel.IndexOf(-5, 0, 0)]).Within(1e-12));
        foreach (var component in kernel.Components)
            Assert.That(component.Reverse().Select(v => -v), Is.EqualTo(component).Within(1e-12));
    }

    [Test]
    public void SkewMovesWeightInItsDirection()
    {
        double[] plain = Sample(1).Components[0], lopsided = Sample(1, skew: new SkewSpec { Angle = 90, Amount = 0.5 }).Components[0];
        var kernel = Sample(1);
        Assert.That(lopsided.Sum(), Is.EqualTo(1).Within(1e-9));
        Assert.That(lopsided[kernel.IndexOf(0, -5, 0)], Is.EqualTo(1.5 * plain[kernel.IndexOf(0, -5, 0)]).Within(1e-12));
        Assert.That(lopsided[kernel.IndexOf(0, 0, 5)], Is.EqualTo(plain[kernel.IndexOf(0, 0, 5)]).Within(1e-12));
    }

    private static double Evaluate(string text) => Expression.Parse(text,
        [new("p", ValueKind.Vector, "p"), new("q", ValueKind.Vector, "q"), new("s", ValueKind.Vector, "s")], volume: true)
        .Evaluate(name => name switch { "p" => new Value(1, 2, 3), "q" => new Value(-2, 0, 5), _ => new Value(4, 1, 1) }).X;

    [TestCase("dot(p, q)", 13)]
    [TestCase("length(2*p - q)", 5.74456264653803)] // (4, 4, 1)
    [TestCase("dot(cross(p, q), s)", 33)] // (10, -11, 4) . (4, 1, 1)
    [TestCase("triple(p, q, s)", 33)]
    [TestCase("triple(q, p, s)", -33)]
    [TestCase("triple(p, q, p)", 0)]
    public void VectorsHaveThreeComponents(string text, double expected) => Assert.That(Evaluate(text), Is.EqualTo(expected).Within(1e-9));

    [Test]
    public void TripleNeedsAVolume() =>
        Assert.That(() => Expression.Parse("triple(p, p, p)", [new Symbol("p", ValueKind.Vector, "p")]),
            Throws.TypeOf<ExpressionException>().With.Message.Contains("three dimensions"));

    [Test]
    public void StartingStateIsTheSameAtEveryScale(
        [Values("""{"type":"noise","seed":3,"grain":[2,4]}""", """{"type":"patches","seed":3,"count":9,"radius":[5,20]}""",
            """{"type":"spots","spots":[{"x":20,"y":30,"z":40,"radius":9,"values":{"a":0.5}}]}""")] string init)
    {
        var recipe = RecipeFile.Parse(Minimal, ["init=" + init, "world.size=[64,64,64]"]);
        SimulationModel one = new(recipe), two = new(recipe, 2);
        float[] small = one.BuildInitialState(), large = two.BuildInitialState();
        Assert.That(small.Count(v => v > 0), Is.GreaterThan(2000));
        for (int i = 0; i < one.Grid.Cells; i++)
        {
            int x = i % 64, y = i / 64 % 64, z = i / 4096;
            if (large[((2 * z + 1) * 128 + 2 * y) * 128 + 2 * x + 1] != small[i]) Assert.Fail($"differs at {x}, {y}, {z}");
        }
        // layers must not repeat each other
        Assert.That(small[(20 * 4096)..(21 * 4096)], Is.Not.EqualTo(small[(40 * 4096)..(41 * 4096)]));
    }

    [TestCase("world.size=[64,64]", "three dimensions")] // the formulas use triple
    [TestCase("world.size=[64,64,64,64]", "[width, height, depth]")]
    [TestCase("kernels.arrow.angular=2", "0 or 1")]
    [TestCase("growth.b=cross(to_a, to_b)", "triple")]
    [TestCase("flow={\"spread\":1,\"attraction\":{\"a\":\"u\"}}", "flat worlds")]
    public void ExplainsWhatDoesNotWork(string change, string hint) =>
        Assert.That(() => RecipeFile.Parse(Minimal, [change]), Throws.TypeOf<RecipeException>().With.Message.Contains(hint));

    [Test]
    public void SizeIsLimited() =>
        Assert.That(() => new SimulationModel(RecipeFile.Parse(Minimal), 8), Throws.TypeOf<RecipeException>().With.Message.Contains("64 to 512"));
}
