using KernelAutomata.Cli;

namespace KernelAutomata.Tests;

public class ArgumentsTests
{
    [Test]
    public void ReadsAllForms()
    {
        var args = new Arguments(["file.json", "--steps", "20", "--scale=0.5", "--set", "a=1", "--set=b=2", "--force"], "force");
        Assert.Multiple(() =>
        {
            Assert.That(args.Positional(0, "recipe"), Is.EqualTo("file.json"));
            Assert.That(args.Integer("steps", 1), Is.EqualTo(20));
            Assert.That(args.Number("scale"), Is.EqualTo(0.5));
            Assert.That(args.All("set"), Is.EqualTo(new[] { "a=1", "b=2" }));
            Assert.That(args.Flag("force"));
            Assert.That(args.Integer("seed", 0), Is.Null);
            Assert.That(() => args.RejectUnknown(1), Throws.Nothing);
        });
    }

    [Test]
    public void RejectsMistakes()
    {
        Assert.That(() => new Arguments(["--steps"]), Throws.TypeOf<UsageException>());
        Assert.That(() => new Arguments(["--force=yes"], "force"), Throws.TypeOf<UsageException>());
        Assert.That(() => new Arguments(["--steps", "1.5"]).Integer("steps", 1), Throws.TypeOf<UsageException>());
        Assert.That(() => new Arguments(["--scale", "0"]).Number("scale"), Throws.TypeOf<UsageException>());

        var typo = new Arguments(["a", "b", "--stpes", "5"]);
        typo.Integer("steps", 1);
        Assert.That(() => typo.RejectUnknown(1), Throws.TypeOf<UsageException>().With.Message.Contains("'b'"));
        Assert.That(() => typo.RejectUnknown(2), Throws.TypeOf<UsageException>().With.Message.Contains("--steps"));
    }

    [TestCase("params.mu=0.1:0.2:3", "params.mu", "0.1|0.15|0.2")]
    [TestCase("params.kappa=-1:1:3", "params.kappa", "-1|0|1")]
    [TestCase("world.dt=0.05,0.1", "world.dt", "0.05|0.1")]
    [TestCase("growth.a=bump(u, mu, 1),0.5 - a", "growth.a", "bump(u, mu, 1)|0.5 - a")]
    [TestCase("init.radius=[3,5],[4,9]", "init.radius", "[3,5]|[4,9]")]
    public void ReadsSweepAxes(string text, string path, string values)
    {
        var axis = SweepAxis.Parse("x", text);
        Assert.That((axis.Path, string.Join('|', axis.Values)), Is.EqualTo((path, values)));
    }

    [TestCase("params.mu")]
    [TestCase("params.mu=")]
    [TestCase("params.mu=0.1:0.2:1")]
    [TestCase("params.mu=0.1:x:4")]
    public void RejectsBadSweepAxes(string text) =>
        Assert.That(() => SweepAxis.Parse("x", text), Throws.TypeOf<UsageException>());
}
