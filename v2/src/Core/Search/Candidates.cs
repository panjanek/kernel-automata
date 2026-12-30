using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Search;

/// <summary>Picks creatures of a world that are worth a survival test.</summary>
public static class Candidates
{
    private const double Different = 0.5;

    /// <summary>The most ordinary creature first, then others that differ clearly in size or composition.</summary>
    public static List<Patch> Pick(SimulationModel model, float[] state, IReadOnlyList<int>? watched, int maximum)
    {
        int channels = model.Structure.Channels, cells = model.Width * model.Height;
        var map = BlobFinder.Find(Metrics.Matter(state, channels, cells, watched), 0, model.Width, model.Height, model.Scale);
        var features = map.Blobs.Select(_ => new double[channels + 1]).ToArray();
        for (int i = 0; i < cells; i++)
            if (map.Labels[i] is var label and > 0)
                for (int c = 0; c < channels; c++)
                    features[label - 1][c] += state[c * cells + i];
        for (int b = 0; b < features.Length; b++)
        {
            double mass = features[b].Sum();
            for (int c = 0; c < channels; c++) features[b][c] /= mass;
            features[b][channels] = Math.Log2(map.Blobs[b].Area);
        }

        var picked = new List<Patch>();
        var left = Enumerable.Range(0, features.Length).ToList();
        var known = new List<double[]>();
        double[] middle = [.. Enumerable.Range(0, channels + 1).Select(f => Metrics.Median(features.Select((v, b) => (v[f], (double)map.Blobs[b].Area))))];
        while (left.Count > 0 && picked.Count < maximum)
        {
            int best = known.Count == 0 ? left.MinBy(b => Distance(features[b], middle)) : left.MaxBy(b => known.Min(k => Distance(features[b], k)));
            if (known.Count > 0 && known.Min(k => Distance(features[best], k)) < Different) break;
            left.Remove(best);
            if (Cutout.Take(state, channels, model.Width, model.Height, model.Scale, map, best) is not { } patch) continue;
            picked.Add(patch);
            known.Add(features[best]);
        }
        return picked;
    }

    /// <summary>The creature nearest to a place in world units.</summary>
    public static Patch? At(SimulationModel model, float[] state, IReadOnlyList<int>? watched, double x, double y)
    {
        int channels = model.Structure.Channels;
        var map = BlobFinder.Find(Metrics.Matter(state, channels, model.Width * model.Height, watched), 0, model.Width, model.Height, model.Scale);
        if (map.Blobs.Count == 0) return null;
        int nearest = Enumerable.Range(0, map.Blobs.Count).MinBy(i =>
        {
            double dx = Math.IEEERemainder(map.Blobs[i].X - x * model.Scale, model.Width), dy = Math.IEEERemainder(map.Blobs[i].Y - y * model.Scale, model.Height);
            return dx * dx + dy * dy;
        });
        return Cutout.Take(state, channels, model.Width, model.Height, model.Scale, map, nearest);
    }

    private static double Distance(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (x, y) => (x - y) * (x - y)).Sum());
}
