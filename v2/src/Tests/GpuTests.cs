using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Diagnostics;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;
using KernelAutomata.Core.Search;

namespace KernelAutomata.Tests;

/// <summary>Needs a GPU with OpenGL 4.5. The context belongs to one thread, hence no parallel tests.</summary>
[SingleThreaded]
[NonParallelizable]
public class GpuTests
{
    private GpuContext gpu = null!;

    [OneTimeSetUp]
    public void Open() => gpu = new GpuContext();

    [OneTimeTearDown]
    public void Close() => gpu.Dispose();

    private static IEnumerable<string> Cases() => SelfTest.Cases.Select(c => c.Name);

    [TestCaseSource(nameof(Cases))]
    public void SelfTestPasses(string name)
    {
        var result = SelfTest.Cases.Single(c => c.Name == name).Run(gpu);
        Assert.That(result.Passed, $"error {result.Error}, allowed {result.Tolerance} ({result.Detail})");
    }

    /// <summary>
    /// A stronger species spreads through a weaker one like a wave, in theory 2 sqrt(spread * advantage) units per unit of
    /// time. Chance slows it down to about half of that, and coarse pixels are faster: 0.87, 0.64, 0.61 at scale 1, 2, 4.
    /// </summary>
    [Test]
    public void SpeedOfAStrongerSpeciesHardlyDependsOnTheScale()
    {
        var recipe = RecipeFile.Parse("""
            {
              "schema": 1, "name": "wave", "world": { "size": [128, 128], "dt": 0.1 }, "channels": ["a"],
              "kernels": { "here": { "rings": [ { "r": 0, "width": 1.5 } ] } }, "potentials": { "u": [ { "kernel": "here", "from": "a" } ] },
              "species": { "weak": { "rate": 0 }, "strong": { "rate": 1 } },
              "flow": { "spread": 0.5, "attraction": { "a": "-0.1*u" }, "strength": "rate" },
              "init": { "type": "spots", "spots": [ { "x": 64, "y": 64, "radius": 100, "values": { "a": 1 } }, { "x": 64, "y": 64, "radius": 12, "values": { "a": 1 } } ] }
            }
            """);
        double Radius(double scale, int steps)
        {
            var model = new SimulationModel(recipe, scale);
            using var engine = Engine.Create(gpu, model);
            engine.Step(steps);
            return Math.Sqrt(model.SpeciesOf(engine.ReadState()).Count(s => s == 1) / Math.PI) / scale;
        }
        double coarse = (Radius(1, 250) - Radius(1, 100)) / 15, fine = (Radius(2, 250) - Radius(2, 100)) / 15;
        TestContext.Out.WriteLine($"speed {coarse:0.000} at scale 1, {fine:0.000} at scale 2, theory {2 * Math.Sqrt(0.5):0.000}");
        Assert.That(coarse, Is.InRange(0.7, 1.0));
        Assert.That(fine, Is.InRange(0.5, 0.8));
    }

    [Test]
    public void MatterMapAddsUpTheChosenChannels()
    {
        var model = new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal));
        using var engine = new Engine(gpu, model.Structure, model.Grid, worlds: 2);
        float[] first = model.BuildInitialState(), second = [.. first.Reverse()];
        engine.Load(0, model, first);
        engine.Load(1, model, second);
        byte[] both = engine.ReadMatter([0, 1]), onlyB = engine.ReadMatter([1]);
        int cells = model.Width * model.Height;
        for (int i = 0; i < cells; i++)
        {
            Assert.That(both[i], Is.EqualTo(Math.Min(first[i] + first[cells + i], 1) * 255).Within(0.51));
            Assert.That(both[cells + i], Is.EqualTo(Math.Min(second[i] + second[cells + i], 1) * 255).Within(0.51));
            Assert.That(onlyB[i], Is.EqualTo(first[cells + i] * 255).Within(0.51));
        }
    }

    private TestedCreature[] Isolate(string name, int trials)
    {
        var recipe = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), name + ".json"), ["init.seed=31"]);
        var batch = new Batch(gpu, 4);
        var world = batch.RunFor([new SimulationModel(recipe)], 200, null, default, 0.5).Single()!;
        var test = new SurvivalTest(batch, trials);
        var patches = Candidates.Pick(world.Model, world.State, null, 2);
        var settled = test.Settle([.. patches.Select(p => SurvivalTest.Alone(recipe, p)!)], null, default);
        return test.Repeat([.. settled.Where(s => s.Patch != null).Select(s => (recipe, s.Patch!, s.Verdict))], null, default);
    }

    [TestCase("found", "spinner-0647", 300)]
    [TestCase("volume", "pulser", 60)]
    public void WorldsWithDifferentFormulasGiveTheSameTogetherAsAlone(string folder, string name, int steps)
    {
        var recipe = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), folder, name + ".json"));
        string channel = recipe.Channels[^1], formula = recipe.Growth[channel];
        SimulationModel World(string growth, params (string Name, double Value)[] more)
        {
            var copy = RecipeFile.Copy(recipe);
            copy.Growth[channel] = growth;
            foreach (var (param, value) in more) copy.Params[param] = value;
            return new SimulationModel(copy);
        }
        SimulationModel[] worlds =
        [
            World(formula), World($"min({formula}, 0.8)"), World($"{formula} - loss*{channel}", ("loss", 0.02)),
            World($"{formula} - loss*{channel}", ("loss", 0.05)), World($"mix({formula}, -{channel}, share*(1 - more))", ("share", 0.1), ("more", 0.5)),
        ];
        Assert.That(worlds.Select(w => w.Structure.Signature).Distinct().Count(), Is.EqualTo(4));
        Assert.That(worlds.Select(w => w.Structure.Layout).Distinct().Count(), Is.EqualTo(1));

        var batch = new Batch(gpu, 4);
        var together = batch.Run(worlds, steps).OrderBy(r => r.Index).Select(r => r.Result.State).ToArray();
        for (int w = 0; w < worlds.Length; w++)
        {
            float[] alone = batch.Run([worlds[w]], steps).Single().Result.State;
            double largest = alone.Zip(together[w], (a, b) => Math.Abs((double)a - b)).Max();
            TestContext.Out.WriteLine($"world {w}: largest difference {largest:E1}");
            Assert.That(largest, Is.LessThan(1e-6), $"world {w}");
        }
        Assert.That(together[0].Zip(together[2], (a, b) => Math.Abs(a - b)).Max(), Is.GreaterThan(0.01), "the formulas matter");
    }

    [Test]
    public void GliderSurvivesAloneAndCanBeReplayedFromItsFile()
    {
        var hopper = Isolate("from-v1/hoppers", 3).First(t => t.Passed);
        Assert.That(hopper.Traits!.Kind, Is.EqualTo("glider"));
        Assert.That(hopper.Spread, Is.LessThan(0.5));

        // the file repeats exactly the undisturbed repetition
        var model = new SimulationModel(RecipeFile.Parse(RecipeFile.ToJson(hopper.Recipe)));
        var replay = new Batch(gpu, 4).RunFor([model], SurvivalTest.TrialTime, null, default, 0).Single()!;
        Assert.That(replay.State, Is.EqualTo(hopper.States[0].State));
    }

    [Test]
    public void LastRepetitionIsSharper()
    {
        var hopper = Isolate("from-v1/hoppers", 3).First(t => t.Passed);
        Assert.That(hopper.States.Select(s => (s.Model.Width, s.Model.Scale)), Is.EqualTo(new[] { (256, 1.0), (256, 1.0), (512, 2.0) }));
    }

    [Test]
    public void FrozenLatticeDoesNotPass() =>
        Assert.That(Isolate("from-v1/lattice", 2).Any(t => t.Passed), Is.False);

    [Test]
    public void SearchCanBeRepeated()
    {
        var plan = new SearchPlan([RecipeFile.Load(Path.Combine(TestRecipes.Folder(), "from-v1", "swirls.json"))], [1], Seed: 3, Trials: 2);
        string[] Search()
        {
            var search = new CreatureSearch(new Batch(gpu, 4), plan);
            Assert.That(search.LearnGiven(0, 1, default) && search.Round(12, default));
            Assert.That(search.Archive.Where(a => a.Known).Select(a => a.Traits.Kind), Does.Contain("spinner"));
            return [.. search.Experiments.Select(e => e.ToString()), .. search.Archive.Select(a => RecipeFile.ToJson(a.Recipe))];
        }
        Assert.That(Search(), Is.EqualTo(Search()));
    }

    [Test]
    public void SearchesInVolumes()
    {
        Recipe Load(string folder, string name) => RecipeFile.Load(Path.Combine(TestRecipes.Folder(), folder, name + ".json"));
        var search = new CreatureSearch(new Batch(gpu, 4), new SearchPlan([Load("volume", "pulser"), Load("found", "glider-1726")], [], Trials: 2, Volume: true));
        Assert.That(search.Learnable.Select(r => r.Name), Is.EqualTo(new[] { "pulser" }), "a flat recipe has no creature to learn here");
        Assert.That(search.LearnGiven(0, 1, default) && search.Round(6, default));
        Assert.That(search.Archive[0].Known && search.Archive[0].Name == "pulser");
        Assert.That(search.Experiments.Select(e => e.Source).Distinct(), Is.SubsetOf(new[] { "recipe", "creature", "carried" }).And.Contains("carried"));
        Assert.That(search.Archive.Select(a => a.Recipe.World.IsVolume), Is.All.True);
    }

    [Test]
    public void GivenRecipesAreTriedAsTheyAre()
    {
        var alive = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), "found", "spinner-0647.json"));
        var starving = RecipeFile.Copy(alive);
        (starving.Name, starving.Params["mu_b"]) = ("starving", 0.9);
        var search = new CreatureSearch(new Batch(gpu, 4), new SearchPlan([alive, starving, alive], [], Distance: 0, Trials: 2));
        Assert.That(search.TryGiven(0, 2, default) && search.TryGiven(2, 1, default));
        Assert.That(search.Experiments.Select(e => (e.Number, e.From, e.Result)),
            Is.EqualTo(new[] { (1, "spinner-0647", "new"), (2, "starving", "dies alone"), (3, "spinner-0647", "new") }));
        Assert.That(search.Archive.Select(a => a.Traits.Kind), Is.EqualTo(new[] { "spinner", "spinner" }), "distance 0 keeps equal ones");
    }

    [Test]
    public void SearchMeasuresOnlyWatchedChannels()
    {
        // the crawler is repelled by a trail that lingers for a hundred units of time
        var crawler = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), "trails", "crawler.json"));
        double SizeWith(int[]? watched)
        {
            var search = new CreatureSearch(new Batch(gpu, 4), new SearchPlan([crawler], [], Distance: 0, Trials: 2, Watched: watched));
            Assert.That(search.TryGiven(0, 1, default));
            return search.Archive.Count == 0 ? double.PositiveInfinity : search.Archive[0].Traits.Size;
        }
        double body = SizeWith([0, 1, 2]);
        Assert.That(body, Is.LessThan(5));
        Assert.That(SizeWith(null), Is.GreaterThan(1.3 * body), "the trail counts as matter unless it is left out");
    }

    [Test]
    public void MetricsTellKindsOfCreaturesApart()
    {
        (string Recipe, int Seed, string Expected)[] worlds =
        [
            ("from-v1/hoppers", 31, "gliders"), ("from-v1/hoppers2", 31, "gliders"), ("from-v1/swirls", 31, "gliders"),
            ("from-v1/mitosis", 31, "dividing"), ("from-v1/mitosis2", 31, "dividing"),
            ("from-v1/worms-2", 31, "worms"), ("from-v1/worms-bugs", 31, "worms"),
        ];
        var models = worlds.Select(w => new SimulationModel(
            RecipeFile.Load(Path.Combine(TestRecipes.Folder(), w.Recipe + ".json"), [$"init.seed={w.Seed}"]))).ToArray();
        var found = new Batch(gpu, 4).Run(models, 2000).ToDictionary(r => r.Index, r => Behaviour.Of(r.Result));
        Assert.That(worlds.Select((_, i) => found[i]), Is.EqualTo(worlds.Select(w => w.Expected)));
    }

    [Test]
    public void WorldsInABatchRunAsIfAlone()
    {
        string[][] variants = [[], ["params.mu=0.18"], ["world.dt=0.05"], ["kernels.ring.skew={\"angle\":0,\"amount\":0.5}"], ["init.seed=8"]];
        var models = variants.Select(v => new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal, v))).ToArray();
        var results = new Batch(gpu, 4).Run(models, 25).ToDictionary(r => r.Index, r => r.Result);
        Assert.That(results.Keys, Is.EquivalentTo(Enumerable.Range(0, models.Length))); // the skewed one needs its own engine
        for (int i = 0; i < models.Length; i++)
        {
            using var alone = Engine.Create(gpu, models[i]);
            alone.Step(25);
            Assert.That(results[i].State, Is.EqualTo(alone.ReadState()), $"world {i}");
        }
        Assert.That(results.Values.Select(r => r.State.Sum()), Is.Unique);
    }

    [Test]
    public void StepsInOneCallEqualSeparateSteps()
    {
        var model = new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal));
        using Engine once = Engine.Create(gpu, model), split = Engine.Create(gpu, model);
        once.Step(30);
        foreach (int n in new[] { 1, 0, 2, 27 }) split.Step(n);
        Assert.That(split.ReadState(), Is.EqualTo(once.ReadState()));
        Assert.That(once.ReadState().Sum(), Is.GreaterThan(0));
    }

    /// <summary>Seen from the front, x points right, y down and z away.</summary>
    [Test]
    public void VolumesAreDrawnTheRightWayRound()
    {
        var grid = new Grid(64, 64, 64);
        const int size = 200;
        using var painter = new VolumePainter(gpu);
        var front = new Camera(0, 0);
        var look = new VolumeLook(5, Frame: false);

        painter.Load(new float[grid.Cells], 1, grid);
        var empty = painter.Draw(Palette.Default, front, look, size, size);
        Assert.That(empty.Rgb.Max(), Is.LessThan(20));

        var middle = Spot(32, 32, 32, front);
        Assert.That((middle.X, middle.Y), Is.EqualTo((99.5, 99.5)).Within(1));
        Assert.That(Spot(48, 32, 32, front).X, Is.GreaterThan(120), "larger x is further right");
        Assert.That(Spot(32, 48, 32, front).Y, Is.GreaterThan(120), "larger y is further down");
        Assert.That(Spot(32, 32, 56, front).Pixels, Is.LessThan(0.85 * middle.Pixels), "larger z is further away");
        Assert.That(Spot(32, 32, 48, new Camera(90, 0)).X, Is.LessThan(80), "from the left side, what is far away in z is on the left");
        Assert.That(Spot(32, 32, 48, new Camera(0, 60)).Y, Is.LessThan(80), "from above, what is far away is higher up");

        (double X, double Y, int Pixels) Spot(double x, double y, double z, Camera camera)
        {
            var state = new float[grid.Cells];
            for (int i = 0; i < state.Length; i++)
            {
                double dx = i % 64 + 0.5 - x, dy = i / 64 % 64 + 0.5 - y, dz = i / 4096 + 0.5 - z;
                state[i] = dx * dx + dy * dy + dz * dz < 36 ? 1 : 0;
            }
            painter.Load(state, 1, grid);
            var picture = painter.Draw(Palette.Default, camera, look, size, size);
            var bright = Enumerable.Range(0, size * size).Where(i => picture.Rgb[3 * i + 1] > 60).ToArray();
            return bright.Length == 0 ? default : (bright.Average(i => i % size), bright.Average(i => i / size), bright.Length);
        }
    }

    [Test]
    public void WiresAreTheEdgesOfTheBox([Values("neon", "paper")] string colors)
    {
        const int size = 200;
        using var painter = new VolumePainter(gpu);
        Assert.That(Palette.TryGet(colors, out var palette));
        painter.Load(new float[64 * 64 * 64], 1, new Grid(64, 64, 64));
        int Covered(double wires, bool frame = true, bool endless = false)
        {
            var look = new VolumeLook(Frame: frame, Wires: wires, Endless: endless, Samples: 2);
            var camera = new Camera(30, 25);
            return Differences(painter.Draw(palette, camera, look, size, size), painter.Draw(palette, camera, look with { Frame = false }, size, size), size).Length;
        }
        int faint = Covered(0), thin = Covered(1), thick = Covered(3);
        Assert.That(faint, Is.GreaterThan(300));
        Assert.That(thick, Is.InRange(2 * thin, 4 * thin));
        Assert.That(Covered(1, frame: false), Is.Zero);
        Assert.That(Covered(1, endless: true), Is.Zero);
    }

    [Test]
    public void EveryMaterialShowsTheBodyWhereItIs([Values] Material material, [Values("neon", "paper")] string colors)
    {
        const int size = 128;
        var grid = new Grid(64, 64, 64);
        using var painter = new VolumePainter(gpu);
        Assert.That(Palette.TryGet(colors, out var palette));
        painter.Load(Ball(grid, 44, 24, 32), 1, grid);
        var look = new VolumeLook(Frame: false, Material: material, Samples: 2);
        var (x, y, pixels) = Changed(painter, palette, new Camera(0, 0), look, size);
        // the ball around the box, 1.05 times enlarged, just fits between the lines of sight 14 degrees from the middle
        double angle = 14 * Math.PI / 180, distance = 1.05 * 32 * Math.Sqrt(3) / Math.Sin(angle), scale = size / 2.0 / (distance * Math.Tan(angle));
        Assert.That((x, y), Is.EqualTo((63.5 + 12 * scale, 63.5 - 8 * scale)).Within(2), "to the right and above the middle");
        Assert.That(pixels, Is.InRange(60, 1500));

        // the box moves along, so that what the camera looks at is in the middle
        (x, y, _) = Changed(painter, palette, new Camera(0, 0, 1, new Place(44, 24, 32)), look, size);
        Assert.That((x, y), Is.EqualTo((63.5, 63.5)).Within(3));

        // among endless copies there are bodies in all quarters of the picture
        var endless = painter.Draw(palette, new Camera(20, 20), look with { Endless = true }, size, size);
        var empty = Empty(painter, palette, new Camera(20, 20), look with { Endless = true }, size);
        var where = Differences(endless, empty, size);
        Assert.That(where.Select(p => (p.X < size / 2, p.Y < size / 2)).Distinct().Count(), Is.EqualTo(4));

        // The camera itself can stand among them, here 24 units before the middle of the ball, which has a radius of 8. Its lens
        // sees 25 degrees to every side. The outline counts, as plates are brighter from above than from below; they and the specks have gaps.
        var inside = new Camera(0, 0, Eye: new Place(44, 24, 8));
        var around = look with { Endless = true, Fog = 40 };
        var ball = Differences(painter.Draw(palette, inside, around, size, size), Empty(painter, palette, inside, around, size), size);
        double radius = Math.Tan(Math.Asin(8 / 24.0)) / Math.Tan(25 * Math.PI / 180) * size / 2;
        Assert.That((ball.Min(p => p.X) + ball.Max(p => p.X)) / 2.0, Is.EqualTo(63.5).Within(3));
        Assert.That((ball.Min(p => p.Y) + ball.Max(p => p.Y)) / 2.0, Is.EqualTo(63.5).Within(3));
        Assert.That(ball.Length, Is.InRange(0.4 * Math.PI * radius * radius, 1.3 * Math.PI * radius * radius));
        Assert.That(() => painter.Draw(palette, inside, look, size, size), Throws.ArgumentException);

        // fog hides all of them except the one the camera looks at
        var toBall = new Camera(20, 20, 1, new Place(44, 24, 32));
        (x, y, pixels) = Changed(painter, palette, toBall, look with { Endless = true, Fog = 24 }, size);
        Assert.That((x, y), Is.EqualTo((63.5, 63.5)).Within(3));
        Assert.That(pixels, Is.InRange(60, 1500));

        (double, double, int) Changed(VolumePainter painter, Palette palette, Camera camera, VolumeLook look, int size)
        {
            var picture = painter.Draw(palette, camera, look, size, size);
            var where = Differences(picture, Empty(painter, palette, camera, look, size), size);
            return where.Length == 0 ? default : (where.Average(p => p.X), where.Average(p => p.Y), where.Length);
        }

        Image Empty(VolumePainter painter, Palette palette, Camera camera, VolumeLook look, int size)
        {
            painter.Load(new float[grid.Cells], 1, grid);
            var empty = painter.Draw(palette, camera, look, size, size);
            painter.Load(Ball(grid, 44, 24, 32), 1, grid);
            return empty;
        }
    }

    /// <summary>The scene moves along with a camera among the copies. A border of it between two bodies must not switch a shadow off.</summary>
    [Test]
    public void ACameraThatFliesDoesNotChangeTheShadows()
    {
        const int size = 64;
        var grid = new Grid(64, 64, 64);
        using var painter = new VolumePainter(gpu);
        var look = new VolumeLook(Frame: false, Endless: true, Fog: 100, Material: Material.Solid, Samples: 2);
        var ball = Ball(grid, 32, 40, 32);
        var both = ball.Zip(Ball(grid, 32 - 0.45 * 18, 40 - 0.8 * 18, 24 - 0.4 * 18), Math.Max).ToArray(); // between the lamp and what the camera sees

        // from 20 units away both are in the same scene, which reaches 32 units in all directions; from 44 units away there is a border between them
        double near = Light(both, 20) / Light(ball, 20), far = Light(both, 44) / Light(ball, 44);
        Assert.That(near, Is.LessThan(0.9), "one ball stands in the shadow of the other");
        Assert.That(far, Is.EqualTo(near).Within(0.03));

        double Light(float[] state, double away)
        {
            painter.Load(state, 1, grid);
            var picture = painter.Draw(Palette.Default, new Camera(0, 0, Eye: new Place(32, 40, 32 - away)), look, size, size);
            return Enumerable.Range(0, 3).Sum(c => (double)picture.Rgb[3 * (size / 2 * size + size / 2) + c]);
        }
    }

    [Test]
    public void BarsLookLikeTheFlatPictureFromAbove([Values] BarShape shape)
    {
        const int width = 160, height = 90;
        using var painter = new BarPainter(gpu);
        var above = new Camera(0, 90);
        var look = new BarLook(shape, 3, 2);

        // a disc to the right of the middle and a little further down
        var where = Seen(above, 40, 36);
        Assert.That((where.Average(p => p.X), where.Average(p => p.Y)), Is.EqualTo((99.5, 54.5)).Within(2.5));
        Assert.That(Seen(new Camera(90, 90), 40, 32).Average(p => p.Y), Is.LessThan(38), "seen from the left, what is right in the flat picture is further away");
        Assert.That(Seen(above with { At = new Place(40, 36) }, 40, 36).Average(p => p.X), Is.EqualTo(79.5).Within(2));

        // near the ground the world repeats up to the horizon, and there is a sky above it
        var far = Seen(new Camera(0, 12), 32, 32);
        Assert.That(far.Min(p => p.Y), Is.InRange(8, 30));
        Assert.That(far.Count(p => p.X < 50 && p.Y < 45), Is.GreaterThan(10), "copies to the left");

        // fog leaves only the disc in the middle, and a lens leaves its place as it is
        var wide = new Camera(0, 40, 0.5);
        var alone = Seen(wide, 32, 32, look with { Fog = 30 });
        Assert.That(alone.Length, Is.GreaterThan(30));
        Assert.That((alone.Min(p => p.X), alone.Max(p => p.X)), Is.EqualTo((79.5, 79.5)).Within(12));
        Assert.That(Seen(wide, 32, 32).Max(p => p.X), Is.GreaterThan(130), "without fog there are copies");
        var soft = Seen(wide, 32, 32, look with { Fog = 30, Blur = 4, Samples = 4 });
        Assert.That((soft.Average(p => p.X), soft.Average(p => p.Y)), Is.EqualTo((alone.Average(p => p.X), alone.Average(p => p.Y))).Within(1.5));

        (int X, int Y)[] Seen(Camera camera, double x, double y, BarLook? other = null)
        {
            var look = other ?? new BarLook(shape, 3, 2);
            painter.Load(new float[64 * 64], 1, 64, 64, Palette.Default, shape);
            var empty = painter.Draw(camera, look, 64, width, height);
            var state = new float[64 * 64];
            for (int i = 0; i < state.Length; i++)
                if (Math.Pow(i % 64 + 0.5 - x, 2) + Math.Pow(i / 64 + 0.5 - y, 2) < 25) state[i] = 1;
            painter.Load(state, 1, 64, 64, Palette.Default, shape);
            return Differences(painter.Draw(camera, look, 64, width, height), empty, width);
        }
    }

    [Test]
    public void ACameraAtAPlaceSeesWhatOneSeesThatOrbits([Values] BarShape shape)
    {
        const int width = 160, height = 90;
        using var painter = new BarPainter(gpu);
        var state = new float[64 * 64];
        for (int i = 0; i < state.Length; i++) if (Math.Pow(i % 64 - 40, 2) + Math.Pow(i / 64 - 30, 2) < 40) state[i] = 1;
        painter.Load(state, 1, 64, 64, Palette.Default, shape);
        var look = new BarLook(shape, 6, 2, 8, 60);
        var (turn, tilt, away) = (50 * Math.PI / 180, 35 * Math.PI / 180, 32 / Math.Tan(20 * Math.PI / 180) * height / width / 2);
        var orbit = painter.Draw(new Camera(50, 35, 2, new Place(36, 33)), look, 64, width, height);
        var eye = new Place(36 - Math.Sin(turn) * Math.Cos(tilt) * away, 33 + Math.Cos(turn) * Math.Cos(tilt) * away, Math.Sin(tilt) * away);
        var flight = painter.Draw(new Camera(50, 35, Eye: eye), look, 64, width, height);
        Assert.That(orbit.Rgb.Zip(flight.Rgb, (a, b) => Math.Abs(a - b)).Average(), Is.LessThan(0.1));

        // and it may look up
        var sky = painter.Draw(new Camera(50, -60, Eye: new Place(10, 10, 12)), look, 64, width, height);
        Assert.That(sky.Rgb.Max(), Is.LessThan(40), "nothing stands in the sky");
    }

    /// <summary>Faint trails reach far; where they end, no edge may be seen on the plane.</summary>
    [Test]
    public void AVeryThinLayerLooksLikeThePlane([Values("neon", "lava", "paper")] string colors, [Values(20, 60, 90)] double tilt)
    {
        const int width = 160, height = 90;
        using var painter = new BarPainter(gpu);
        Assert.That(Palette.TryGet(colors, out var palette));
        Image Draw(float value)
        {
            var state = new float[2 * 64 * 64];
            Array.Fill(state, value, 64 * 64, 64 * 64);
            painter.Load(state, 2, 64, 64, palette, BarShape.Smooth);
            return painter.Draw(new Camera(20, tilt), new BarLook(BarShape.Smooth, 14, 2, 16), 64, width, height);
        }
        double Difference(float value) => Draw(value).Rgb.Zip(Draw(0).Rgb, (a, b) => Math.Abs(a - b)).Average();
        Assert.That(Difference(0.0045f), Is.LessThan(1));
        Assert.That(Difference(0.5f), Is.GreaterThan(10));
    }

    /// <summary>A disc that a camera passes becomes wider by the way that the camera makes while the shutter is open.</summary>
    [Test]
    public void AnOpenShutterBlursWhatACameraPasses()
    {
        const int width = 160, height = 90;
        using var painter = new BarPainter(gpu);
        var look = new BarLook(BarShape.Round, 0.5, 5);
        var state = new float[64 * 64];
        var above = new Camera(0, 90, At: new Place(32, 32));
        painter.Load(state, 1, 64, 64, Palette.Default, BarShape.Round);
        var empty = painter.Draw(above, look, 64, width, height);
        for (int i = 0; i < state.Length; i++) if (Math.Pow(i % 64 - 31.5, 2) + Math.Pow(i / 64 - 31.5, 2) < 16) state[i] = 1;
        painter.Load(state, 1, 64, 64, Palette.Default, BarShape.Round);
        // the mean square of the distance from the middle, weighed by brightness
        double Spread(double way)
        {
            var picture = painter.Draw(above, look, 64, width, height, (above with { At = new Place(32 - way / 2, 32) }, above with { At = new Place(32 + way / 2, 32) }));
            var light = Enumerable.Range(0, width * height).Select(i => (X: i % width, Light: (double)(picture.Rgb[3 * i + 1] - empty.Rgb[3 * i + 1]))).Where(p => p.Light > 0).ToArray();
            double all = light.Sum(p => p.Light), middle = light.Sum(p => p.X * p.Light) / all;
            return light.Sum(p => Math.Pow(p.X - middle, 2) * p.Light) / all;
        }
        double way = 8, pixels = way * width / 64;
        Assert.That(painter.Draw(above, look, 64, width, height, (above, above)).Rgb, Is.EqualTo(painter.Draw(above, look, 64, width, height).Rgb));
        Assert.That(Spread(way) - Spread(0), Is.EqualTo(pixels * pixels / 12).Within(15).Percent, "an even blur over the whole way");
    }

    [Test]
    public void LinesOnThePlaneAppearWhenTheCameraTilts([Values("neon", "paper")] string colors)
    {
        const int width = 320, height = 180;
        Assert.That(Palette.TryGet(colors, out var palette));
        using var painter = new BarPainter(gpu);
        painter.Load(new float[64 * 64], 1, 64, 64, palette, BarShape.Square);
        Image Draw(double tilt, double lines) => painter.Draw(new Camera(0, tilt), new BarLook(Lines: lines), 64, width, height);
        Assert.That(Draw(90, 8).Rgb, Is.EqualTo(Draw(90, 0).Rgb), "nothing disturbs the view from above");

        // 45 degrees above the plane, looking at the middle of the world, which is on a line
        var (plain, ruled) = (Draw(45, 0), Draw(45, 8));
        int Change(int x, int y) => Math.Abs(ruled.Rgb[3 * (y * width + x)] - plain.Rgb[3 * (y * width + x)]);
        Assert.That(Change(159, 60), Is.GreaterThan(8), "the line through the middle that leads to the horizon");
        Assert.That(Enumerable.Range(145, 30).Count(x => Change(x, 75) > 8), Is.LessThan(8), "thin lines");
        Assert.That(Enumerable.Range(0, width * height).Count(i => Change(i % width, i / width) > 5), Is.InRange(width * height / 100, width * height / 4));
    }

    /// <summary>A steep wall that runs at an angle through the cells is equally bright along its whole length.</summary>
    [Test]
    public void SmoothSurfacesHaveNoRipples()
    {
        const int size = 256, period = 48; // a cell is 16 pixels wide, and the wall meets the cells in the same way every 3 cells
        using var painter = new BarPainter(gpu);
        var state = new float[64 * 64];
        for (int i = 0; i < state.Length; i++) state[i] = (float)(1 / (1 + Math.Exp(-1.3 * (i / 64 + (i % 64 - 32) / 3.0 - 31.5))));
        painter.Load(state, 1, 64, 64, Palette.Default, BarShape.Smooth);
        var picture = painter.Draw(new Camera(0, 90, 4), new BarLook(BarShape.Smooth, 14, 2), 64, size, size);
        double largest = 0;
        foreach (int off in new[] { -6, 0, 6, 12 }) // below, at and above half of its height
        {
            double[] line = [.. Enumerable.Range(40, 176).Select(x => (X: x, Y: (int)Math.Round(127.5 + off - (x - 127.5) / 3)))
                .Select(p => Enumerable.Range(0, 3).Sum(k => (double)picture.Rgb[3 * (p.Y * size + p.X) + k]))];
            // the light changes slowly over the picture, ripples come back in every period
            double ripple = Enumerable.Range(period / 2, line.Length - period).Max(i => Math.Abs(line[i] - line[(i - period / 2)..(i + period / 2)].Average())) / line.Average();
            TestContext.Out.WriteLine($"at {off}: brightness {line.Average():0}, ripples of {ripple:P1}");
            largest = Math.Max(largest, ripple);
        }
        Assert.That(largest, Is.LessThan(0.035), "0.055 with straight or simply rounded joints between cells");
    }

    /// <summary>Where two pictures are clearly different.</summary>
    private static (int X, int Y)[] Differences(Image a, Image b, int width) => [.. Enumerable.Range(0, a.Rgb.Length / 3)
        .Where(i => Enumerable.Range(3 * i, 3).Sum(k => Math.Abs(a.Rgb[k] - b.Rgb[k])) > 90).Select(i => (i % width, i / width))];

    private static float[] Ball(Grid grid, double x, double y, double z)
    {
        var state = new float[grid.Cells];
        for (int i = 0; i < state.Length; i++)
        {
            double dx = i % grid.Width + 0.5 - x, dy = i / grid.Width % grid.Height + 0.5 - y, dz = i / (grid.Width * grid.Height) + 0.5 - z;
            state[i] = dx * dx + dy * dy + dz * dz < 64 ? 1 : 0;
        }
        return state;
    }
}
