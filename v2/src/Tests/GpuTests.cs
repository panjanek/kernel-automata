using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Diagnostics;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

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

    [Test]
    public void MatterMapAddsUpTheChosenChannels()
    {
        var model = new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal));
        using var engine = new Engine(gpu, model.Structure, model.Width, model.Height, worlds: 2);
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
}
