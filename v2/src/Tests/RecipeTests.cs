using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Tests;

public class RecipeTests
{
    private static IEnumerable<string> AllRecipes() =>
        Directory.GetFiles(TestRecipes.Folder(), "*.json", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(TestRecipes.Folder(), f));

    [TestCaseSource(nameof(AllRecipes))]
    public void PublishedRecipeIsValid(string file)
    {
        var recipe = RecipeFile.Load(Path.Combine(TestRecipes.Folder(), file));
        Assert.That(new SimulationModel(recipe).Warnings, Is.Empty);
        Assert.That(recipe.Name, Is.EqualTo(Path.GetFileNameWithoutExtension(file)));
    }

    [Test]
    public void SavedRecipeLoadsUnchanged()
    {
        string saved = RecipeFile.ToJson(RecipeFile.Parse(TestRecipes.Minimal));
        Assert.That(RecipeFile.ToJson(RecipeFile.Parse(saved)), Is.EqualTo(saved));
    }

    [Test]
    public void AppliesOverrides()
    {
        var recipe = RecipeFile.Parse(TestRecipes.Minimal,
            ["params.mu=0.25", "kernels.ring.rings.0.r=7", "world.size=[256,128]", "growth.b=step(0.5, a) - b", "init.seed=9"]);
        Assert.Multiple(() =>
        {
            Assert.That(recipe.Params["mu"], Is.EqualTo(0.25));
            Assert.That(recipe.Kernels["ring"].Rings![0].R, Is.EqualTo(7));
            Assert.That(recipe.World.Size, Is.EqualTo(new[] { 256, 128 }));
            Assert.That(recipe.Growth["b"], Is.EqualTo("step(0.5, a) - b"));
            Assert.That(recipe.Init.Seed, Is.EqualTo(9));
        });
    }

    [Test]
    public void OverrideMayAddParameterTogetherWithItsFormula() =>
        Assert.That(RecipeFile.Parse(TestRecipes.Minimal, ["params.k=2", "growth.b=k*a - b"]).Params["k"], Is.EqualTo(2));

    [TestCase("params.muu=1", "did you mean 'mu'")]
    [TestCase("params.mu=abc", "params.mu")]
    [TestCase("wurld.dt=1", "wurld")]
    [TestCase("world.dt=0", "world.dt")]
    [TestCase("world.sise=[64,64]", "sise")]
    [TestCase("kernels.ring.rings.5.r=1", "5")]
    [TestCase("kernels.ring.rings.0.r=60", "below half the world")]
    [TestCase("potentials.u.0.kernel=rong", "did you mean 'ring'")]
    [TestCase("potentials.u.0.kernel=arrow", "angular")]
    [TestCase("potentials.u.0.from=c", "known: a, b")]
    [TestCase("growth.a=to_a", "vector")]
    [TestCase("growth.a=bump(u, mu", "growth.a")]
    [TestCase("init.type=noize", "init")]
    [TestCase("init.radius=[9,3]", "init.radius")]
    [TestCase("nonsense", "path=value")]
    public void ExplainsMistakes(string change, string hint) =>
        Assert.That(() => RecipeFile.Parse(TestRecipes.Minimal, [change]), Throws.TypeOf<RecipeException>().With.Message.Contains(hint));

    [TestCase("{", "line")]
    [TestCase("[]", "")]
    [TestCase("{}", "schema")]
    public void RejectsBrokenFiles(string json, string hint) =>
        Assert.That(() => RecipeFile.Parse(json), Throws.TypeOf<RecipeException>().With.Message.Contains(hint));

    [Test]
    public void WarnsAboutUnusedParts()
    {
        var recipe = RecipeFile.Parse(TestRecipes.Minimal, ["growth.a=0.5 - a", "growth.b=0.5 - b"]);
        Assert.That(new SimulationModel(recipe).Warnings, Has.Length.EqualTo(4)); // mu, sigma, u, to_a
    }

    [Test]
    public void RejectsUnsupportedPixelCounts() =>
        Assert.That(() => new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal), 1.5), Throws.TypeOf<RecipeException>());
}
