using KernelAutomata.Cli;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Tests;

public class DrawingTests
{
    private static Color At(Image image, int x, int y)
    {
        int i = (y * image.Width + x) * 3;
        return new Color(image.Rgb[i] / 255f, image.Rgb[i + 1] / 255f, image.Rgb[i + 2] / 255f);
    }

    [Test]
    public void ViewKeepsTheAverageWhenShrinking()
    {
        float[] state = [.. Enumerable.Range(0, 64 * 32).Select(i => (i * 7919 % 101) / 100f)];
        var small = new View(0, 0, 64, 32, 16, 8).Apply(state, 1, 64, 32);
        Assert.That(small, Has.Length.EqualTo(16 * 8));
        Assert.That(small.Average(), Is.EqualTo(state.Average()).Within(1e-4));
    }

    [Test]
    public void ViewReachesAcrossTheEdges()
    {
        float[] state = [.. Enumerable.Range(0, 8 * 4).Select(i => (float)i)];
        var corner = new View(6, 3, 4, 2, 4, 2).Apply(state, 1, 8, 4);
        Assert.That(corner, Is.EqualTo(new float[] { 30, 31, 24, 25, 6, 7, 0, 1 }));
    }

    [Test]
    public void ViewEnlargesSmoothly()
    {
        var wide = new View(0, 0, 4, 1, 16, 1).Apply([0, 1, 1, 0], 1, 4, 1);
        Assert.That(wide, Has.All.InRange(0, 1));
        Assert.That(Enumerable.Range(1, 15).Max(i => Math.Abs(wide[i] - wide[i - 1])), Is.LessThan(0.26));
    }

    [Test]
    public void EmptyWorldShowsTheBackgroundAndMatterItsColour([Values("neon", "ember", "ocean", "paper", "mono")] string name)
    {
        Assert.That(Palette.TryGet(name, out var palette));
        var image = palette.Paint([0, 1, 0, 0, 0, 1], 2, 3, 1);
        Color empty = At(image, 0, 0), first = At(image, 1, 0), second = At(image, 2, 0);
        Assert.That(new[] { empty, first, second }, Is.Unique);
        Assert.That(empty.R + empty.G + empty.B > 1.5f, Is.EqualTo(name == "paper"));
    }

    [Test]
    public void ReadsColours()
    {
        Assert.That(Color.TryParse("#f80", out var c));
        Assert.That(c, Is.EqualTo(new Color(1, 136 / 255f, 0)));
        Assert.That(Color.TryParse("336699", out _));
        Assert.That(Color.TryParse("#12345", out _), Is.False);
        Assert.That(Color.TryParse("orange", out _), Is.False);
    }

    [Test]
    public void TextIsCutOffAtTheBorder()
    {
        var image = new Image(20, 10, Color.Black);
        image.Write("Hello, world ✓", 2, 1, Color.White);
        image.Write("up", -3, -4, Color.White, 3);
        Assert.That(image.Rgb.Count(b => b == 255), Is.GreaterThan(30));
    }

    [Test]
    public void SheetHoldsAllTiles([Values(1, 2, 7)] int count)
    {
        var red = new Color(1, 0, 0);
        var page = Sheet.Compose([.. Enumerable.Range(0, count).Select(i => ($"tile {i}", new Image(30, 20, red)))]);
        Assert.That(Enumerable.Range(0, page.Width * page.Height).Count(i => At(page, i % page.Width, i / page.Width) == red), Is.EqualTo(count * 600));
    }

    [Test]
    public void CropIsGivenInWorldUnits()
    {
        var view = RenderCommand.MakeView(1024, 512, 2, [500, 10, 101, 50], null, even: true);
        Assert.That(view, Is.EqualTo(new View(1000, 20, 202, 100, 202, 100)));
        Assert.That(RenderCommand.MakeView(1024, 512, 2, null, 333, even: true).OutputWidth, Is.EqualTo(334));
        Assert.That(() => RenderCommand.MakeView(1024, 512, 2, [0, 0, 600, 10], null, false), Throws.TypeOf<UsageException>());
    }
}
