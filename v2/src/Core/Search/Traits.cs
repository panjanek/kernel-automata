using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Search;

/// <summary>
/// What a creature looks like and does. Nothing here changes when a recipe is merely enlarged, so a bigger copy of a
/// known creature is not a new one.
/// </summary>
/// <param name="Speed">Body lengths (the root of the area, in a volume the cube root of the volume) per unit of time.</param>
/// <param name="Straightness">Distance covered / length of the path, over 20 units of time.</param>
/// <param name="Turning">Degrees per unit of time without the direction, because the mirror image is not a new creature.</param>
/// <param name="Stretch">See <see cref="Blob"/>.</param>
/// <param name="Size">Body length / typical distance at which the kernels look.</param>
/// <param name="Activity">Share of the mass that changes per unit of time.</param>
/// <param name="Mix">Share of the mass in each channel.</param>
/// <param name="Doublings">How often the number of creatures doubles per 100 units of time.</param>
public sealed record Traits(
    double Speed, double Straightness, double Turning, double Stretch, double Holes, double Size, double Activity, double[] Mix, double Doublings)
{
    private const double Moving = 0.02;

    /// <summary>The traits of a world that started with a single creature.</summary>
    /// <param name="skip">Units of time before the creature counts as settled.</param>
    public static Traits Of(BatchResult result, double skip)
    {
        var recipe = result.Model.Recipe;
        double dt = recipe.World.Dt;
        var colony = Colony.Of(result);
        bool early = colony.Until < 2 * skip; // offspring came so fast that nothing can be skipped
        var creatures = result.Tracker.Creatures.Where(c => c.Established && c.Sightings[0].Step * dt <= colony.Until).ToArray();
        var moments = creatures.SelectMany(c => c.Sightings).Where(s => s.Step * dt <= colony.Until && (early || s.Step * dt >= skip)).ToArray();
        var motions = creatures.SelectMany(c => c.Motions(dt, early ? 0 : c.Sightings.TakeWhile(s => s.Step * dt < skip).Count())).ToArray();
        double size = Median(moments.Select(s => s.Area)), length = recipe.World.IsVolume ? Math.Cbrt(size) : Math.Sqrt(size);
        double speed = Median(motions.Select(m => m.Speed)), mass = result.Metrics.ChannelMass.Sum();
        return new Traits(
            speed / length,
            speed > 0 ? Median(motions.Where(m => m.Speed > 0).Select(m => m.Drift / m.Speed)) : 0,
            Math.Abs(Median(motions.Select(m => m.Turning))),
            Median(moments.Select(s => s.Stretch)),
            Median(moments.Select(s => (double)s.Holes)),
            length / Reach(recipe),
            result.Metrics.Activity,
            [.. result.Metrics.ChannelMass.Select(m => m / mass)],
            100 * Math.Log2(Math.Max(1, colony.Members.Count)) / Math.Max(1, colony.Until));
    }

    /// <summary>The middle of several measurements of one creature.</summary>
    public static Traits Middle(IReadOnlyList<Traits> all) => new(
        Median(all.Select(t => t.Speed)), Median(all.Select(t => t.Straightness)), Median(all.Select(t => t.Turning)),
        Median(all.Select(t => t.Stretch)), Median(all.Select(t => t.Holes)), Median(all.Select(t => t.Size)),
        Median(all.Select(t => t.Activity)), [.. all[0].Mix.Select((_, c) => Median(all.Select(t => t.Mix[c])))],
        Median(all.Select(t => t.Doublings)));

    /// <summary>One word for what it does.</summary>
    public string Kind =>
        Doublings > 0.2 ? "divider"
        : Stretch > 2 ? "worm"
        : Speed < Moving ? "pulser"
        : Turning > 5 ? "spinner"
        : Straightness > 0.5 ? "glider" : "wobbler";

    /// <summary>1 or more means that a person would call them different creatures.</summary>
    public double DistanceTo(Traits other)
    {
        double sum = 0;
        void Add(double difference, double clear) => sum += difference * difference / (clear * clear);
        Add(Math.Log2((Speed + Moving) / (other.Speed + Moving)), 1); // twice as fast
        Add(Straightness - other.Straightness, 0.5);
        Add(Math.Log2((Turning + 10) / (other.Turning + 10)), 1);
        Add(Math.Log2(Stretch / other.Stretch), 0.6);
        Add(Math.Min(Holes, 4) - Math.Min(other.Holes, 4), 1.5);
        Add(Math.Log2(Size / other.Size), 0.7);
        Add(Math.Log2((Activity + 0.1) / (other.Activity + 0.1)), 1.5);
        Add(Math.Min(Doublings, 1) - Math.Min(other.Doublings, 1), 0.7);
        // the order of the channels means nothing, and a missing channel is an empty one
        var (mine, theirs) = (Mix.OrderDescending().ToArray(), other.Mix.OrderDescending().ToArray());
        for (int c = 0; c < Math.Max(mine.Length, theirs.Length); c++)
            Add(mine.ElementAtOrDefault(c) - theirs.ElementAtOrDefault(c), 0.35);
        return Math.Sqrt(sum);
    }

    /// <summary>Average distance at which the kernels look, weighted by how much each ring counts.</summary>
    private static double Reach(Recipe recipe)
    {
        double sum = 0, weights = 0;
        foreach (var term in recipe.Potentials.Values.SelectMany(p => p))
        {
            var kernel = recipe.Kernels[term.Kernel];
            foreach (var (radius, weight) in kernel.Rings?.Select(r => (r.R, r.Weight)) ?? [(kernel.Cutoff!.Value / 2, 1.0)])
            {
                sum += Math.Abs(term.Weight * weight) * radius;
                weights += Math.Abs(term.Weight * weight);
            }
        }
        return weights > 0 ? Math.Max(1, sum / weights) : 1;
    }

    private static double Median(IEnumerable<double> values) => Metrics.Median(values.Select(v => (v, 1.0)));
}
