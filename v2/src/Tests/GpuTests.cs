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
