using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Model;

/// <summary>Kernel values on the pixel grid, as a square of (2 * Radius + 1) pixels centred on the kernel.</summary>
public sealed record SampledKernel(int Radius, double[][] Components)
{
    public int Side => 2 * Radius + 1;
}

public static class KernelSampler
{
    /// <summary>
    /// Samples a kernel at the given number of pixels per unit. The value at offset (dx, dy) is the weight of the
    /// matter at (x - dx, y - dy) for the pixel at (x, y).
    /// </summary>
    public static SampledKernel Sample(KernelSpec kernel, double scale)
    {
        double reach = kernel.Rings?.Max(r => r.EffectiveCutoff) ?? kernel.Cutoff!.Value;
        int radius = (int)Math.Ceiling(reach * scale);
        int side = 2 * radius + 1;
        var radial = kernel.Rings != null ? SampleRings(kernel.Rings, scale, radius) : SampleProfile(kernel, scale, radius);

        if (kernel.Angular > 0)
        {
            double[] x = new double[side * side], y = new double[side * side];
            ForEachPixel(radius, (i, dx, dy) =>
            {
                if (dx == 0 && dy == 0) return;
                double angle = kernel.Angular * TowardsMatter(dx, dy);
                x[i] = radial[i] * Math.Cos(angle);
                y[i] = radial[i] * Math.Sin(angle);
            });
            return new SampledKernel(radius, [x, y]);
        }

        if (kernel.Skew is { Amount: > 0 } skew)
            ForEachPixel(radius, (i, dx, dy) =>
            {
                if (dx == 0 && dy == 0) return;
                radial[i] *= 1 + skew.Amount * Math.Cos(TowardsMatter(dx, dy) - skew.Angle * Math.PI / 180);
            });
        return new SampledKernel(radius, [radial]);
    }

    private static double TowardsMatter(int dx, int dy) => Math.Atan2(-dy, -dx);

    private static double[] SampleRings(RingSpec[] rings, double scale, int radius)
    {
        int side = 2 * radius + 1;
        var total = new double[side * side];
        var values = new double[side * side];
        foreach (var ring in rings)
        {
            Array.Clear(values);
            double cutoff = ring.EffectiveCutoff, sum = 0;
            ForEachPixel(radius, (i, dx, dy) =>
            {
                double r = Math.Sqrt(dx * dx + dy * dy) / scale;
                if (r > cutoff) return;
                double z = (r - ring.R) / ring.Width;
                values[i] = Math.Exp(-0.5 * z * z * (z < 0 ? ring.InnerSlope : ring.OuterSlope));
                sum += values[i];
            });
            if (sum <= 0) continue;
            for (int i = 0; i < total.Length; i++)
                total[i] += values[i] / sum * ring.Weight;
        }
        return total;
    }

    /// <summary>A profile is scaled so that its absolute values sum to 1.</summary>
    private static double[] SampleProfile(KernelSpec kernel, double scale, int radius)
    {
        int side = 2 * radius + 1;
        var profile = Expression.Parse(kernel.Profile!, [RecipeValidator.KernelRadius]);
        var values = new double[side * side];
        double sum = 0;
        ForEachPixel(radius, (i, dx, dy) =>
        {
            double r = Math.Sqrt(dx * dx + dy * dy) / scale;
            if (r > kernel.Cutoff!.Value) return;
            values[i] = profile.Evaluate(_ => r).X;
            sum += Math.Abs(values[i]);
        });
        if (sum <= 0 || !double.IsFinite(sum))
            throw new RecipeException("kernels", $"profile '{kernel.Profile}' is zero or not finite within its cutoff");
        for (int i = 0; i < values.Length; i++)
            values[i] /= sum;
        return values;
    }

    private static void ForEachPixel(int radius, Action<int, int, int> action)
    {
        int i = 0;
        for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
                action(i++, dx, dy);
    }
}
