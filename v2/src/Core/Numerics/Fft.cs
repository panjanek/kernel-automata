namespace KernelAutomata.Core.Numerics;

/// <summary>Double-precision CPU FFT, used only to prepare kernel spectra.</summary>
public sealed class Fft
{
    private readonly int size;
    private readonly int[] reversed;
    private readonly double[] cos;
    private readonly double[] sin;

    public Fft(int size)
    {
        if (size < 2 || (size & (size - 1)) != 0)
            throw new ArgumentException($"FFT size must be a power of two, got {size}");

        this.size = size;
        int bits = int.Log2(size);
        reversed = new int[size];
        for (int i = 0; i < size; i++)
            for (int b = 0; b < bits; b++)
                if ((i >> b & 1) != 0)
                    reversed[i] |= 1 << (bits - 1 - b);

        cos = new double[size / 2];
        sin = new double[size / 2];
        for (int k = 0; k < size / 2; k++)
        {
            cos[k] = Math.Cos(-2 * Math.PI * k / size);
            sin[k] = Math.Sin(-2 * Math.PI * k / size);
        }
    }

    /// <summary>In-place forward transform. Safe to call from several threads.</summary>
    public void Forward(Span<double> re, Span<double> im)
    {
        for (int i = 0; i < size; i++)
        {
            int j = reversed[i];
            if (j <= i) continue;
            (re[i], re[j]) = (re[j], re[i]);
            (im[i], im[j]) = (im[j], im[i]);
        }

        for (int half = 1; half < size; half *= 2)
        {
            int stride = size / (2 * half);
            for (int k = 0; k < half; k++)
            {
                double wr = cos[k * stride], wi = sin[k * stride];
                for (int i = k; i < size; i += 2 * half)
                {
                    int j = i + half;
                    double tr = re[j] * wr - im[j] * wi;
                    double ti = re[j] * wi + im[j] * wr;
                    re[j] = re[i] - tr;
                    im[j] = im[i] - ti;
                    re[i] += tr;
                    im[i] += ti;
                }
            }
        }
    }
}
