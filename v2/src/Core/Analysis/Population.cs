namespace KernelAutomata.Core.Analysis;

/// <summary>What the creatures of a world do. Typical values are medians weighted by area.</summary>
/// <param name="Creatures">Established individuals alive now.</param>
/// <param name="Divisions">Since the start, like mergers and deaths.</param>
public sealed record Population(int Creatures, double Speed, double Drift, double Turning, int Divisions, int Mergers, int Deaths)
{
    public const string CsvHeader = "creatures,speed,drift,turning,divisions,mergers,deaths";

    public static Population Of(CreatureTracker tracker, double dt)
    {
        var motions = tracker.Alive.Where(c => c.Established).Select(c => (Motion: c.MotionOf(dt), c.Last.Area)).ToArray();
        double Typical(Func<Motion, double> value) => Metrics.Median(motions.Select(m => (value(m.Motion), m.Area)));
        return new Population(motions.Length, Typical(m => m.Speed), Typical(m => m.Drift), Typical(m => m.Turning),
            tracker.Divisions, tracker.Mergers, tracker.Deaths);
    }

    public string ToCsv() => Csv.Row([Creatures, Speed, Drift, Turning, Divisions, Mergers, Deaths]);
}
