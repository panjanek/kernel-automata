using System.Text.Json;
public class RingR { public float maxR, center, width, weight, innerSlope = 1, outerSlope = 1; }
public class KernelR { public float weight; public RingR[] rings; }
public class InitR { public float centerX, centerY, density, noiseRadius, blobRadius, mu, sigma; }
public class ChannelR { public float mu, sigma, mu2, sigma2, weight2, decay; public KernelR[] kernels; public InitR initialization; }
public class SimR { public int size; public float dt; public ChannelR[] channels;
    public static SimR Load(string fn) => JsonSerializer.Deserialize<SimR>(File.ReadAllText(fn), new JsonSerializerOptions { IncludeFields = true }); }
public static class V1Compat
{
    // rule: growth(sum of potentials) with 1-2 gaussian spikes and linear decay, exactly as growth.comp
    public const string Rule = @"for(int c=0;c<C;c++){ int q=c*7; float u=U[c], m=PAR(q),s=PAR(q+1),m2=PAR(q+2),s2=PAR(q+3),w2=PAR(q+4),dec=PAR(q+5),dt=PAR(q+6);
 float x=(u-m)/s; float g=2.0*exp(-x*x)-1.0; if(m2>0.0001&&s2>0.0001&&w2>0.0001){ x=(u-m2)/s2; g=(g+(2.0*exp(-x*x)-1.0)*w2)/(1.0+w2);} o[c]=clamp(a[c]+dt*(g-a[c]*dec),0.0,1.0);} ";
    public static float[] Params(SimR r) => r.channels.SelectMany(c => new[] { c.mu, c.sigma, c.mu2, c.sigma2, c.weight2, c.decay, r.dt }).ToArray();
    public static double[] Kernel(KernelR k, int N, double scale = 1)
    {
        var o = new double[N * N]; if (k.weight == 0) return null;
        foreach (var r in k.rings) { if (r.weight == 0 || r.width == 0) continue; double sum = 0; var t = new Dictionary<int, double>(); double mr = r.maxR * scale; int m = (int)Math.Min(N / 2, Math.Ceiling(mr));
            for (int dy = -m; dy <= m; dy++) for (int dx = -m; dx <= m; dx++) { if (dx == -N / 2 || dy == -N / 2) continue; double d = Math.Sqrt(dx * dx + dy * dy); if (d > mr) continue; double z = (d - r.center * scale) / (r.width * scale); double v = Math.Exp(-z * z / 2);
                if (z > 0 && r.outerSlope != 0 && r.outerSlope != 1) v = Math.Pow(v, r.outerSlope); if (z < 0 && r.innerSlope != 0 && r.innerSlope != 1) v = Math.Pow(v, r.innerSlope);
                t[(dy + N) % N * N + (dx + N) % N] = v; sum += v; }
            if (sum > 0) foreach (var (i, v) in t) o[i] += v / sum * r.weight * k.weight; }
        return o;
    }
    // v1 wiring: channels[s].kernels[j] acts from s onto (s - j) mod n
    public static double[] KernelFor(SimR r, int target, int src, int N, double scale = 1) { int n = r.channels.Length; return Kernel(r.channels[src].kernels[(src - target + n) % n], N, scale); }
    public static float[] Init(SimR r, int size)
    {
        var o = new float[r.channels.Length * size * size];
        for (int c = 0; c < r.channels.Length; c++) { var p = r.channels[c].initialization; var rng = new Random(1);
            for (int i = 0; i < size * size; i++) { var rnd = (float)rng.NextDouble(); float v = rnd * p.density;
                if (p.mu > 0 && p.sigma > 0) { double u1 = 1.0 - rnd, u2 = 1.0 - rng.NextDouble(); v = (float)Math.Min(1, Math.Max(0, p.mu + p.sigma * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2))); }
                int x = i % size, y = size - 1 - i / size; double Td(double a, double b) { double d = b - a; if (Math.Abs(d) > size / 2) d -= size * Math.Sign(d); return d; }
                double dx = Td(x, p.centerX * size), dy = Td(y, p.centerY * size), rr = Math.Sqrt(dx * dx + dy * dy); if (rr < p.blobRadius * size) v = 1; if (rr > p.noiseRadius * size) v = 0;
                o[c * size * size + i] = v; } }
        return o;
    }
}
public static class Viz
{
    static float Amp(float x) { x = Math.Clamp(x, 0, 1); float q = 1 - x; return 1 - q * q * q; }
    public static byte[] V1Rgb(float[] a, int C, int N) { var o = new byte[N * N * 3]; int S = N * N; for (int i = 0; i < S; i++) { o[3 * i + 1] = (byte)(255 * Amp(a[i])); if (C > 1) o[3 * i] = (byte)(255 * Amp(a[S + i])); if (C > 2) o[3 * i + 2] = (byte)(255 * Amp(a[2 * S + i])); } return o; }
}
