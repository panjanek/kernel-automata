using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Analysis;

/// <summary>
/// Follows individuals from sample to sample. Blobs that overlap are the same creature, which also works for long worms.
/// Events count only when they last: a speck that is shed and dissolves is no division, and two creatures that touch
/// and part again have not merged.
/// </summary>
public sealed class CreatureTracker(Grid grid, double scale, double dt)
{
    /// <summary>An event is confirmed after this many units of time.</summary>
    public const double ConfirmationTime = 10;

    private readonly double unit = grid.PixelsPerUnit(scale);
    private readonly List<Creature> creatures = [];
    private readonly List<(Creature Creature, Creature Host, long Step)> recentMergers = [];
    private List<Creature> alive = []; // in the order of the labels in the last map
    private int[]? labels;

    /// <summary>All creatures so far, including short-lived fragments.</summary>
    public IReadOnlyList<Creature> Creatures => creatures;

    public IEnumerable<Creature> Alive => alive;

    public int Divisions { get; private set; }

    public int Mergers { get; private set; }

    public int Deaths { get; private set; }

    /// <summary>Samples must come in order and close enough in time for creatures to overlap with themselves.</summary>
    public void Add(long step, BlobMap map)
    {
        var blobs = map.Blobs;
        var next = new Creature?[blobs.Count];
        var jumped = new bool[blobs.Count];
        if (labels == null)
            for (int b = 0; b < blobs.Count; b++) next[b] = Create(Birth.Start, null);
        else
            Match(step, map, next, jumped);

        for (int b = 0; b < blobs.Count; b++)
            next[b]!.Sightings.Add(Locate(step, blobs[b], next[b]!, jumped[b]));
        alive = [.. next.Select(c => c!)];
        labels = map.Labels;

        foreach (var c in alive.Where(c => !c.Established && Confirmed(c.Sightings[0].Step, step)))
        {
            c.Established = true;
            if (c.BornBy == Birth.Split) Divisions++;
        }
        Mergers += recentMergers.RemoveAll(m => Confirmed(m.Step, step));
    }

    private bool Confirmed(long since, long now) => (now - since) * dt >= ConfirmationTime - 1e-9;

    private void Match(long step, BlobMap map, Creature?[] next, bool[] jumped)
    {
        var overlap = new Dictionary<(int Old, int New), int>();
        for (int i = 0; i < labels!.Length;)
        {
            int before = labels[i], now = map.Labels[i], from = i;
            while (++i < labels.Length && labels[i] == before && map.Labels[i] == now) ;
            if (before == 0 || now == 0) continue;
            var pair = (before - 1, now - 1);
            overlap[pair] = overlap.GetValueOrDefault(pair) + i - from;
        }
        var successors = overlap.Keys.ToLookup(p => p.Old);
        foreach (var group in overlap.Keys.GroupBy(p => p.New))
            jumped[group.Key] = group.Count() > 1 || successors[group.First().Old].Count() > 1;

        int?[] mainNew = new int?[alive.Count], mainOld = new int?[next.Length];
        foreach (var ((o, n), _) in overlap.OrderByDescending(p => p.Value).ThenBy(p => p.Key))
        {
            mainNew[o] ??= n;
            mainOld[n] ??= o;
            // among the creatures that mainly became this blob, the one with the largest overlap goes on
            if (mainNew[o] == n) next[n] ??= alive[o];
        }

        MatchFastMovers(map, next, mainNew, mainOld);

        // old creatures without a successor of their own: dead or absorbed
        var continued = next.ToHashSet();
        for (int o = 0; o < alive.Count; o++)
        {
            var creature = alive[o];
            if (continued.Contains(creature)) continue;
            var host = mainNew[o] is int n ? next[n] : null;
            creature.EndedBy = host == null ? End.Died : End.Merged;
            creature.MergedInto = host?.Id;
            for (int i = 0; host != null && i < recentMergers.Count; i++)
                if (recentMergers[i].Host == creature)
                    recentMergers[i] = recentMergers[i] with { Host = host };
            if (!creature.Established) continue;
            if (host == null) Deaths++;
            else recentMergers.Add((creature, host, step));
        }

        // new blobs without a predecessor of their own: split off, parted again, or appeared
        for (int n = 0; n < next.Length; n++)
        {
            if (next[n] != null) continue;
            var parent = mainOld[n] is int o ? alive[o] : null;
            double area = map.Blobs[n].Area / unit;
            int parted = parent == null ? -1 : recentMergers
                .Select((m, i) => (m, i)).Where(x => x.m.Host == parent && x.m.Step < step && Similar(area, x.m.Creature.Last.Area))
                .OrderBy(x => Math.Abs(x.m.Creature.Last.Area - area)).Select(x => x.i).FirstOrDefault(-1);
            if (parted >= 0)
            {
                next[n] = recentMergers[parted].Creature;
                next[n]!.EndedBy = End.Alive;
                next[n]!.MergedInto = null;
                recentMergers.RemoveAt(parted);
            }
            else
                next[n] = Create(parent == null ? Birth.Appeared : Birth.Split, parent?.Id);
        }
    }

    /// <summary>Small fast creatures may leave their old place completely; look where they should be by now.</summary>
    private void MatchFastMovers(BlobMap map, Creature?[] next, int?[] mainNew, int?[] mainOld)
    {
        for (int o = 0; o < alive.Count; o++)
        {
            if (mainNew[o] != null) continue;
            var c = alive[o];
            var before = c.Sightings.Count > 1 ? c.Sightings[^2] : c.Last;
            double x = 2 * c.Last.X - before.X, y = 2 * c.Last.Y - before.Y, z = 2 * c.Last.Z - before.Z;
            double reach = 1.5 * (grid.IsFlat ? Math.Sqrt(c.Last.Area) : Math.Cbrt(c.Last.Area));
            int best = -1;
            for (int n = 0; n < next.Length; n++)
            {
                if (next[n] != null || mainOld[n] != null) continue;
                var blob = map.Blobs[n];
                double dx = Nearest(blob.X / scale - x, grid.Width / scale), dy = Nearest(blob.Y / scale - y, grid.Height / scale);
                double dz = Nearest(blob.Z / scale - z, grid.Depth / scale), distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (!Similar(blob.Area / unit, c.Last.Area) || distance >= reach) continue;
                (best, reach) = (n, distance);
            }
            if (best >= 0) next[best] = c;
        }
    }

    /// <summary>Otherwise it is a speck that broke off, not the same creature.</summary>
    private static bool Similar(double area, double other) => area > other / 2 && area < other * 2;

    private Creature Create(Birth birth, int? parent)
    {
        var creature = new Creature(creatures.Count + 1, birth, parent);
        creatures.Add(creature);
        return creature;
    }

    private Sighting Locate(long step, Blob blob, Creature creature, bool jumped)
    {
        double x = blob.X / scale, y = blob.Y / scale, z = blob.Z / scale;
        if (creature.Sightings.Count > 0)
        {
            x = creature.Last.X + Nearest(x - creature.Last.X, grid.Width / scale);
            y = creature.Last.Y + Nearest(y - creature.Last.Y, grid.Height / scale);
            z = creature.Last.Z + Nearest(z - creature.Last.Z, grid.Depth / scale);
        }
        return new Sighting(step, x, y, blob.Area / unit, blob.Elongation, blob.Stretch, blob.Holes, blob.Spans, jumped) { Z = z, Meshes = blob.Meshes };
    }

    /// <summary>The shortest way in a world of this size that wraps around.</summary>
    private static double Nearest(double distance, double size) => distance - size * Math.Round(distance / size);
}
