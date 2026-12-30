namespace KernelAutomata.Core.Numerics;

/// <summary>
/// Random numbers derived from integer coordinates instead of a sequence, so a starting state depends only on the
/// seed: not on resolution, evaluation order or the .NET version.
/// </summary>
public static class Noise
{
    /// <summary>Uniform value in [0, 1).</summary>
    public static double Uniform(long seed, int a, int b = 0, int c = 0, int d = 0)
    {
        ulong h = Mix((ulong)seed + 0x9E3779B97F4A7C15UL);
        h = Mix(h ^ (uint)a);
        h = Mix(h ^ (uint)b);
        h = Mix(h ^ (uint)c);
        h = Mix(h ^ (uint)d);
        return (h >> 11) * (1.0 / (1UL << 53));
    }

    public static double Range(double[] range, double uniform) => range[0] + (range[1] - range[0]) * uniform;

    // SplitMix64 finaliser
    private static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
