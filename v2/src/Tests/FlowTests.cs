using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Tests;

/// <summary>Recipes in which matter moves and carries its rule. The physics itself is checked by the self-test.</summary>
public class FlowTests
{
    private const string Kinds = """
        {
          "schema": 1, "name": "kinds", "world": { "size": [128, 64], "dt": 0.2 },
          "channels": ["body", "food"],
          "kernels": { "near": { "rings": [ { "r": 5, "width": 2 } ] }, "here": { "rings": [ { "r": 0, "width": 1 } ] } },
          "potentials": { "u": [ { "kernel": "near", "from": "body" } ], "s": [ { "kernel": "near", "from": "scent" } ], "c": [ { "kernel": "here", "from": "body" } ] },
          "params": { "mu": 0.3 },
          "species": { "red": { "tag": 1 }, "blue": { "tag": -1, "mu": 0.2 } },
          "signals": { "scent": "body*tag" },
          "flow": { "spread": 0.5, "attraction": { "body": "4*bump(u, mu, 0.1) - c^2 + food" }, "strength": "tag*s" },
          "growth": { "food": "0.1*(1 - food) - body*food" },
          "init": { "type": "spots", "spots": [
            { "x": 30, "y": 32, "radius": 10, "values": { "body": 0.8, "food": 0.5 } },
            { "x": 90, "y": 32, "radius": 10, "values": { "body": 1.5 } } ] }
        }
        """;

    private static SimulationModel Model(params string[] changes) => new(RecipeFile.Parse(Kinds, changes));

    [Test]
    public void SurvivesBeingWrittenAndRead()
    {
        string json = RecipeFile.ToJson(RecipeFile.Parse(Kinds));
        Assert.That(RecipeFile.ToJson(RecipeFile.Parse(json)), Is.EqualTo(json));
        Assert.That(json, Does.Contain("strength").And.Contain("scent"));
    }

    [TestCase("flow.spread=0", "flow.spread")]
    [TestCase("flow.attraction.body=bump(u, mu", "flow.attraction.body")]
    [TestCase("flow.attraction.body=-body^2", "small kernel")]
    [TestCase("flow.attraction.bodi=\"1\"", "did you mean 'body'")]
    [TestCase("flow.strength=tagg", "did you mean 'tag'")]
    [TestCase("growth={}", "no formula for channel 'food'")]
    [TestCase("signals.scent=u", "unknown")]
    [TestCase("species.red.mood=1", "species.blue")]
    [TestCase("init.species=[\"green\"]", "known: red, blue")]
    [TestCase("init.spots.0.species=rad", "did you mean 'red'")]
    [TestCase("potentials.s.0.from=sent", "did you mean 'scent'")]
    public void ExplainsWhatIsWrong(string change, string hint) =>
        Assert.That(() => RecipeFile.Parse(Kinds, [change]), Throws.TypeOf<RecipeException>().With.Message.Contains(hint));

    [Test]
    public void SpeciesNeedFlow() => Assert.That(() => RecipeFile.Parse(TestRecipes.Minimal, ["species={\"red\":{\"mu\":0.3}}"]),
        Throws.TypeOf<RecipeException>().With.Message.Contains("need 'flow'"));

    [Test]
    public void MatterStartsWithTheRuleOfItsSpecies()
    {
        var model = Model();
        var state = model.BuildInitialState();
        int cells = model.Width * model.Height, left = 32 * model.Width + 30, right = 32 * model.Width + 90;
        Assert.That(model.Carried, Is.EqualTo(new[] { "tag", "mu" }));
        Assert.That(state, Has.Length.EqualTo(4 * cells));
        Assert.That(new[] { state[left], state[2 * cells + left], state[3 * cells + left] }, Is.EqualTo(new[] { 0.8f, 1, 0.3f }));
        Assert.That(new[] { state[right], state[2 * cells + right], state[3 * cells + right] }, Is.EqualTo(new[] { 1.5f, -1, 0.2f }), "flowing matter may exceed 1");
    }

    [Test]
    public void StartCanChooseSpecies()
    {
        int Cell(SimulationModel m, int x) => m.SpeciesOf(m.BuildInitialState())[32 * m.Width + x];
        var turned = Model("init.species=[\"blue\",\"red\"]");
        var one = Model("init.species=[\"blue\"]", "init.spots.1.species=red");
        Assert.That((Cell(turned, 30), Cell(turned, 90)), Is.EqualTo((1, 0)));
        Assert.That((Cell(one, 30), Cell(one, 90)), Is.EqualTo((1, 0)));
    }

    [Test]
    public void PicturesShowSpeciesInsteadOfTheChannelThatFlows()
    {
        var model = Model();
        Assert.That(model.Shown.Select(s => s.Name), Is.EqualTo(new[] { "red", "blue", "food" }));
        var state = model.BuildInitialState();
        var shown = model.Show(state);
        int cells = model.Width * model.Height, left = 32 * model.Width + 30, right = 32 * model.Width + 90;
        Assert.That(new[] { shown[left], shown[cells + left], shown[2 * cells + left] }, Is.EqualTo(new[] { 0.8f, 0, 0.5f }));
        Assert.That(new[] { shown[right], shown[cells + right] }, Is.EqualTo(new[] { 0, 1.5f }));

        var metrics = Metrics.Measure(0, model, state, null, [0]);
        Assert.That(metrics.ChannelMass[0], Is.EqualTo(state[..cells].Where((_, i) => i % model.Width < 60).Average() * 60 / model.Width).Within(1e-6));
        Assert.That(metrics.Blobs, Is.EqualTo(2));
        Assert.That(Model("flow.attraction={\"body\": \"u\", \"food\": \"-u\"}").Shown.Select(s => s.Name), Is.EqualTo(new[] { "body_red", "body_blue", "food_red", "food_blue" }));
    }

    [Test]
    public void FinePixelsNeedMoreMovesPerStep()
    {
        var recipe = RecipeFile.Parse(Kinds);
        int Moves(double scale) => new SimulationModel(recipe, scale).Structure.Flow!.Substeps;
        Assert.That((Moves(1), Moves(2), Moves(4)), Is.EqualTo((1, 4, 14)));
    }

    [Test]
    public void PatchesKeepValuesAboveOne()
    {
        var patch = new Patch(1, 2, 1, 1, [2.5f, 0.5f]);
        Assert.That(Patch.FromSpec(patch.ToSpec(), 1).Values, Is.EqualTo(patch.Values).Within(0.006f));
        Assert.That(patch.ToSpec().Peak, Is.EqualTo(2.5));
        Assert.That(new Patch(1, 2, 1, 1, [1, 0.5f]).ToSpec().Peak, Is.Null);
    }

    [Test]
    public void DifferentSpeciesCanShareAnEngineButDifferentFormulasCannot()
    {
        string signature = Model().Structure.Signature;
        Assert.That(Model("species.red.tag=0.5", "flow.spread=0.45").Structure.Signature, Is.EqualTo(signature));
        Assert.That(Model("flow.strength=2*tag*s").Structure.Signature, Is.Not.EqualTo(signature));
        Assert.That(Model("signals.scent=2*body*tag").Structure.Signature, Is.Not.EqualTo(signature));
    }
}
