using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Model;

/// <summary>
/// Kernel values on the pixel grid, as a square of (2 * Radius + 1) pixels centred on the kernel, or a cube in a volume.
/// Values as [z][y][x].
/// </summary>
public sealed record SampledKernel(int Radius, double[][] Components, bool Volume = false)
{
    public int Side => 2 * Radius + 1;

    /// <summary>How many pixels it reaches to the front and back.</summary>
    public int DepthRadius => Volume ? Radius : 0;

    public int IndexOf(int dx, int dy, int dz = 0) => ((dz + DepthRadius) * Side + dy + Radius) * Side + dx + Radius;
}

public static class KernelSampler
{
    /// <summary>
    /// Samples a kernel at the given number of pixels per unit. The value at offset (dx, dy) is the weight of the
    /// matter at (x - dx, y - dy) for the pixel at (x, y). In a volume rings become spherical shells.
    /// </summary>
    public static SampledKernel Sample(KernelSpec kernel, double scale, bool volume = false)
    {
        double reach = RecipeValidator.ReachOf(kernel);
        int radius = (int)Math.Ceiling(reach * scale);
        int side = 2 * radius + 1;
        var radial = kernel.Rings != null ? SampleRings(kernel.Rings, scale, radius, volume) : SampleProfile(kernel, scale, radius, volume);
        if (volume) return new SampledKernel(radius, Directed(kernel, radial, radius), true);

        if (kernel.Angular > 0)
        {
            double[] x = new double[side * side], y = new double[side * side];
            ForEachPixel(radius, false, (i, dx, dy, _) =>
            {
                if (dx == 0 && dy == 0) return;
                double angle = kernel.Angular * TowardsMatter(dx, dy);
                x[i] = radial[i] * Math.Cos(angle);
                y[i] = radial[i] * Math.Sin(angle);
            });
            return new SampledKernel(radius, [x, y]);
        }

        if (kernel.Skew is { Amount: > 0 } skew)
            ForEachPixel(radius, false, (i, dx, dy, _) =>
            {
                if (dx == 0 && dy == 0) return;
                radial[i] *= 1 + skew.Amount * Math.Cos(TowardsMatter(dx, dy) - skew.Angle * Math.PI / 180);
            });
        return new SampledKernel(radius, [radial]);
    }

    private static double TowardsMatter(int dx, int dy) => Math.Atan2(-dy, -dx);

    /// <summary>In a volume a direction-dependent kernel has one component per axis and points towards matter.</summary>
    private static double[][] Directed(KernelSpec kernel, double[] radial, int radius)
    {
        if (kernel.Angular == 0 && kernel.Skew is not { Amount: > 0 }) return [radial];
        var parts = new double[kernel.Angular == 0 ? 1 : 3][];
        for (int p = 0; p < parts.Length; p++) parts[p] = new double[radial.Length];
        var (sin, cos) = Math.SinCos((kernel.Skew?.Angle ?? 0) * Math.PI / 180);
        ForEachPixel(radius, true, (i, dx, dy, dz) =>
        {
            double r = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (kernel.Angular == 0)
                parts[0][i] = r == 0 ? radial[i] : radial[i] * (1 - kernel.Skew!.Amount * (dx * cos + dy * sin) / r);
            else if (r > 0)
                (parts[0][i], parts[1][i], parts[2][i]) = (-radial[i] * dx / r, -radial[i] * dy / r, -radial[i] * dz / r);
        });
        return parts;
    }

    private static double[] SampleRings(RingSpec[] rings, double scale, int radius, bool volume)
    {
        int side = 2 * radius + 1;
        var total = new double[side * side * (volume ? side : 1)];
        var values = new double[total.Length];
        foreach (var ring in rings)
        {
            Array.Clear(values);
            double cutoff = ring.EffectiveCutoff, sum = 0;
            ForEachPixel(radius, volume, (i, dx, dy, dz) =>
            {
                double r = Math.Sqrt(dx * dx + dy * dy + dz * dz) / scale;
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
    private static double[] SampleProfile(KernelSpec kernel, double scale, int radius, bool volume)
    {
        int side = 2 * radius + 1;
        var profile = Expression.Parse(kernel.Profile!, [RecipeValidator.KernelRadius]);
        var values = new double[side * side * (volume ? side : 1)];
        double sum = 0;
        ForEachPixel(radius, volume, (i, dx, dy, dz) =>
        {
            double r = Math.Sqrt(dx * dx + dy * dy + dz * dz) / scale;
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

    private static void ForEachPixel(int radius, bool volume, Action<int, int, int, int> action)
    {
        int i = 0, deep = volume ? radius : 0;
        for (int dz = -deep; dz <= deep; dz++)
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    action(i++, dx, dy, dz);
    }
}
