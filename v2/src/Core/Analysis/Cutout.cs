using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Analysis;

/// <summary>Cuts a single creature out of a world.</summary>
public static class Cutout
{
    /// <summary>How far the faint surroundings of a creature are taken along. World units.</summary>
    public const double Margin = 8;

    /// <summary>Species with a smaller share of the matter count as dirt.</summary>
    private const double Trace = 0.01;

    /// <summary>Cuts a creature out of a state as it comes from the engine, with the species it consists of.</summary>
    public static Patch? Take(SimulationModel model, float[] state, BlobMap map, int index)
    {
        int channels = model.Structure.Channels;
        if (model.Recipe.Species is not { } species) return Take(state, channels, model.Width, model.Height, model.Scale, map, index);
        // the species of every cell travels along as if it were one more channel
        var kinds = model.SpeciesOf(state);
        if (Take([.. state[..(channels * kinds.Length)], .. kinds.Select(k => (float)k)], channels + 1, model.Width, model.Height, model.Scale, map, index) is not { } cut) return null;
        int cells = cut.Width * cut.Height;
        var mass = new double[species.Count];
        int KindOf(int i) => (int)cut.Values[channels * cells + i];
        for (int i = 0; i < cells; i++)
            for (int c = 0; c < channels; c++) mass[KindOf(i)] += cut.Values[c * cells + i];
        int[] present = [.. Enumerable.Range(0, mass.Length).Where(s => mass[s] >= Trace * mass.Sum()).OrderByDescending(s => mass[s])];
        return new Patch(channels, cut.Width, cut.Height, cut.Scale, cut.Values[..(channels * cells)])
        {
            Species = [.. present.Select(species.Keys.ElementAt)],
            Kinds = present.Length < 2 ? null : [.. Enumerable.Range(0, cells).Select(i => (byte)Math.Max(0, Array.IndexOf(present, KindOf(i))))],
        };
    }

    /// <summary>
    /// All channels of the blob and its surroundings, but nothing that belongs to other blobs. Null when the creature
    /// reaches around the world or is larger than half of it, because it could not be alone there.
    /// </summary>
    /// <param name="index">Index of the blob in the map.</param>
    public static Patch? Take(float[] state, int channels, int width, int height, double scale, BlobMap map, int index)
    {
        var blob = map.Blobs[index];
        if (blob.Spans) return null;
        int margin = (int)Math.Ceiling(Margin * scale);

        // the distance to the creature, in steps from pixel to pixel; other creatures are obstacles
        int centerX = (int)blob.X, centerY = (int)blob.Y;
        var steps = new Dictionary<(int X, int Y), int>();
        var queue = new Queue<(int X, int Y)>();
        for (int dy = -height / 2; dy < height / 2; dy++)
            for (int dx = -width / 2; dx < width / 2; dx++)
                if (Label(dx, dy) == index + 1)
                {
                    steps[(dx, dy)] = 0;
                    queue.Enqueue((dx, dy));
                }
        while (queue.TryDequeue(out var p))
        {
            int next = steps[p] + 1;
            if (next > margin) continue;
            foreach (var n in new[] { (p.X + 1, p.Y), (p.X - 1, p.Y), (p.X, p.Y + 1), (p.X, p.Y - 1) })
                if (Label(n.Item1, n.Item2) is 0 && steps.TryAdd(n, next))
                    queue.Enqueue(n);
        }

        int left = steps.Keys.Min(p => p.X), right = steps.Keys.Max(p => p.X), top = steps.Keys.Min(p => p.Y), bottom = steps.Keys.Max(p => p.Y);
        // even sizes put the centre between pixels, where a world of even size has its middle
        int w = (right - left + 2) / 2 * 2, h = (bottom - top + 2) / 2 * 2;
        if (w > width / 2 || h > height / 2) return null;
        var values = new float[channels * w * h];
        foreach (var (x, y) in steps.Keys)
            for (int c = 0; c < channels; c++)
                values[(c * h + y - top) * w + x - left] = state[c * width * height + At(x, y)];
        return new Patch(channels, w, h, scale, values);

        int At(int dx, int dy) => (centerY + dy + height) % height * width + (centerX + dx + width) % width;
        int Label(int dx, int dy) => map.Labels[At(dx, dy)];
    }
}
