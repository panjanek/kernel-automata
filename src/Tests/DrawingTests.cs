using KernelAutomata.Cli;
using KernelAutomata.Core.Model;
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
    public void EmptyWorldShowsTheBackgroundAndMatterItsColour([ValueSource(nameof(PaletteNames))] string name)
    {
        Assert.That(Palette.TryGet(name, out var palette));
        var image = palette.Paint([0, 1, 0, 0, 0, 1], 2, 3, 1);
        Color empty = At(image, 0, 0), first = At(image, 1, 0), second = At(image, 2, 0);
        Assert.That(new[] { empty, first, second }, Is.Unique);
        Assert.That(empty.R + empty.G + empty.B > 1.5f, Is.EqualTo(name is "paper" or "botanic" or "blueprint"));
    }

    private static IEnumerable<string> PaletteNames => Palette.Names;

    [Test]
    public void ARampRunsThroughItsColours()
    {
        Assert.That(Palette.TryParseRamp("#f00>#0f0>#00f", out var ramp));
        var image = new Palette(Color.Black, [ramp]).Paint([.. Enumerable.Range(0, 100).Select(i => i / 99f)], 1, 100, 1);
        Color[] colors = [.. Enumerable.Range(0, 100).Select(i => At(image, i, 0))];
        Assert.That(colors[0], Is.EqualTo(Color.Black));
        Assert.That(colors[99], Is.EqualTo(new Color(0, 0, 1)));
        Assert.That(colors.Max(c => c.R), Is.GreaterThan(0.95f));
        Assert.That(colors.Max(c => c.G), Is.GreaterThan(0.95f));
        Assert.That(Palette.TryParseRamp("#f00>", out _), Is.False);
    }

    [Test]
    public void KeyframesReachTheirValuesWithoutOvershooting()
    {
        Assert.That(new Keyframes(7).At(0.3), Is.EqualTo(7));
        Assert.That(new Keyframes(0, 360).At(0.25), Is.EqualTo(90).Within(1e-9));
        var path = new Keyframes(1, 1, 5, 3);
        double[] values = [.. Enumerable.Range(0, 301).Select(i => path.At(i / 300.0))];
        Assert.That(new[] { values[0], values[50], values[100], values[200], values[300] }, Is.EqualTo(new double[] { 1, 1, 1, 5, 3 }).Within(1e-9));
        Assert.That(values, Has.All.InRange(1, 5));
        Assert.That(values.Zip(values.Skip(1), (a, b) => Math.Abs(b - a)).Max(), Is.LessThan(0.08), "no jumps");
        Assert.That(new Keyframes(1, 4).AtFactor(0.5), Is.EqualTo(2).Within(1e-9));
    }

    [Test]
    public void AFlightGoesOnPastItsFirstAndLastPlace()
    {
        Assert.That(new Keyframes(7).Passing(0.3), Is.EqualTo(7));
        var path = new Keyframes(0, 10, 20, 50);
        Assert.That(new[] { path.Passing(0), path.Passing(1 / 3.0), path.Passing(2 / 3.0), path.Passing(1) }, Is.EqualTo(new double[] { 0, 10, 20, 50 }).Within(1e-9));
        Assert.That(new[] { path.Passing(-0.1), path.Passing(0.1), path.Passing(1.1) }, Is.EqualTo(new double[] { -3, 3, 59 }).Within(1e-9), "no rest at the ends");
        double[] values = [.. Enumerable.Range(-50, 1101).Select(i => path.Passing(i / 1000.0))], steps = [.. values.Zip(values.Skip(1), (a, b) => b - a)];
        Assert.That(steps, Has.All.InRange(0.02, 0.12));
        Assert.That(steps.Zip(steps.Skip(1), (a, b) => Math.Abs(b - a)).Max(), Is.LessThan(0.002), "no kinks");
    }

    [Test]
    public void FogChangesDuringAVideo()
    {
        var volume = VolumeOptions.Read(new Arguments(["run", "--endless", "--fog", "170:170:90"], VolumeOptions.Flags), scale: 2);
        Assert.That(new[] { 0, 0.5, 1 }.Select(share => volume.LookAt(share).Fog), Is.EqualTo(new[] { 340.0, 340, 180 }).Within(1e-9), "in cells");
        Assert.That(volume.LookAt(0.75).Fog, Is.InRange(181, 339));
        Assert.That(volume.LookAt(1) with { Fog = 340 }, Is.EqualTo(volume.Look));

        Assert.That(VolumeOptions.Read(new Arguments(["run", "--endless"], VolumeOptions.Flags), scale: 2).LookAt(0.5).Fog, Is.Zero);
        Assert.That(() => VolumeOptions.Read(new Arguments(["run", "--endless", "--fog", "90:0"], VolumeOptions.Flags), scale: 2), Throws.TypeOf<UsageException>().With.Message.Contains("--fog"));
    }

    [Test]
    public void ACameraThatFliesLooksWhereItFlies()
    {
        // first to the right, then down in the flat picture, where the camera also sinks
        var path = FlightPath.Read(Eye("0,0,50:10,0,50:20,0,50:20,10,5:20,20,5"), volume: false)!;
        Assert.That(path.At(0.25), Is.EqualTo(new Place(10, 0, 50)));
        Assert.That(path.At(1).Z, Is.EqualTo(5));
        Assert.That(path.Direction(0), Is.EqualTo((90.0, 0.0)).Within(1e-6));
        Assert.That(path.Direction(0.5).Turn, Is.EqualTo(135).Within(1e-6));
        Assert.That(path.Direction(1), Is.EqualTo((180.0, 0.0)).Within(1e-6));

        // in a volume z leads away from the viewer and y down
        path = FlightPath.Read(Eye("0,0,0:0,10,10:0,20,20"), volume: true)!;
        Assert.That(path.Direction(0.5), Is.EqualTo((0.0, 45.0)).Within(1e-6));

        Assert.That(FlightPath.Read(new Arguments(["run"]), volume: false), Is.Null);
        Assert.That(() => FlightPath.Read(Eye("1,2"), volume: false), Throws.TypeOf<UsageException>().With.Message.Contains("X,Y,HEIGHT"));
        Assert.That(() => FlightPath.Read(Eye("1,2,3", "--zoom", "2"), volume: false), Throws.TypeOf<UsageException>().With.Message.Contains("--zoom"));

        static Arguments Eye(string places, params string[] more) => new(["run", "--eye", places, .. more]);
    }

    [Test]
    public void ACameraThatFliesCanLookAtSomething()
    {
        // 30 above the ground and 30 before a place that lies to the right, then further up
        var path = FlightPath.Read(new Arguments(["run", "--eye", "0,0,30:0,0,40", "--at", "30,0"]), volume: false)!;
        Assert.That(path.Direction(0), Is.EqualTo((90.0, 45.0)).Within(1e-6));
        Assert.That(path.Direction(1).Tilt, Is.EqualTo(Math.Atan2(40, 30) * 180 / Math.PI).Within(1e-6));

        // both move; in a volume y points down
        path = FlightPath.Read(new Arguments(["run", "--eye", "0,0,0:0,10,0", "--at", "0,10,10:10,10,0"]), volume: true)!;
        Assert.That(path.Direction(0), Is.EqualTo((0.0, 45.0)).Within(1e-6));
        Assert.That(path.Direction(1), Is.EqualTo((90.0, 0.0)).Within(1e-6));
        Assert.That(() => FlightPath.Read(new Arguments(["run", "--eye", "1,2,3", "--at", "1,2"]), volume: true), Throws.TypeOf<UsageException>().With.Message.Contains("--at must be X,Y,Z"));

        // a steady flight along a bend past a steady target: the head turns steadily too, without a jerk at the given places
        string Places(Func<double, (double, double, double)> at) => string.Join(':', Enumerable.Range(0, 13).Select(i => at(i / 12.0)).Select(p => FormattableString.Invariant($"{p.Item1:f2},{p.Item2:f2},{p.Item3:f2}")));
        path = FlightPath.Read(new Arguments(["run", "--eye", Places(s => (100 * Math.Sin(2 * s), 0, 100 * Math.Cos(2 * s))), "--at", Places(s => (20 * s, 30, 0))]), volume: true)!;
        double[] turn = [.. Enumerable.Range(0, 301).Select(i => path.Direction(i / 300.0).Turn)];
        for (int i = 1; i < turn.Length; i++) if (turn[i] - turn[i - 1] < -180) turn[i] += 360; else if (turn[i] - turn[i - 1] > 180) turn[i] -= 360;
        double[] jerks = [.. Enumerable.Range(1, 299).Select(i => Math.Abs(turn[i + 1] - 2 * turn[i] + turn[i - 1]))];
        Assert.That(jerks.Max(), Is.LessThan(0.02), "degrees from picture to picture");
    }

    [Test]
    public void FollowsACreatureAcrossTheEdges()
    {
        string folder = Directory.CreateTempSubdirectory("ka-follow").FullName;
        try
        {
            // number 1 flies right through the edge of a world of 100, number 2 is seen only once
            var rows = Enumerable.Range(0, 41).Select(i => $"{10 * i},1,{(80 + i) % 100},50,12").Append("400,2,3,3,500");
            File.WriteAllLines(Path.Combine(folder, "tracks.csv"), rows.Prepend("step,id,x,y,area"));
            var path = FollowPath.Read(folder, [100, 100]);
            Assert.That(path.At(0), Is.EqualTo(new double[] { 80, 50 }).Within(1e-6));
            Assert.That(path.At(205), Is.EqualTo(new double[] { 100.5, 50 }).Within(1e-6));
            Assert.That(path.At(9999), Is.EqualTo(new double[] { 120, 50 }).Within(1e-6));
        }
        finally { Directory.Delete(folder, true); }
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
        Assert.That(RenderCommand.MakeView(512, 512, 1, null, 640, true, 360), Is.EqualTo(new View(0, 112, 512, 288, 640, 360)), "cut to the shape of the picture");
        Assert.That(RenderCommand.MakeView(1024, 512, 1, null, null, true, 256), Is.EqualTo(new View(0, 0, 1024, 512, 512, 256)));
    }

    [TestCase(1, 0, 0)]
    [TestCase(-3, 5, 0)]
    [TestCase(7, -9, 2)]
    public void MeanOfStatesFollowsACreature(int dx, int dy, int dz)
    {
        // two planes with one full cell each; in the second state both have moved
        var grid = new Grid(8, 4, dz == 0 ? 1 : 4);
        float[] World(int x, int y, int z)
        {
            var state = new float[2 * grid.Cells];
            int At(int a, int size) => ((a % size) + size) % size;
            for (int plane = 0; plane < 2; plane++)
                state[plane * grid.Cells + (At(z, grid.Depth) * grid.Height + At(y + plane, grid.Height)) * grid.Width + At(x, grid.Width)] = 1;
            return state;
        }
        float[] sum = World(2, 1, 0);
        RenderCommand.AddMoved(sum, World(2 + dx, 1 + dy, dz), grid, grid.IsFlat ? [dx, dy] : [dx, dy, dz]);
        Assert.That(sum, Is.EqualTo(World(2, 1, 0).Select(v => 2 * v)));
    }

    [Test]
    public void PicturesBetweenStatesMixBoth()
    {
        Assert.That(RenderCommand.MixOf(3, 1, 9), Is.EqualTo(new double[] { 1 }));
        Assert.That(RenderCommand.MixOf(3.25, 1, 9), Is.EqualTo(new[] { 0.75, 0.25 }).Within(1e-9));
        Assert.That(RenderCommand.MixOf(3.5, 3, 9), Is.EqualTo(new[] { 1, 2, 2, 1 }.Select(s => s / 6.0)).Within(1e-9));
        Assert.That(RenderCommand.MixOf(7, 4, 9), Is.EqualTo(new[] { 0.5, 0.5 }).Within(1e-9), "only two are left");
        Assert.That(RenderCommand.MixOf(8, 1, 9), Is.EqualTo(new double[] { 1 }));

        // the mean moment of the states moves as evenly as the pictures
        double Moment(double position) => RenderCommand.MixOf(position, 2, 9).Select((share, i) => share * ((int)position + i)).Sum();
        Assert.That(new[] { 2, 2.3, 2.9, 3, 3.4 }.Select(p => Moment(p) - p), Is.All.EqualTo(0.5).Within(1e-9));
    }
}
