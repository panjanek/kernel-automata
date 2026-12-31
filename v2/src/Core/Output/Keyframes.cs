namespace KernelAutomata.Core.Output;

/// <summary>
/// A number that changes during a video, given at evenly spaced moments. Two values are joined by an even change, so that a
/// walk around something can be repeated without a jolt. More values are joined by a smooth curve that starts and ends at
/// rest, never overshoots, and stands still between equal values.
/// </summary>
public sealed class Keyframes(params double[] values)
{
    public int Count => values.Length;

    public double First => values[0];

    public bool Moves => values.Any(v => v != values[0]);

    /// <param name="share">0 at the start of the video, 1 at its end.</param>
    public double At(double share)
    {
        if (values.Length == 1) return values[0];
        double at = Math.Clamp(share, 0, 1) * (values.Length - 1);
        int i = Math.Min((int)at, values.Length - 2);
        double x = at - i, change = values[i + 1] - values[i];
        if (values.Length == 2) return values[0] + change * x;
        double start = Slope(i), end = Slope(i + 1);
        return values[i] + x * (start + x * (3 * change - 2 * start - end + x * (start + end - 2 * change)));
    }

    /// <summary>
    /// A smooth curve through the same values for something that flies past them: it does not slow down at the first and the
    /// last one, goes straight on before and after them, and may swing a little further than the values.
    /// </summary>
    public double Passing(double share)
    {
        if (values.Length == 1) return values[0];
        double at = share * (values.Length - 1);
        int i = Math.Clamp((int)Math.Floor(at), 0, values.Length - 2);
        double x = at - i, change = values[i + 1] - values[i], start = Speed(i), end = Speed(i + 1);
        return x < 0 ? values[0] + start * x : x > 1 ? values[^1] + end * (x - 1)
            : values[i] + x * (start + x * (3 * change - 2 * start - end + x * (start + end - 2 * change)));

        double Speed(int k) => (values[Math.Min(k + 1, values.Length - 1)] - values[Math.Max(k - 1, 0)]) / (Math.Min(k + 1, values.Length - 1) - Math.Max(k - 1, 0));
    }

    /// <summary>The same with equal factors in equal times, as a zoom needs it. All values must be above 0.</summary>
    public double AtFactor(double share) => Math.Exp(new Keyframes([.. values.Select(v => Math.Log(v))]).At(share));

    private double Slope(int i)
    {
        if (i == 0 || i == values.Length - 1) return 0;
        double before = values[i] - values[i - 1], after = values[i + 1] - values[i];
        return before * after <= 0 ? 0 : 2 * before * after / (before + after);
    }
}
