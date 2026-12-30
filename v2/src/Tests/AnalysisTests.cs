using KernelAutomata.Core.Analysis;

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

    [Test]
    public void BlobAcrossTheCornerIsOneBlob()
    {
        var blob = BlobFinder.Find(Draw((x, y) => (x < 3 || x >= 61) && (y < 3 || y >= 29)), W, H, 1).Single();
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
        var blob = BlobFinder.Find(Draw((x, y) => (x is >= 10 and < 30 && y is >= 5 and < 10) || (x == 50 && y == 20)), W, H, 2).Single();
        Assert.That(blob.Elongation, Is.EqualTo(Math.Sqrt((400 - 1) / (25.0 - 1))).Within(1e-6));
    }

    [Test]
    public void MeasuresActivityPerUnitOfTime()
    {
        float[] now = Draw((x, _) => x < 32), before = [.. now.Select(v => v * 0.9f)];
        var m = Metrics.Measure(5, now, before, 1, W, H, 1, 0.1);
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
                [.. Draw((x, _) => x < width).Select(v => v * (value - change))], 1, W, H, 1, 0.1));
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
        Assert.That(Metrics.Measure(0, new float[2 * W * H], null, 2, W, H, 1, 0.1).ToCsv().Split(','),
            Has.Length.EqualTo(Metrics.CsvHeader(["a", "b"]).Split(',').Length));
}
