using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Tests;

/// <summary>Draws moving discs and checks what the tracker makes of them. One step is one unit of time.</summary>
public class TrackerTests
{
    private const int Size = 128;

    private static CreatureTracker Watch(int steps, Func<int, IEnumerable<(double X, double Y, double Radius)>> discsAt, int every = 1)
    {
        var tracker = new CreatureTracker(new Grid(Size, Size), 1, 1);
        for (int t = 0; t <= steps; t += every)
        {
            var matter = new byte[Size * Size];
            foreach (var (cx, cy, r) in discsAt(t))
                for (int i = 0; i < matter.Length; i++)
                {
                    double dx = Math.IEEERemainder(i % Size - cx, Size), dy = Math.IEEERemainder(i / Size - cy, Size);
                    if (dx * dx + dy * dy < r * r) matter[i] = 255;
                }
            tracker.Add(t, BlobFinder.Find(matter, 0, new Grid(Size, Size), 1));
        }
        return tracker;
    }

    private static int[] Events(CreatureTracker t) => [t.Divisions, t.Mergers, t.Deaths];

    [Test]
    public void FollowsAGliderAroundTheWorld()
    {
        var glider = Watch(100, t => [(20 + 3 * t, 100 + t, 6)]).Alive.Single();
        var motion = glider.MotionOf(1);
        Assert.Multiple(() =>
        {
            Assert.That(glider.BornBy, Is.EqualTo(Birth.Start));
            Assert.That(glider.Last.X, Is.EqualTo(320).Within(0.5)); // two and a half worlds further
            Assert.That(motion.Speed, Is.EqualTo(Math.Sqrt(10)).Within(0.01));
            Assert.That(motion.Drift, Is.EqualTo(Math.Sqrt(10)).Within(0.01));
            Assert.That(motion.Turning, Is.Zero.Within(0.1));
        });
    }

    [Test]
    public void FollowsAGliderThatLeavesItsOldPlace() =>
        Assert.That(Watch(40, t => [(20 + (t < 4 ? 5 * t : 12 * t - 28), 64, 5)]).Creatures, Has.Count.EqualTo(1));

    [TestCase(30)]
    [TestCase(-30)]
    public void MeasuresCircling(double degrees)
    {
        var motion = Watch(60, t =>
        {
            var (sin, cos) = Math.SinCos(t * degrees * Math.PI / 180);
            return [(64 + 12 * cos, 64 + 12 * sin, 8)];
        }).Alive.Single().MotionOf(1);
        Assert.That(motion.Turning, Is.EqualTo(degrees).Within(1)); // positive is clockwise, because y points down
        Assert.That(motion.Speed, Is.EqualTo(2 * 12 * Math.Sin(15 * Math.PI / 180)).Within(0.2));
        Assert.That(motion.Drift, Is.EqualTo(2 * 12 * Math.Abs(Math.Sin(300 * Math.PI / 180)) / 20).Within(0.05)); // 20 turns of 30 degrees
    }

    [Test]
    public void RestingCreatureHasNoTurning()
    {
        var motion = Watch(40, t => [(64, 64, 8 + 0.5 * Math.Sin(t))]).Alive.Single().MotionOf(1);
        Assert.That(motion.Speed, Is.LessThan(0.05));
        Assert.That(motion.Turning, Is.Zero);
    }

    [Test]
    public void CountsADivision()
    {
        var tracker = Watch(60, t => [(64 - Math.Max(0, t - 20), 64, 9), (64 + Math.Max(0, t - 20), 64, 9)]);
        Assert.That(Events(tracker), Is.EqualTo(new[] { 1, 0, 0 }));
        Assert.That(tracker.Alive.Select(c => c.Parent), Is.EquivalentTo(new int?[] { null, 1 }));
    }

    [Test]
    public void IgnoresAShedSpeck()
    {
        var tracker = Watch(60, t => t is > 20 and < 27 ? [(64, 64, 9), (64 + t - 14, 64, 3)] : [(64, 64, 9)]);
        Assert.That(Events(tracker), Is.EqualTo(new[] { 0, 0, 0 }));
        Assert.That(tracker.Creatures.Count(c => c.Established), Is.EqualTo(1));
    }

    [Test]
    public void TouchingBrieflyIsNoMerger()
    {
        // two discs that approach, overlap for a few steps and part again
        var tracker = Watch(80, t => { double d = 8 + Math.Abs(t - 40); return [(64 - d, 64, 11), (64 + d, 64, 11)]; });
        Assert.That(Events(tracker), Is.EqualTo(new[] { 0, 0, 0 }));
        Assert.That(tracker.Alive.Select(c => c.Id), Is.EquivalentTo(new[] { 1, 2 }));
    }

    [Test]
    public void SpeckIsNotTheCreatureThatWasAbsorbed()
    {
        // the right one joins the left one; a speck breaks off soon after and dissolves
        var tracker = Watch(50, t => t switch
        {
            < 20 => [(40, 64, 10), (66, 64, 10)],
            < 23 => [(44, 64, 10), (60, 64, 10), (60, 76, 3)],
            < 25 => [(44, 64, 10), (60, 64, 10), (60, 79, 3)],
            _ => [(44, 64, 10), (60, 64, 10)],
        });
        Assert.That(Events(tracker), Is.EqualTo(new[] { 0, 1, 0 }));
    }

    [Test]
    public void HalfThatJoinsANeighbourIsNoDeath()
    {
        var tracker = Watch(40, t => t < 20 ? [(40, 64, 14), (64, 64, 10), (88, 64, 5)] : [(40, 64, 14), (68, 64, 10), (82, 64, 6)]);
        Assert.That(Events(tracker), Is.EqualTo(new[] { 0, 0, 0 }));
        Assert.That(tracker.Creatures, Has.Count.EqualTo(2));
    }

    [Test]
    public void CountsAMergerAndADeath()
    {
        var tracker = Watch(80, t =>
        {
            double d = Math.Max(0, 40 - t);
            var pair = new[] { (64 - d, 40.0, 8.0), (64 + d, 40.0, 8.0) };
            return t < 30 ? [.. pair, (64, 100, 8)] : pair;
        });
        Assert.That(Events(tracker), Is.EqualTo(new[] { 0, 1, 1 }));
        Assert.That(tracker.Creatures.Count(c => c.EndedBy == End.Merged && c.MergedInto != null), Is.EqualTo(1));
    }
}
