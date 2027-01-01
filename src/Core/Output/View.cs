namespace KernelAutomata.Core.Output;

/// <summary>
/// A rectangle of the world, in state pixels, drawn at a chosen size. It may reach across the edges of the world.
/// </summary>
public sealed record View(double Left, double Top, double Width, double Height, int OutputWidth, int OutputHeight)
{
    /// <summary>The whole world, no wider or higher than the limit.</summary>
    public static View Thumbnail(int width, int height, int limit)
    {
        double shrink = Math.Min(1, limit / (double)Math.Max(width, height));
        return new View(0, 0, width, height, Math.Max(1, (int)(width * shrink)), Math.Max(1, (int)(height * shrink)));
    }

    /// <summary>Returns the state [channel][y][x] seen through this view, at the output size.</summary>
    public float[] Apply(float[] state, int channels, int width, int height)
    {
        if (Left == 0 && Top == 0 && Width == width && Height == height && OutputWidth == width && OutputHeight == height)
            return state;
        var columns = Samples(Left, Width, OutputWidth, width);
        var rows = Samples(Top, Height, OutputHeight, height);
        var result = new float[channels * OutputWidth * OutputHeight];
        var needed = rows.SelectMany(r => r.Select(s => s.Index)).Distinct().ToArray();
        var narrow = new float[height * OutputWidth];
        for (int c = 0; c < channels; c++)
        {
            foreach (int y in needed)
                for (int x = 0; x < OutputWidth; x++)
                {
                    float sum = 0;
                    foreach (var (index, weight) in columns[x]) sum += weight * state[(c * height + y) * width + index];
                    narrow[y * OutputWidth + x] = sum;
                }
            for (int y = 0; y < OutputHeight; y++)
                foreach (var (index, weight) in rows[y])
                    for (int x = 0; x < OutputWidth; x++)
                        result[(c * OutputHeight + y) * OutputWidth + x] += weight * narrow[index * OutputWidth + x];
        }
        return result;
    }

    /// <summary>Which source pixels make up each output pixel: linear interpolation when enlarging, averaging when shrinking.</summary>
    private static (int Index, float Weight)[][] Samples(double start, double length, int count, int size)
    {
        double step = length / count, reach = Math.Max(1, step);
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            double center = start + (i + 0.5) * step - 0.5;
            var samples = new List<(int Index, double Weight)>();
            for (int s = (int)Math.Ceiling(center - reach); s <= center + reach; s++)
                if (1 - Math.Abs(s - center) / reach is > 1e-9 and var weight)
                    samples.Add((((s % size) + size) % size, weight));
            double total = samples.Sum(s => s.Weight);
            return samples.Select(s => (s.Index, (float)(s.Weight / total))).ToArray();
        })];
    }
}
