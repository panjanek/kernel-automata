using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;
using KernelAutomata.Core.Search;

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

    // ---------- bodies ----------

    private static readonly Grid World = new(64, 48, 40);

    /// <summary>The body in the drawing; its middle is placed close to a corner of the world, so it reaches across the edges.</summary>
    private static BlobMap Find(Func<double, double, double, bool> inside, int x0 = 2, int y0 = 3, int z0 = 38)
    {
        var matter = new byte[World.Cells];
        for (int dz = -20; dz < 20; dz++)
            for (int dy = -24; dy < 24; dy++)
                for (int dx = -32; dx < 32; dx++)
                    if (inside(dx, dy, dz))
                        matter[((z0 + dz + 40) % 40 * 48 + (y0 + dy + 48) % 48) * 64 + (x0 + dx + 64) % 64] = 200;
        return BlobFinder.Find(matter, 0, World, 1);
    }

    private static double Radius(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

    [Test]
    public void DescribesABall()
    {
        var ball = Find((x, y, z) => Radius(x, y, z) < 9).Blobs.Single();
        Assert.That((ball.X, ball.Y, ball.Z), Is.EqualTo((2.0, 3.0, 38.0)));
        Assert.That(ball.Area, Is.EqualTo(4.0 / 3 * Math.PI * 729).Within(5).Percent);
        Assert.That(ball.Elongation, Is.EqualTo(1).Within(0.02));
        Assert.That(ball.Stretch, Is.EqualTo(1).Within(0.2));
        Assert.That((ball.Holes, ball.Meshes, ball.Spans), Is.EqualTo((0, 0, false)));
    }

    [Test]
    public void TellsShellTorusRodAndPlateApart()
    {
        var shell = Find((x, y, z) => Radius(x, y, z) is > 9 and < 12).Blobs.Single();
        Assert.That((shell.Holes, shell.Meshes), Is.EqualTo((1, 0)));

        var torus = Find((x, y, z) => Math.Pow(Math.Sqrt(x * x + z * z) - 11, 2) + y * y < 10).Blobs.Single();
        Assert.That((torus.Holes, torus.Meshes), Is.EqualTo((0, 1)));

        var rod = Find((x, y, z) => Math.Abs(x) < 25 && y * y + z * z < 10).Blobs.Single();
        Assert.That(rod.Elongation, Is.GreaterThan(7));
        Assert.That(rod.Stretch, Is.GreaterThan(2));
        Assert.That((rod.Holes, rod.Meshes, rod.Spans), Is.EqualTo((0, 0, false)));

        Assert.That(Find((x, y, z) => Math.Abs(y) < 3).Blobs.Single().Spans, Is.True);
    }

    [Test]
    public void BumpsDoNotMakeAWorm()
    {
        // twelve bumps in the directions of an icosahedron
        const double g = 1.618034;
        (double X, double Y, double Z)[] bumps = [.. from a in new[] { -1, 1 } from b in new[] { -g, g } from p in new (double, double, double)[] { (0, a, b), (a, b, 0), (b, 0, a) } select p];
        var virus = Find((x, y, z) => Radius(x, y, z) < 9 || bumps.Any(b => Radius(x - 5.8 * b.X, y - 5.8 * b.Y, z - 5.8 * b.Z) < 3)).Blobs.Single();
        Assert.That(virus.Stretch, Is.LessThan(2));
        var worm = Find((x, y, z) => Math.Pow(Radius(x, 0, z) - 11, 2) + y * y < 10 && (x > 0 || z > 0)).Blobs.Single(); // three quarters of a ring
        Assert.That(worm.Stretch, Is.GreaterThan(2));
    }

    [Test]
    public void WhatACavityContainsBelongsToTheCreature()
    {
        var cell = Find((x, y, z) => Radius(x, y, z) is < 4 or > 10 and < 13);
        Assert.That(cell.Blobs, Has.Count.EqualTo(1));
        Assert.That(cell.Labels.Count(l => l == 1), Is.EqualTo(cell.Blobs[0].Area));
        Assert.That(cell.Blobs[0].Holes, Is.EqualTo(1));

        var strangers = Find((x, y, z) => Radius(x + 12, y, z) < 5 || Radius(x - 12, y, z) < 6);
        Assert.That(strangers.Blobs, Has.Count.EqualTo(2));
    }

    [Test]
    public void ElongationDoesNotDependOnTheDirection()
    {
        // half axes 15, 7 and 5, the longest along (1, 1, 1), the shortest along (1, -1, 0)
        var tilted = Find((x, y, z) =>
        {
            double along = (x + y + z) / Math.Sqrt(3), across = (x - y) / Math.Sqrt(2), other = (x + y - 2 * z) / Math.Sqrt(6);
            return along * along / 225 + other * other / 49 + across * across / 25 < 1;
        }).Blobs.Single();
        Assert.That(tilted.Elongation, Is.EqualTo(3).Within(0.05));
    }

    /// <summary>A ball on a screw line around the z axis, which also wraps around the world.</summary>
    [TestCase(1)]
    [TestCase(-1)]
    public void TellsRightScrewsFromLeftOnes(int hand)
    {
        const double degreesPerStep = 12, climb = 0.5, radius = 8;
        var tracker = new CreatureTracker(World, 1, 1);
        for (int t = 0; t <= 60; t++)
        {
            double angle = hand * t * degreesPerStep * Math.PI / 180, cx = 20 + radius * Math.Cos(angle), cy = 20 + radius * Math.Sin(angle), cz = 5 + climb * t;
            var matter = new byte[World.Cells];
            for (int i = 0; i < matter.Length; i++)
            {
                double z = i / (64 * 48) - cz;
                z -= 40 * Math.Round(z / 40);
                double r = Radius(i % 64 - cx, i / 64 % 48 - cy, z);
                matter[i] = (byte)(255 * Math.Clamp(5 - r, 0, 1));
            }
            tracker.Add(t, BlobFinder.Find(matter, 0, World, 1));
        }
        var motion = tracker.Alive.Single().MotionOf(1, wholeLife: true);
        Assert.That(tracker.Alive.Single().Last.Z, Is.EqualTo(35).Within(0.2), "paths do not wrap");
        Assert.That(motion.Drift, Is.EqualTo(climb).Within(0.02));
        Assert.That(motion.Speed, Is.EqualTo(Math.Sqrt(climb * climb + Math.Pow(radius * degreesPerStep * Math.PI / 180, 2))).Within(0.05));
        // the direction of flight changes a little less than the angle around the axis, because the creature also climbs
        Assert.That(motion.Turning, Is.EqualTo(hand * degreesPerStep).Within(2));
    }

    // ---------- files ----------

    [Test]
    public void SavedStatesKeepTheirDepth()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ka-volume-{Guid.NewGuid():N}.npz");
        try
        {
            var state = Enumerable.Range(0, 2 * 5 * 3 * 4).Select(i => i / 128f).ToArray();
            Npz.Write(path, state, 2, new Grid(4, 3, 5));
            var (read, channels, grid) = Npz.Read(path);
            Assert.That((channels, grid), Is.EqualTo((2, new Grid(4, 3, 5))));
            Assert.That(read, Is.EqualTo(state));
        }
        finally { File.Delete(path); }
    }

    // ---------- creatures ----------

    private static Recipe Empty() => RecipeFile.Parse(TestRecipes.Minimal, ["world.size=[64,64,64]"]);

    private static float[] StartOf(Recipe recipe) => new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(recipe))).BuildInitialState();

    /// <summary>One bright cell, given by its distance from the middle, in a patch of 9³ cells and two channels.</summary>
    private static Patch Dot(int dx, int dy, int dz)
    {
        var values = new float[2 * 9 * 9 * 9];
        values[((4 + dz) * 9 + 4 + dy) * 9 + 4 + dx] = 1;
        return new Patch(2, 9, 9, 1, values) { Depth = 9 };
    }

    [TestCase(0, 0, 1, 0, 3, 0)] // x goes to y: clockwise for the viewer, who looks along z
    [TestCase(0, 1, 0, 0, 0, -3)]
    [TestCase(1, 0, 0, 3, 0, 0)]
    [TestCase(1, 1, 0, 1.5, 1.5, -2.12132)] // turned out of the grid
    public void TurnsACreatureAroundAnyAxis(double ax, double ay, double az, double x, double y, double z)
    {
        var recipe = SurvivalTest.Alone(Empty(), Dot(3, 0, 0))!;
        ((CreatureInit)recipe.Init).Places = [new PlaceSpec { X = 20.5, Y = 30.5, Z = 63.5, Angle = 90, Axis = [2 * ax, 2 * ay, 2 * az] }];
        var state = StartOf(recipe);
        double sum = state.Sum();
        double Middle(Func<int, double> place) => Enumerable.Range(0, 64 * 64 * 64).Where(i => state[i] > 0).Sum(i => state[i] * place(i)) / sum;
        Assert.That(sum, Is.EqualTo(1).Within(0.25));
        Assert.That((Middle(i => i % 64 - 20), Middle(i => i / 64 % 64 - 30), Middle(i => Math.IEEERemainder(i / 4096 - 63, 64))), Is.EqualTo((x, y, z)).Within(0.15));
    }

    [Test]
    public void ACutOutCreatureIsTheSameInItsRecipe()
    {
        // two balls of different size stuck together, across the edges of the world, and a stranger that must stay behind
        var state = new float[2 * World.Cells];
        for (int i = 0; i < World.Cells; i++)
        {
            double Far(double x, double y, double z) => Radius(Math.IEEERemainder(i % 64 - x, 64), Math.IEEERemainder(i / 64 % 48 - y, 48), Math.IEEERemainder(i / 3072 - z, 40));
            if (Far(1, 2, 39) < 5 || Far(6, 4, 2) < 3) state[World.Cells + i] = 0.8f;
            if (Far(33, 24, 20) < 4) state[i] = 1;
        }
        var map = BlobFinder.Find(Metrics.Matter(state, 2, World.Cells), 0, World, 1);
        var patch = Cutout.Take(state, 2, World, 1, map, Enumerable.Range(0, 2).MaxBy(b => map.Blobs[b].Area))!;
        Assert.That((patch.Width % 2, patch.Height % 2, patch.Depth % 2), Is.EqualTo((0, 0, 0)));
        Assert.That(patch.Values.Sum(), Is.EqualTo(state[World.Cells..].Sum()).Within(1e-3));

        var start = StartOf(SurvivalTest.Alone(Empty(), patch)!);
        Assert.That(start.Sum(), Is.EqualTo(patch.Values.Sum()).Within(0.01));
        for (int z = 0; z < patch.Depth; z++)
            for (int y = 0; y < patch.Height; y++)
                for (int x = 0; x < patch.Width; x++)
                    Assert.That(start[((64 + 32 - patch.Depth / 2 + z) * 64 + 32 - patch.Height / 2 + y) * 64 + 32 - patch.Width / 2 + x],
                        Is.EqualTo(patch.Values[((patch.Depth + z) * patch.Height + y) * patch.Width + x]).Within(1e-6));
        Assert.That(StartOf(SurvivalTest.Alone(Empty(), patch, angle: 50, noise: 0.3, seed: 3)!).Sum(), Is.EqualTo(patch.Values.Sum()).Within(5).Percent);
    }

    [TestCase("init.patch.size=[9,9]", "depth")]
    [TestCase("init.places.0.axis=[0,0,0]", "axis")]
    [TestCase("world.size=[256,256]", "init.patch.size")]
    public void RejectsCreaturesOfAnotherWorld(string change, string complaint)
    {
        string json = RecipeFile.ToJson(SurvivalTest.Alone(Empty(), Dot(1, 0, 0))!);
        Assert.That(() => RecipeFile.Parse(json, [change]), Throws.TypeOf<RecipeException>().With.Message.Contains(complaint));
    }
}
