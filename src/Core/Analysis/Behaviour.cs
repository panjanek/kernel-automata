namespace KernelAutomata.Core.Analysis;

/// <summary>A rough label for what the creatures of a world do, from numbers that are all in metrics.csv.</summary>
public static class Behaviour
{
    public const string None = "none";

    /// <param name="stretch">Of a typical creature, see <see cref="Blob"/>. About a third of length / width for worms.</param>
    /// <param name="divisions">Divisions per creature during the time observed.</param>
    public static string Classify(double stretch, double meshes, double divisions, Motion motion)
    {
        const double Long = 5, Longish = 2, ManyMeshes = 3, OftenDividing = 0.5, Moving = 0.3, SteadyTurning = 5;
        if (stretch <= 0) return None;
        if (stretch > Long) return meshes >= ManyMeshes ? "net" : "worms";
        if (divisions > OftenDividing) return "dividing";
        if (stretch > Longish) return "worms";
        if (motion.Speed < Moving) return "resting";
        // creatures that only wobble or wriggle move without getting anywhere and without a steady turn
        return motion.Drift > motion.Speed / 2 || Math.Abs(motion.Turning) > SteadyTurning ? "gliders" : "restless";
    }

    /// <summary>Looks at the second half of a run, when the start has been forgotten.</summary>
    public static string Of(IReadOnlyList<(Metrics Metrics, Population Population)> rows)
    {
        var half = rows.Skip(rows.Count / 2).ToArray();
        if (half.Length == 0 || half[^1].Metrics.Blobs == 0) return None;
        double Middle(Func<(Metrics Metrics, Population Population), double> value) => Metrics.Median(half.Select(r => (value(r), 1.0)));
        double creatures = half.Average(r => r.Population.Creatures);
        return Classify(Middle(r => r.Metrics.Stretch), Middle(r => r.Metrics.Meshes),
            (half[^1].Population.Divisions - half[0].Population.Divisions) / Math.Max(1, creatures),
            new Motion(Middle(r => r.Population.Speed), Middle(r => r.Population.Drift), Middle(r => r.Population.Turning)));
    }

    /// <summary>For a batch, which observes only the second half and has one row.</summary>
    public static string Of(BatchResult result)
    {
        var p = result.Population;
        return Classify(result.Metrics.Stretch, result.Metrics.Meshes, p.Divisions / Math.Max(1.0, p.Creatures), new Motion(p.Speed, p.Drift, p.Turning));
    }
}
