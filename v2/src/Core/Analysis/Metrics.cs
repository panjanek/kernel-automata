using System.IO.Compression;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Analysis;

/// <summary>What the world looks like at one moment. Lengths and areas are in world units.</summary>
/// <param name="Mass">Average total value per cell, all channels.</param>
/// <param name="Activity">Share of the mass that changes per unit of time; NaN when unknown (step 0).</param>
/// <param name="Occupied">Share of the world covered by matter.</param>
/// <param name="Largest">Share of the world covered by the largest blob.</param>
/// <param name="Complexity">Compressed bytes per cell; low for empty, uniform and regular states.</param>
public sealed record Metrics(
    long Step, double Mass, double[] ChannelMass, double Activity, double Occupied, int Blobs,
    double Area, double Elongation, double Stretch, double Holes, double Meshes, double Largest, double Complexity)
{
    public bool IsValid => double.IsFinite(Mass);

    /// <summary>0: matter moves smoothly. 1: every step takes back what the one before did, because the time step is too long.</summary>
    public double Flicker { get; init; }

    /// <summary>Measures a state as it comes from the engine; every species counts as a channel.</summary>
    /// <param name="watched">Channels of the recipe that make up the creatures. Default: all.</param>
    /// <param name="earlier">State two steps earlier. Only needed where <see cref="CanFlicker"/>.</param>
    public static Metrics Measure(long step, SimulationModel model, float[] state, float[]? previous, IReadOnlyList<int>? watched = null, float[]? earlier = null)
    {
        var shown = model.Shown;
        double flicker = 0;
        if (previous != null && earlier != null)
        {
            double steps = 0, both = 0;
            for (int i = 0; i < model.Structure.Channels * model.Grid.Cells; i++)
            {
                steps += Math.Abs(state[i] - previous[i]) + Math.Abs(previous[i] - earlier[i]);
                both += Math.Abs(state[i] - earlier[i]);
            }
            flicker = steps > 0 ? 1 - both / steps : 0;
        }
        return Measure(step, model.Show(state), previous == null ? null : model.Show(previous), shown.Length, model.Grid, model.Scale,
            model.Recipe.World.Dt, watched == null ? null : [.. Enumerable.Range(0, shown.Length).Where(s => watched.Contains(shown[s].Channel))]) with { Flicker = flicker };
    }

    /// <summary>Dense matter that flows reacts so strongly to being crowded that it can overshoot in every step.</summary>
    public static bool CanFlicker(SimulationModel model) => model.Structure.Flow != null;

    /// <param name="previous">State one step earlier, if known.</param>
    /// <param name="watched">Channels that make up the creatures. Default: all.</param>
    public static Metrics Measure(long step, float[] state, float[]? previous, int channels, Grid grid, double scale, double dt,
        IReadOnlyList<int>? watched = null)
    {
        int cells = grid.Cells;
        var channelMass = new double[channels];
        double change = 0;
        for (int c = 0; c < channels; c++)
            for (int i = 0; i < cells; i++)
            {
                float v = state[c * cells + i];
                channelMass[c] += v;
                if (previous != null) change += Math.Abs(v - previous[c * cells + i]);
            }

        double sum = channelMass.Sum();
        for (int c = 0; c < channels; c++) channelMass[c] /= cells;
        if (!double.IsFinite(sum))
            return new Metrics(step, double.NaN, channelMass, double.NaN, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        var matter = Matter(state, channels, cells, watched);
        var blobs = BlobFinder.Find(matter, 0, grid, scale).Blobs;
        var shape = Shape.Typical(blobs, grid.PixelsPerUnit(scale));
        return new Metrics(
            step, sum / cells, channelMass,
            previous == null ? double.NaN : sum > 0 ? change / dt / sum : 0,
            matter.Count(m => m > BlobFinder.Threshold) / (double)cells,
            blobs.Count,
            shape.Area, shape.Elongation, shape.Stretch, shape.Holes, shape.Meshes,
            blobs.Count == 0 ? 0 : blobs.Max(b => b.Area) / (double)cells,
            CompressedSize(state, channels, grid, scale));
    }

    /// <summary>Sum of the watched channels, 0 to 1 as 0 to 255; what creatures are made of.</summary>
    public static byte[] Matter(float[] state, int channels, int cells, IReadOnlyList<int>? watched = null)
    {
        var total = new float[cells];
        for (int c = 0; c < channels; c++)
            if (watched?.Contains(c) != false)
                for (int i = 0; i < cells; i++) total[i] += state[c * cells + i];
        return Array.ConvertAll(total, v => (byte)(Math.Min(v, 1) * 255 + 0.5f));
    }

    public static string CsvHeader(IEnumerable<string> channels) =>
        string.Join(',', ["step", "mass", .. channels.Select(c => "mass_" + c),
            "activity", "occupied", "blobs", "area", "elongation", "stretch", "holes", "meshes", "largest", "complexity"]);

    public string ToCsv() => Csv.Row([Step, Mass, .. ChannelMass, Activity, Occupied, Blobs, Area, Elongation, Stretch, Holes, Meshes, Largest, Complexity]);

    /// <summary>The value in the middle when every item counts as much as its weight, so that specks hardly matter.</summary>
    public static double Median(IEnumerable<(double Value, double Weight)> items)
    {
        var sorted = items.OrderBy(i => i.Value).ToArray();
        double half = sorted.Sum(i => i.Weight) / 2;
        foreach (var (value, weight) in sorted)
            if ((half -= weight) <= 0) return value;
        return 0;
    }

    /// <summary>Compresses one sample per world unit with 16 levels, so the value does not depend on the scale.</summary>
    private static double CompressedSize(float[] state, int channels, Grid grid, double scale)
    {
        int stride = Math.Max(1, (int)Math.Round(scale));
        int w = grid.Width / stride, h = grid.Height / stride, d = grid.IsFlat ? 1 : grid.Depth / stride;
        var bytes = new byte[channels * w * h * d];
        for (int c = 0; c < channels; c++)
            for (int z = 0; z < d; z++)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        bytes[((c * d + z) * h + y) * w + x] = (byte)(Math.Min(state[((c * grid.Depth + z * stride) * grid.Height + y * stride) * grid.Width + x * stride], 1) * 15 + 0.5f);
        using var counter = new MemoryStream();
        using (var deflate = new DeflateStream(counter, CompressionLevel.Optimal, true))
            deflate.Write(bytes);
        return counter.Length / (double)(w * h * d);
    }
}

/// <summary>The shape of a typical creature: medians in which large creatures count more.</summary>
public readonly record struct Shape(double Area, double Elongation, double Stretch, double Holes, double Meshes)
{
    /// <param name="unit">Pixels per square or cubic world unit.</param>
    public static Shape Typical(IReadOnlyList<Blob> blobs, double unit)
    {
        double Middle(Func<Blob, double> value) => Metrics.Median(blobs.Select(b => (value(b), (double)b.Area)));
        return new Shape(Middle(b => b.Area / unit), Middle(b => b.Elongation), Middle(b => b.Stretch), Middle(b => b.Holes), Middle(b => b.Meshes));
    }

    /// <summary>The shape in the middle of many moments; every moment counts the same.</summary>
    public static Shape OverTime(IReadOnlyList<Shape> moments)
    {
        double Middle(Func<Shape, double> value) => Metrics.Median(moments.Select(s => (value(s), 1.0)));
        return new Shape(Middle(s => s.Area), Middle(s => s.Elongation), Middle(s => s.Stretch), Middle(s => s.Holes), Middle(s => s.Meshes));
    }
}

public static class Outcome
{
    public const string Flickers = "flickering";

    private const double Flickering = 0.5;

    /// <summary>A rough label for the state a run ended in.</summary>
    public static string Classify(Metrics last)
    {
        if (!last.IsValid) return "invalid";
        if (last.Mass < 1e-4 || last.Blobs == 0) return "dead";
        if (double.IsNaN(last.Activity)) return "unknown";
        if (last.Activity < 0.02) return "frozen";
        if (last.Flicker > Flickering) return Flickers;
        return last.Occupied > 0.6 ? "filled" : "active";
    }
}
