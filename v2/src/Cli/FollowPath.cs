using System.Globalization;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>Where the camera of a video looks: at places given with --at, or at a creature.</summary>
public sealed class FollowPath
{
    public const string Flag = "follow";

    // wobbles faster than this many looks at the creature do not shake the camera
    private const double Calm = 6;

    private readonly (long Step, double[] Place)[] track;

    private FollowPath((long, double[])[] track) => this.track = track;

    /// <summary>Follows the creature that was seen longest, and of several the largest.</summary>
    /// <param name="folder">Of the run, with its tracks.csv.</param>
    /// <param name="world">Its sides in world units.</param>
    public static FollowPath Read(string folder, int[] world)
    {
        string file = Path.Combine(folder, "tracks.csv");
        if (!File.Exists(file)) throw new UsageException($"--{Flag} needs {file}; run the recipe without --track-every 0");
        string[] lines = File.ReadAllLines(file), header = lines[0].Split(',');
        int step = Array.IndexOf(header, "step"), id = Array.IndexOf(header, "id"), area = Array.IndexOf(header, "area");
        int[] axes = [.. new[] { "x", "y", "z" }.Take(world.Length).Select(a => Array.IndexOf(header, a))];
        double Value(string[] row, int column) => double.Parse(row[column], CultureInfo.InvariantCulture);
        var creature = lines[1..].Select(l => l.Split(',')).GroupBy(r => r[id]).MaxBy(g => (g.Count(), g.Average(r => Value(r, area))))
            ?? throw new UsageException($"--{Flag}: no creature was seen in this run");

        // positions lie inside the world; without the jumps at its edges they make one line
        var rows = creature.ToArray();
        var places = new double[rows.Length][];
        for (int i = 0; i < rows.Length; i++)
            places[i] = [.. axes.Select((column, a) =>
            {
                double at = Value(rows[i], column);
                return i == 0 ? at : at + world[a] * Math.Round((places[i - 1][a] - at) / world[a]);
            })];
        return new([.. rows.Select((r, i) => ((long)Value(r, step), Calmed(places, i)))]);
    }

    /// <summary>In world units; may lie outside of the world.</summary>
    public double[] At(long step)
    {
        int next = Array.FindIndex(track, t => t.Step >= step);
        if (next <= 0) return next == 0 ? track[0].Place : track[^1].Place;
        var (a, b) = (track[next - 1], track[next]);
        double share = (step - a.Step) / (double)(b.Step - a.Step);
        return [.. a.Place.Zip(b.Place, (p, q) => p + (q - p) * share)];
    }

    /// <summary>
    /// An average of the places around this moment. It reaches equally far to both sides, so that it does not lag behind at
    /// the ends.
    /// </summary>
    private static double[] Calmed(double[][] places, int at)
    {
        int reach = Math.Min((int)(3 * Calm), Math.Min(at, places.Length - 1 - at));
        var sum = new double[places[at].Length];
        double total = 0;
        for (int d = -reach; d <= reach; d++)
        {
            double weight = Math.Exp(-0.5 * d * d / (Calm * Calm));
            total += weight;
            for (int a = 0; a < sum.Length; a++) sum[a] += weight * places[at + d][a];
        }
        return [.. sum.Select(s => s / total)];
    }

    /// <summary>Reads X,Y or X,Y,Z, or several joined by colons.</summary>
    /// <returns>One path per axis, or null without the option.</returns>
    public static Keyframes[]? ReadPlaces(Arguments args, int axes, string option = "at", string? form = null)
    {
        if (args.Text(option) is not string text) return null;
        double[][] places = [.. text.Split(':').Select(p => p.Split(',').Select(VolumeOptions.Number).ToArray())];
        return places.All(p => p.Length == axes && !p.Any(double.IsNaN)) ? [.. Enumerable.Range(0, axes).Select(a => new Keyframes([.. places.Select(p => p[a])]))]
            : throw new UsageException($"--{option} must be {form ?? (axes == 2 ? "X,Y" : "X,Y,Z")}, or several joined by colons, got '{text}'");
    }
}
