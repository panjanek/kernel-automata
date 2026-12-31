using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;
using KernelAutomata.Core.Search;

namespace KernelAutomata.Tests;

public class SearchTests
{
    private const int Size = 128;

    private static Recipe Minimal(params string[] overrides) => RecipeFile.Parse(TestRecipes.Minimal, overrides);

    /// <summary>A lopsided creature of two channels.</summary>
    private static Patch Comma()
    {
        const int W = 12, H = 8;
        var values = new float[2 * W * H];
        for (int i = 0; i < values.Length; i++) values[i] = i % 7 * 36 / 255f;
        return new Patch(2, W, H, 1, values);
    }

    private static float[] StartOf(Recipe recipe, double scale = 1) => new SimulationModel(recipe, scale).BuildInitialState();

    [Test]
    public void CreatureSurvivesBeingStoredInARecipe()
    {
        var comma = Comma();
        var recipe = RecipeFile.Parse(RecipeFile.ToJson(SurvivalTest.Alone(Minimal(), comma)!));
        int size = recipe.World.Size[0];
        var state = StartOf(recipe);
        for (int c = 0; c < 2; c++)
            for (int y = 0; y < comma.Height; y++)
                for (int x = 0; x < comma.Width; x++)
                    Assert.That(state[(c * size + size / 2 - comma.Height / 2 + y) * size + size / 2 - comma.Width / 2 + x],
                        Is.EqualTo(comma.Values[(c * comma.Height + y) * comma.Width + x]).Within(1e-6));
        Assert.That(state.Sum(), Is.EqualTo(comma.Values.Sum()).Within(0.01));
    }

    [Test]
    public void QuarterTurnIsClockwiseInThePicture()
    {
        // one bright pixel to the right of the middle ends up below it
        var values = new float[2 * 9 * 9];
        values[4 * 9 + 7] = 1;
        var recipe = SurvivalTest.Alone(Minimal(), new Patch(2, 9, 9, 1, values), angle: 90)!;
        ((CreatureInit)recipe.Init).Places = [new PlaceSpec { X = 100.5, Y = 50.5, Angle = 90 }];
        var state = StartOf(recipe);
        Assert.That(state[53 * recipe.World.Size[0] + 100], Is.EqualTo(1).Within(1e-6));
        Assert.That(state.Sum(), Is.EqualTo(1).Within(1e-6));
    }

    [Test]
    public void MirroredCopyIsTheMirrorImage()
    {
        var recipe = SurvivalTest.Alone(Minimal(), Comma())!;
        int size = recipe.World.Size[0], rows = 2 * size;
        var plain = StartOf(recipe);
        ((CreatureInit)recipe.Init).Places = [new PlaceSpec { X = size / 2, Y = size / 2, Mirror = true }];
        var mirrored = StartOf(RecipeFile.Parse(RecipeFile.ToJson(recipe)));
        Assert.That(mirrored, Is.Not.EqualTo(plain));
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < size; x++)
                Assert.That(mirrored[y * size + x], Is.EqualTo(plain[y * size + size - 1 - x]).Within(1e-6));
    }

    [Test]
    public void DifferentCreaturesShareAWorld()
    {
        var recipe = SurvivalTest.Alone(Minimal(), Comma())!;
        var init = (CreatureInit)recipe.Init;
        init.Patches = new() { ["dot"] = new Patch(2, 2, 2, 1, [1, 1, 1, 1, 0, 0, 0, 0]).ToSpec() };
        init.Places = [new PlaceSpec { X = 20, Y = 20, Creature = "dot" }, new PlaceSpec { X = 90, Y = 60 }];
        var state = StartOf(RecipeFile.Parse(RecipeFile.ToJson(recipe)));
        int size = recipe.World.Size[0];
        Assert.That(new[] { state[19 * size + 19], state[20 * size + 20], state[20 * size + 21] }, Is.EqualTo(new[] { 1f, 1f, 0f }));
        Assert.That(state.Sum(), Is.EqualTo(4 + Comma().Values.Sum()).Within(0.01));

        init.Places[0].Creature = "cat";
        Assert.That(() => RecipeFile.Parse(RecipeFile.ToJson(recipe)), Throws.TypeOf<RecipeException>().With.Message.Contains("cat"));
        init.Places[0].Creature = "dot";
        init.Patches["dot"].Data = "nonsense";
        Assert.That(() => RecipeFile.Parse(RecipeFile.ToJson(recipe)), Throws.TypeOf<RecipeException>().With.Message.Contains("init.patches.dot"));
    }

    [Test]
    public void CreatureKeepsItsSizeAtOtherScalesAndWhenDisturbed()
    {
        var recipe = SurvivalTest.Alone(Minimal(), Comma(), angle: 30, noise: 0.3, seed: 5)!;
        double plain = StartOf(SurvivalTest.Alone(Minimal(), Comma())!).Sum();
        Assert.That(StartOf(recipe).Sum(), Is.EqualTo(plain).Within(0.1 * plain));
        Assert.That(StartOf(recipe, 2).Sum() / 4, Is.EqualTo(plain).Within(0.1 * plain));
        Assert.That(StartOf(recipe), Is.Not.EqualTo(StartOf(SurvivalTest.Alone(Minimal(), Comma(), 30)!)));
    }

    [Test]
    public void CreatureCutOutOfASharperWorldKeepsItsSize()
    {
        var values = new float[2 * 40 * 40];
        Array.Fill(values, 1, 0, 40 * 40); // 20 x 20 units at 2 pixels per unit
        var recipe = SurvivalTest.Alone(Minimal(), new Patch(2, 40, 40, 2, values))!;
        Assert.That(StartOf(recipe).Sum(), Is.EqualTo(20 * 20).Within(1e-3));
        Assert.That(StartOf(recipe, 2).Sum(), Is.EqualTo(40 * 40).Within(1e-3));
    }

    [TestCase("init.patch.data=nonsense")]
    [TestCase("init.patch.size=[12,9]")]
    [TestCase("init.patch.size=[12,7]")]
    [TestCase("init.places=[]")]
    public void RejectsDamagedCreatures(string change)
    {
        string json = RecipeFile.ToJson(SurvivalTest.Alone(Minimal(), Comma())!);
        Assert.That(() => RecipeFile.Parse(json, [change]), Throws.TypeOf<RecipeException>().With.Message.Contains("init."));
    }

    [Test]
    public void CutoutTakesOneCreatureAndItsFaintSurroundings()
    {
        // across the edge of the world, with a faint halo, and a neighbour that must stay behind
        var state = Draw([(2, 60, 6), (22, 60, 5)]);
        state[60 * Size + Size - 8] = 0.05f;
        var map = BlobFinder.Find(Metrics.Matter(state, 1, Size * Size), 0, new Grid(Size, Size), 1);
        int left = Enumerable.Range(0, 2).MinBy(i => Math.Abs(Math.IEEERemainder(map.Blobs[i].X - 2, Size)));
        var patch = Cutout.Take(state, 1, new Grid(Size, Size), 1, map, left)!;
        Assert.That(patch.Values.Sum(), Is.EqualTo(map.Blobs[left].Area + 0.05).Within(1e-3));
        Assert.That((patch.Width % 2, patch.Height % 2), Is.EqualTo((0, 0)));
    }

    [Test]
    public void CutoutRefusesWhatCannotBeAlone()
    {
        var band = new float[Size * Size];
        Array.Fill(band, 1, 40 * Size, 5 * Size);
        var map = BlobFinder.Find(Metrics.Matter(band, 1, Size * Size), 0, new Grid(Size, Size), 1);
        Assert.That(Cutout.Take(band, 1, new Grid(Size, Size), 1, map, 0), Is.Null);
    }

    private static float[] Draw(IEnumerable<(double X, double Y, double Radius)> discs)
    {
        var state = new float[Size * Size];
        foreach (var (cx, cy, r) in discs)
            for (int i = 0; i < state.Length; i++)
            {
                double dx = Math.IEEERemainder(i % Size - cx, Size), dy = Math.IEEERemainder(i / Size - cy, Size);
                if (dx * dx + dy * dy < r * r) state[i] = 1;
            }
        return state;
    }

    /// <summary>A world drawn by hand, looked at once per unit of time for 100 units.</summary>
    private static BatchResult Watch(Func<int, IEnumerable<(double X, double Y, double Radius)>> discsAt, double activity = 1)
    {
        var model = new SimulationModel(Minimal("world.dt=1", "world.size=[128,128]"));
        var tracker = new CreatureTracker(new Grid(Size, Size), 1, 1);
        float[] state = [];
        for (int t = 1; t <= 100; t++)
        {
            state = Draw(discsAt(t));
            tracker.Add(t, BlobFinder.Find(Metrics.Matter(state, 1, Size * Size), 0, new Grid(Size, Size), 1));
        }
        float[] both = [.. state, .. new float[state.Length]];
        var metrics = Metrics.Measure(100, both, both, 2, new Grid(Size, Size), 1, 1) with { Activity = activity };
        return new BatchResult(model, both, metrics, Population.Of(tracker, 1), tracker);
    }

    private static Verdict Judge(Func<int, IEnumerable<(double X, double Y, double Radius)>> discsAt, double activity = 1) =>
        SurvivalTest.Judge(Watch(discsAt, activity), 25);

    [Test]
    public void JudgesWhatHappensToALoneCreature()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Judge(t => [(64 + 2 * t, 64, 7)]), Is.EqualTo(Verdict.Survives));
            Assert.That(Judge(_ => [(64, 64, 7)]), Is.EqualTo(Verdict.Survives), "pulsing in place");
            Assert.That(Judge(_ => [(64, 64, 7)], activity: 0), Is.EqualTo(Verdict.Freezes));
            Assert.That(Judge(t => t < 60 ? [(64, 64, 7)] : []), Is.EqualTo(Verdict.Dies));
            Assert.That(Judge(t => [(64, 64, 5 + t / 5.0)]), Is.EqualTo(Verdict.Grows));
            Assert.That(Judge(t => [(64, 64, 25 - t / 5.0)]), Is.EqualTo(Verdict.Shrinks));
            Assert.That(Judge(_ => [(40, 64, 7), (80, 64, 7)]), Is.EqualTo(Verdict.FallsApart), "two from the start");
        });
    }

    /// <summary>One disc becomes two of the given size, later four; they move apart from where they were born.</summary>
    private static IEnumerable<(double, double, double)> Split(int t, double radius)
    {
        double first = Math.Clamp(t - 20, 0, 24), second = Math.Clamp(t - 60, 0, 24);
        double r = t < 20 ? 8 : radius;
        return [(64 - first, 64 - second, r), (64 - first, 64 + second, r), (64 + first, 64 - second, r), (64 + first, 64 + second, r)];
    }

    [Test]
    public void TellsDivisionFromFallingApart()
    {
        Assert.That(Judge(t => Split(t, 8)), Is.EqualTo(Verdict.Divides));
        Assert.That(Judge(t => Split(t, 8), activity: 0), Is.EqualTo(Verdict.Freezes), "a growing crystal of spots");
        Assert.That(Judge(t => Split(t, 3)), Is.EqualTo(Verdict.FallsApart), "the pieces are much smaller");
        Assert.That(Judge(t => Split(t + 26, 8)), Is.EqualTo(Verdict.FallsApart), "in two pieces after 3 units, which divide later");
    }

    [Test]
    public void DescribesAGlider()
    {
        var traits = Traits.Of(Watch(t => [(64 + 2 * t, 64, 7)]), 25);
        Assert.Multiple(() =>
        {
            Assert.That(traits.Speed, Is.EqualTo(2 / Math.Sqrt(Math.PI * 49)).Within(0.01));
            Assert.That(traits.Straightness, Is.EqualTo(1).Within(0.01));
            Assert.That(traits.Doublings, Is.Zero);
            Assert.That(traits.Mix, Is.EqualTo(new[] { 1.0, 0 }));
            Assert.That(traits.Kind, Is.EqualTo("glider"));
        });
    }

    [Test]
    public void DescribesADivider()
    {
        var traits = Traits.Of(Watch(t => Split(t, 8)), 25);
        Assert.That(traits.Kind, Is.EqualTo("divider"));
        Assert.That(traits.Doublings, Is.EqualTo(100 * 2 / 69.0).Within(0.2)); // four at about t = 69
    }

    [Test]
    public void RepetitionsMadeOneAfterAnotherCountTogether()
    {
        TestedCreature Tested(int number, bool lives)
        {
            var world = Watch(t => lives || t < 60 ? [(64 + 2 * t, 64, 7)] : []);
            var verdict = SurvivalTest.Judge(world, 25);
            return new TestedCreature(Minimal(), Verdict.Survives, [verdict], verdict == Verdict.Survives ? Traits.Of(world, 25) : null, [world]) { Numbers = [number] };
        }
        var both = SurvivalTest.Join(Tested(5, true), Tested(0, true));
        Assert.That(both.Numbers, Is.EqualTo(new[] { 0, 5 }));
        Assert.That(both.Passed && both.Traits!.Kind == "glider");
        var mixed = SurvivalTest.Join(both, Tested(3, false));
        Assert.That(mixed.Trials, Is.EqualTo(new[] { Verdict.Survives, Verdict.Dies, Verdict.Survives }));
        Assert.That(mixed.Passed, Is.False);
    }

    private static readonly Traits Glider = new(0.15, 1, 0, 1, 1, 1.2, 1, [0.8, 0.2], 0);

    [Test]
    public void DistanceSeparatesDifferentCreatures()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Glider.DistanceTo(Glider), Is.Zero);
            Assert.That(Glider.DistanceTo(Glider with { Speed = 0.16, Size = 1.3 }), Is.LessThan(0.3));
            Assert.That(Glider.DistanceTo(Glider with { Mix = [0.2, 0, 0.8] }), Is.Zero.Within(1e-9), "the order of channels means nothing");
            Assert.That(Glider.DistanceTo(Glider with { Turning = 40, Straightness = 0.1 }), Is.GreaterThan(1.5));
            Assert.That(Glider.DistanceTo(Glider with { Turning = 40 }), Is.GreaterThan(1));
            Assert.That(Glider.DistanceTo(Glider with { Doublings = 3 }), Is.GreaterThan(1));
            var other = Glider with { Speed = 0.4, Holes = 0 };
            Assert.That(Glider.DistanceTo(other), Is.EqualTo(other.DistanceTo(Glider)));
        });
    }

    [Test]
    public void RandomRecipesAreValidAndShareTheirStructure([Values(1, 2, 3)] int channels, [Values] bool flow)
    {
        var models = Enumerable.Range(0, 40).Select(i =>
        {
            var recipe = flow ? Variation.RandomFlow(channels, new Dice(1, i), "x") : Variation.Random(channels, new Dice(1, i), "x");
            recipe.Init = Variation.Start(i + 1, flow);
            return new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(recipe)));
        }).ToArray();
        Assert.That(models.Select(m => m.Structure.Signature).Distinct().Count(), Is.EqualTo(1));
        Assert.That(models.Select(m => m.Params[1]), Is.Unique);
    }

    [Test]
    public void RandomVolumesAreValid([Values(1, 2)] int channels)
    {
        for (int i = 0; i < 20; i++)
        {
            var recipe = Variation.Random(channels, new Dice(1, i), "x", volume: true);
            recipe.Init = Variation.Start(i + 1, flow: false, volume: true);
            Assert.That(new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(recipe))).Grid, Is.EqualTo(new Grid(64, 64, 64)));
        }
    }

    [Test]
    public void ChangedFormulasAreValidForGenerations()
    {
        string[] names = [.. Directory.GetFiles(Path.Combine(TestRecipes.Folder(), "found"), "*.json"), .. Directory.GetFiles(Path.Combine(TestRecipes.Folder(), "volume"), "*.json")];
        var formulas = new HashSet<string>();
        for (int i = 0; i < names.Length; i++)
        {
            var parent = RecipeFile.Load(names[i]);
            for (int generation = 0; generation < 8; generation++)
            {
                var child = Variation.Reform(parent, new Dice(3, 100 * i + generation));
                Assert.That(Variation.Reform(parent, new Dice(3, 100 * i + generation)).Growth, Is.EqualTo(child.Growth), "the same dice give the same formula");
                Assert.That(child.Growth.Count(g => g.Value != parent.Growth[g.Key]), Is.LessThanOrEqualTo(1), "one channel changes");
                Assert.That(child.Params.Keys, Is.All.Matches<string>(p => child.Growth.Values.Any(g => g.Contains(p))), "no param is left over");
                Assert.DoesNotThrow(() => _ = new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(child))), $"{child.Name}: {string.Join("; ", child.Growth.Values)}");
                formulas.UnionWith(child.Growth.Values);
                parent = child;
            }
        }
        foreach (string piece in new[] { "skewbump(", "plateau(", "mix(", "max(", "min(", "gauss(", "sigmoid(", "*(1 - " })
            Assert.That(formulas.Any(f => f.Contains(piece)), piece);
    }

    [Test]
    public void FormulasWithoutParamsStayAsTheyAre()
    {
        var recipe = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), "found", "glider-1726.json"));
        recipe.Growth = new() { ["a"] = "bump(u_a, 0.1, 0.02)", ["b"] = "-1" };
        Assert.That(Variation.Reform(recipe, new Dice(1, 1)).Growth, Is.EqualTo(recipe.Growth));
    }

    [Test]
    public void FlatRecipesAreCarriedIntoVolumes()
    {
        var flat = Directory.GetFiles(TestRecipes.Folder(), "*.json", SearchOption.AllDirectories).Select(f => RecipeFile.Load(f)).Where(Variation.CanBeCarried).ToArray();
        Assert.That(flat, Has.Length.GreaterThan(80));
        for (int i = 0; i < flat.Length; i++)
        {
            var carried = Variation.Carry(flat[i], new Dice(1, i), "carried");
            carried.Init = Variation.Start(1, flow: false, volume: true);
            var model = new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(carried)));
            Assert.That(model.Grid, Is.EqualTo(new Grid(64, 64, 64)), flat[i].Name);
            Assert.That(RecipeValidator.ReachOf(carried), Is.LessThan(32), flat[i].Name);
            Assert.That(flat[i].World.IsVolume, Is.False, "the original stays as it is");
        }
    }

    [Test]
    public void CarryingShrinksCentersAndWidthsOfGrowthTogether()
    {
        var flat = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), "found", "glider-1726.json"));
        for (int i = 0; i < 20; i++)
        {
            var carried = Variation.Carry(flat, new Dice(2, i), "carried");
            double Factor(string param) => carried.Params[param] / flat.Params[param];
            Assert.That(Factor("mu_a"), Is.InRange(0.349, 1.001).And.EqualTo(Factor("mu_b")).Within(1e-3));
            Assert.That(Factor("sigma_a"), Is.InRange(0.399 * Factor("mu_a"), 1.001 * Factor("mu_a")).And.EqualTo(Factor("sigma_b")).Within(1e-3));
        }
    }

    [TestCase("skewbump(u_a - 0.1*(b + a), mu_a, sigma_a, sigma_b)", true)]
    [TestCase("2*gauss(u_a, mu_a, sigma_a) - 1", true)]
    [TestCase("u_a - a", false, TestName = "Needs a growth centre and a width")]
    [TestCase("bump(u_a, 0.1, 0.02)", false, TestName = "Needs params")]
    [TestCase("bump(u_a, mu_a, mu_a)", false, TestName = "Needs one param for each")]
    public void KnowsWhichRecipesCanBeCarried(string growth, bool expected)
    {
        var recipe = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), "found", "glider-1726.json"));
        recipe.Growth = new() { ["a"] = growth, ["b"] = "-1" };
        Assert.That(Variation.CanBeCarried(recipe), Is.EqualTo(expected));
    }

    [Test]
    public void RecipesWithDirectionsOrMovingMatterCannotBeCarried()
    {
        string[] names = [.. new[] { "chirality", "flow", "species", "volume" }.SelectMany(folder =>
            Directory.Exists(Path.Combine(TestRecipes.Folder(), folder)) ? Directory.GetFiles(Path.Combine(TestRecipes.Folder(), folder), "*.json") : [])];
        Assert.That(names, Is.Not.Empty);
        Assert.That(names.Select(n => RecipeFile.Load(n)).Where(r => r.World.IsVolume || r.Flow != null || r.Kernels.Values.Any(k => k.Angular > 0)).Any(Variation.CanBeCarried), Is.False);
    }

    [Test]
    public void ChangedVolumesStayVolumes()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(TestRecipes.Folder(), "volume"), "*.json"))
            for (int i = 0; i < 10; i++)
            {
                var child = Variation.Mutate(RecipeFile.Load(file), new Dice(3, i), 1, 0.8, "child");
                Assert.That(new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(child))).Grid, Is.EqualTo(new Grid(64, 64, 64)), file);
            }
    }

    [Test]
    public void ChangedRecipesStayValidAndKeepTheirStructure()
    {
        foreach (string file in Directory.GetFiles(TestRecipes.Folder(), "*hoppers*.json", SearchOption.AllDirectories))
        {
            var parent = RecipeFile.Load(file);
            string structure = new SimulationModel(parent).Structure.Signature;
            for (int i = 0; i < 20; i++)
            {
                var child = Variation.Mutate(parent, new Dice(3, i), 1, 0.8, "child");
                Assert.That(new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(child))).Structure.Signature, Is.EqualTo(structure), file);
            }
        }
    }

    [Test]
    public void ChangesDependOnTheDiceOnly()
    {
        string Child(int experiment, double share) => RecipeFile.ToJson(Variation.Mutate(Minimal(), new Dice(1, experiment), share, 0.25, "child"));
        Assert.That(Child(1, 1), Is.EqualTo(Child(1, 1)));
        Assert.That(Child(1, 1), Is.Not.EqualTo(Child(2, 1)));
    }

    [Test]
    public void ShareSetsHowManyNumbersChange()
    {
        double Changed(double share) => Enumerable.Range(0, 200).Average(i =>
        {
            var child = Variation.Mutate(Minimal(), new Dice(1, i), share, 0.25, "child");
            return child.Params.Count(p => p.Value != Minimal().Params[p.Key]) / 2.0;
        });
        Assert.That((Changed(0), Changed(1)), Is.EqualTo((0, 1)));
        Assert.That(Changed(0.3), Is.EqualTo(0.3).Within(0.1));
    }
}
