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
}
