using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Tests;

public class AnalysisTests
{
    private const int W = 64, H = 32;

    private static float[] Draw(Func<int, int, bool> inside)
    {
        var field = new float[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                field[y * W + x] = inside(x, y) ? 1 : 0;
        return field;
    }

    private static IReadOnlyList<Blob> Find(Func<int, int, bool> inside, int w = W, int h = H)
    {
        var matter = new byte[w * h];
        for (int i = 0; i < matter.Length; i++) matter[i] = inside(i % w, i / w) ? (byte)255 : (byte)0;
        return BlobFinder.Find(matter, 0, new Grid(w, h), 1).Blobs;
    }

    [Test]
    public void BlobAcrossTheCornerIsOneBlob()
    {
        var blob = Find((x, y) => (x < 3 || x >= 61) && (y < 3 || y >= 29)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(blob.Area, Is.EqualTo(36));
            Assert.That(blob.X, Is.EqualTo(63.5).Within(1e-9)); // between column 63 and column 0
            Assert.That(blob.Y, Is.EqualTo(31.5).Within(1e-9));
            Assert.That(blob.Elongation, Is.EqualTo(1).Within(1e-6));
        });
    }

    [Test]
    public void MeasuresElongationAndIgnoresSpecks()
    {
        var blob = Find((x, y) => (x is >= 10 and < 30 && y is >= 5 and < 10) || (x is 50 or 51 && y == 20)).Single();
        Assert.That(blob.Elongation, Is.EqualTo(Math.Sqrt((400 - 1) / (25.0 - 1))).Within(1e-6));
    }

    [Test]
    public void StretchTellsDiscsRingsAndCurledWormsApart()
    {
        static double R(int x, int y) => Math.Sqrt((x - 128) * (x - 128) + (y - 128) * (y - 128));
        Blob disc = Find((x, y) => R(x, y) < 30, 256, 256).Single(), ring = Find((x, y) => R(x, y) is > 15 and < 30, 256, 256).Single();
        Blob worm = Find((x, y) => R(x, y) is > 50 and < 60 && !(x > 128 && Math.Abs(y - 128) < 10), 256, 256).Single(); // nearly closed
        Assert.Multiple(() =>
        {
            Assert.That(disc.Stretch, Is.EqualTo(1).Within(0.05));
            Assert.That(disc.Holes, Is.Zero);
            Assert.That(ring.Stretch, Is.EqualTo(1).Within(0.05));
            Assert.That(ring.Holes, Is.EqualTo(1));
            Assert.That(worm.Stretch, Is.EqualTo(Math.Pow(2 * (325 + 12), 2) / (4 * Math.PI * 325 * 12)).Within(15).Percent); // 325 long, 12 wide
            Assert.That(worm.Elongation, Is.LessThan(1.5)); // blind to the curl
        });
    }

    [Test]
    public void HairsDoNotMakeABodyLong()
    {
        static double R(int x, int y) => Math.Sqrt((x - 64) * (x - 64) + (y - 64) * (y - 64));
        // a round body holds a thin membrane by a bridge; the membrane has a gap on the other side
        static bool Cell(int x, int y) => R(x, y) < 18 || R(x, y) is > 30 and < 32 && !(x > 64 && Math.Abs(y - 64) < 5) || x is > 32 and < 48 && Math.Abs(y - 64) < 2;
        static bool Hair(int x, int y) => R(x, y) is > 30 and < 32 && !(x > 64 && Math.Abs(y - 64) < 5);
        Assert.That(Find(Cell, 128, 128).Single().Stretch, Is.EqualTo(1).Within(0.1));
        Assert.That(Find(Hair, 128, 128).Single().Stretch, Is.GreaterThan(5), "alone, a hair is a long thin creature");
    }

    [Test]
    public void BandAroundTheWorldHasNoPosition()
    {
        var band = Find((_, y) => y is >= 10 and < 20).Single();
        Assert.That(band.Spans);
        Assert.That(band.Stretch, Is.GreaterThan(1));
    }

    [TestCase(40, 30)]
    [TestCase(2, 62)] // across the edges of the world
    public void NucleusBelongsToItsCell(int centerX, int centerY)
    {
        double Distance(int x, int y) => Math.Sqrt(Math.Pow((x - centerX + 192) % 128 - 64, 2) + Math.Pow((y - centerY + 96) % 64 - 32, 2));
        bool Inside(int x, int y) => Distance(x, y) is < 4 or (> 9 and < 12);
        var cell = Find(Inside, 128, 64).Single();
        Assert.That(cell.Area, Is.EqualTo(Enumerable.Range(0, 128 * 64).Count(i => Inside(i % 128, i / 128))));
        Assert.That((cell.X + 0.5) % 128, Is.EqualTo(centerX + 0.5).Within(0.1));
        Assert.That((cell.Y + 0.5) % 64, Is.EqualTo(centerY + 0.5).Within(0.1));
        Assert.That((cell.Holes, cell.Stretch), Is.EqualTo((1, 1.0)).Using<(int, double)>((a, b) => a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) < 0.1));
    }

    [Test]
    public void CreatureInAWideLoopIsOnItsOwn()
    {
        var blobs = Find((x, y) => Math.Sqrt(Math.Pow(x - 64, 2) + Math.Pow(y - 64, 2)) is < 4 or (> 40 and < 44), 128, 128);
        Assert.That(blobs, Has.Count.EqualTo(2));
    }

    [Test]
    public void NetAroundTheWorldHasHoles()
    {
        var net = Find((x, y) => x % 16 < 6 || y % 16 < 6, 64, 64).Single();
        Assert.That(net.Spans);
        Assert.That((net.Holes, net.Meshes), Is.EqualTo((15, 0))); // 16 empty areas, one of which counts as the outside
        Assert.That(net.Stretch, Is.GreaterThan(4));

        var thin = Find((x, y) => x % 32 < 4 || y % 32 < 4, 128, 128).Single();
        Assert.That((thin.Holes, thin.Meshes), Is.EqualTo((15, 15)));
    }

    [Test]
    public void BeadsOfAWormAreNoMeshes()
    {
        var worm = Find((x, y) => x is >= 10 and < 110 && y is >= 20 and < 32 && !(x % 10 is >= 3 and < 8 && y is >= 23 and < 28), 128, 64).Single();
        Assert.That((worm.Holes, worm.Meshes), Is.EqualTo((10, 0)));
        Assert.That(worm.Stretch, Is.EqualTo(1.85).Within(0.01));
    }

    [TestCase(1, 1, 0, 3, 2.8, 0, "gliders")]
    [TestCase(1, 1, 0, 6, 0.6, -50, "gliders")] // circling
    [TestCase(1, 1, 0, 0.02, 0.01, 0, "resting")]
    [TestCase(1.4, 1, 0, 3, 0.3, 0, "restless")]
    [TestCase(1.5, 1, 2, 2, 0.9, 0, "dividing")]
    [TestCase(2.5, 1, 0, 3.5, 0.3, 0, "worms")]
    [TestCase(40, 2, 0.6, 0, 0, 0, "worms")]
    [TestCase(700, 90, 0, 0, 0, 0, "net")]
    [TestCase(0, 0, 0, 0, 0, 0, "none")]
    public void NamesTheBehaviour(double stretch, double meshes, double divisions, double speed, double drift, double turning, string expected) =>
        Assert.That(Behaviour.Classify(stretch, meshes, divisions, new Motion(speed, drift, turning)), Is.EqualTo(expected));

    [Test]
    public void PiecesWithANarrowGapBelongTogether()
    {
        Assert.That(Find((x, y) => y is >= 5 and < 15 && x is >= 10 and < 30 and not 20), Has.Count.EqualTo(1));
        Assert.That(Find((x, y) => y is >= 5 and < 15 && x is >= 10 and < 30 and not (>= 18 and < 23)), Has.Count.EqualTo(2));
    }

    [Test]
    public void MeasuresActivityPerUnitOfTime()
    {
        float[] now = Draw((x, _) => x < 32), before = [.. now.Select(v => v * 0.9f)];
        var m = Metrics.Measure(5, now, before, 1, new Grid(W, H), 1, 0.1);
        Assert.Multiple(() =>
        {
            Assert.That(m.Mass, Is.EqualTo(0.5).Within(1e-6));
            Assert.That(m.Activity, Is.EqualTo(1).Within(1e-4)); // 10% of the mass in 0.1 units of time
            Assert.That(m.Occupied, Is.EqualTo(0.5));
            Assert.That(m.Largest, Is.EqualTo(0.5));
        });
    }

    [Test]
    public void RecognisesOutcomes()
    {
        string Outcome(float value, float change, int width) =>
            Core.Analysis.Outcome.Classify(Metrics.Measure(1, [.. Draw((x, _) => x < width).Select(v => v * value)],
                [.. Draw((x, _) => x < width).Select(v => v * (value - change))], 1, new Grid(W, H), 1, 0.1));
        Assert.Multiple(() =>
        {
            Assert.That(Outcome(0, 0, W), Is.EqualTo("dead"));
            Assert.That(Outcome(1, 0, 20), Is.EqualTo("frozen"));
            Assert.That(Outcome(1, 0.1f, 20), Is.EqualTo("active"));
            Assert.That(Outcome(1, 0.1f, W), Is.EqualTo("filled"));
            Assert.That(Outcome(float.NaN, 0, 20), Is.EqualTo("invalid"));
        });
    }

    [Test]
    public void CsvRowsMatchTheHeader() =>
        Assert.That(Metrics.Measure(0, new float[2 * W * H], null, 2, new Grid(W, H), 1, 0.1).ToCsv().Split(','),
            Has.Length.EqualTo(Metrics.CsvHeader(["a", "b"]).Split(',').Length));

    [Test]
    public void MedianIsWeighted() =>
        Assert.That(Metrics.Median([(1, 1), (2, 1), (3, 1), (9, 10)]), Is.EqualTo(9));
}
