using KernelAutomata.Core.Numerics;

namespace KernelAutomata.Core.Search;

/// <summary>Random numbers that depend only on the seed and the number of the experiment, so a search can be repeated.</summary>
public sealed class Dice(long seed, int experiment)
{
    private int thrown;

    /// <summary>From 0 to 1.</summary>
    public double Next() => Noise.Uniform(seed, experiment, thrown++);

    public double Between(double low, double high) => low + (high - low) * Next();

    public bool Chance(double share) => Next() < share;

    public T Pick<T>(IReadOnlyList<T> items) => items[(int)(Next() * items.Count)];
}
