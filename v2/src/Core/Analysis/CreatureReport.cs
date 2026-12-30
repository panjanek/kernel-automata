namespace KernelAutomata.Core.Analysis;

/// <summary>Writes the life stories found by a tracker as CSV files.</summary>
public static class CreatureReport
{
    /// <summary>One row per individual; short-lived fragments are left out.</summary>
    public static void WriteCreatures(string path, CreatureTracker tracker, double dt)
    {
        using var csv = new StreamWriter(path);
        csv.WriteLine("id,parent,born_by,born,ended_by,last_seen,merged_into,area,elongation,stretch,holes,speed,drift,turning");
        foreach (var c in tracker.Creatures.Where(c => c.Established))
        {
            double Median(Func<Sighting, double> value) => Metrics.Median(c.Sightings.Select(s => (value(s), 1.0)));
            var motion = c.MotionOf(dt, wholeLife: true);
            csv.WriteLine(string.Join(',', c.Id, c.Parent, c.BornBy.ToString().ToLowerInvariant(), c.Sightings[0].Step,
                c.EndedBy.ToString().ToLowerInvariant(), c.Last.Step, c.MergedInto,
                Csv.Row([Median(s => s.Area), Median(s => s.Elongation), Median(s => s.Stretch), Median(s => s.Holes),
                    motion.Speed, motion.Drift, motion.Turning])));
        }
    }

    /// <summary>One row per individual and sample. Positions lie inside the world.</summary>
    /// <param name="world">Two or three sides.</param>
    public static void WriteTracks(string path, CreatureTracker tracker, int[] world)
    {
        bool volume = world.Length == 3;
        using var csv = new StreamWriter(path);
        csv.WriteLine($"step,id,x,y,{(volume ? "z," : "")}area,elongation,stretch,holes{(volume ? ",tunnels" : "")}");
        var rows = tracker.Creatures.Where(c => c.Established).SelectMany(c => c.Sightings.Select(s => (c.Id, Seen: s)));
        foreach (var (id, s) in rows.OrderBy(r => r.Seen.Step).ThenBy(r => r.Id))
            csv.WriteLine(Csv.Row([s.Step, id, Wrap(s.X, world[0]), Wrap(s.Y, world[1]), .. volume ? new[] { Wrap(s.Z, world[2]) } : [],
                s.Area, s.Elongation, s.Stretch, s.Holes, .. volume ? new double[] { s.Meshes } : []]));
    }

    private static double Wrap(double v, double size) => v - size * Math.Floor(v / size);
}
