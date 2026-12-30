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
        if (model.Recipe.Species is not { } species) return Take(state, channels, model.Grid, model.Scale, map, index);
        // the species of every cell travels along as if it were one more channel
        var kinds = model.SpeciesOf(state);
        if (Take([.. state[..(channels * kinds.Length)], .. kinds.Select(k => (float)k)], channels + 1, model.Grid, model.Scale, map, index) is not { } cut) return null;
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
    /// reaches around the world or is larger than half of it (three quarters in a volume, where space is scarce), because
    /// it could not be alone there.
    /// </summary>
    /// <param name="index">Index of the blob in the map.</param>
    public static Patch? Take(float[] state, int channels, Grid grid, double scale, BlobMap map, int index)
    {
        var (width, height, depth) = grid;
        var blob = map.Blobs[index];
        if (blob.Spans) return null;
        int margin = (int)Math.Ceiling(Margin * scale);

        // the distance to the creature, in steps from pixel to pixel; other creatures are obstacles
        int centerX = (int)blob.X, centerY = (int)blob.Y, centerZ = (int)blob.Z;
        var steps = new Dictionary<(int X, int Y, int Z), int>();
        var queue = new Queue<(int X, int Y, int Z)>();
        for (int dz = -(depth / 2); dz < depth - depth / 2; dz++)
            for (int dy = -height / 2; dy < height / 2; dy++)
                for (int dx = -width / 2; dx < width / 2; dx++)
                    if (Label(dx, dy, dz) == index + 1)
                    {
                        steps[(dx, dy, dz)] = 0;
                        queue.Enqueue((dx, dy, dz));
                    }
        while (queue.TryDequeue(out var p))
        {
            int next = steps[p] + 1;
            if (next > margin) continue;
            Visit((p.X + 1, p.Y, p.Z));
            Visit((p.X - 1, p.Y, p.Z));
            Visit((p.X, p.Y + 1, p.Z));
            Visit((p.X, p.Y - 1, p.Z));
            if (grid.IsFlat) continue;
            Visit((p.X, p.Y, p.Z + 1));
            Visit((p.X, p.Y, p.Z - 1));

            void Visit((int X, int Y, int Z) n)
            {
                if (Label(n.X, n.Y, n.Z) == 0 && steps.TryAdd(n, next)) queue.Enqueue(n);
            }
        }

        int left = steps.Keys.Min(p => p.X), right = steps.Keys.Max(p => p.X), top = steps.Keys.Min(p => p.Y), bottom = steps.Keys.Max(p => p.Y);
        int front = steps.Keys.Min(p => p.Z), back = steps.Keys.Max(p => p.Z);
        // even sizes put the centre between pixels, where a world of even size has its middle
        int w = (right - left + 2) / 2 * 2, h = (bottom - top + 2) / 2 * 2, d = grid.IsFlat ? 1 : (back - front + 2) / 2 * 2;
        if (grid.IsFlat ? w > width / 2 || h > height / 2 : w > width * 3 / 4 || h > height * 3 / 4 || d > depth * 3 / 4) return null;
        var values = new float[channels * w * h * d];
        foreach (var (x, y, z) in steps.Keys)
            for (int c = 0; c < channels; c++)
                values[((c * d + z - front) * h + y - top) * w + x - left] = state[c * grid.Cells + At(x, y, z)];
        return new Patch(channels, w, h, scale, values) { Depth = d };

        int At(int dx, int dy, int dz) => ((centerZ + dz + depth) % depth * height + (centerY + dy + height) % height) * width + (centerX + dx + width) % width;
        int Label(int dx, int dy, int dz) => map.Labels[At(dx, dy, dz)];
    }
}
