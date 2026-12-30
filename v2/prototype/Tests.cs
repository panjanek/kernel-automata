using OpenTK.Graphics.OpenGL4;
using System.Diagnostics;
public static class Tests
{
    const string Pass = "for(int c=0;c<C;c++) o[c]=U[c];";
    public const string LeniaRule = @"for(int c=0;c<C;c++){ float m=PAR(c*4),s=PAR(c*4+1),dt=PAR(c*4+2); float g=2.0*exp(-(U[c]-m)*(U[c]-m)/(s*s))-1.0; o[c]=clamp(a[c]+dt*g,0.0,1.0);} ";
    public static void Convolution()
    {
        foreach (var (n, c, real, split) in new[] { (256, 1, true, false), (256, 2, false, false), (512, 2, true, false), (512, 3, false, false), (1024, 2, false, false), (1024, 3, true, true), (2048, 1, true, false) })
        {
            using var e = new Engine(n, c, c, 2, real, Pass, 1, split);
            var rng = new Random(5); 
            double[] Kern(int p, int q, int w) { var k = new double[n * n]; for (int dy = -9; dy <= 9; dy++) for (int dx = -9; dx <= 9; dx++) { double r = Math.Sqrt(dx * dx + dy * dy); if (r > 9) continue; double v = Math.Exp(-(r - 5 - p) * (r - 5 - p) / (4 + q)) * (real ? 1 : 1 + 0.5 * dx / 9 + .3 * dy / 9) * (w + 1) / 100; k[(dy + n) % n * n + (dx + n) % n] = v; } return k; }
            double maxErr = 0;
            var st = new float[2][];
            for (int w = 0; w < 2; w++) { int ww = w; e.SetKernels(w, (p, q) => Kern(p, q, ww)); st[w] = new float[c * n * n]; for (int i = 0; i < st[w].Length; i++) st[w][i] = (float)rng.NextDouble(); e.SetState(w, st[w]); }
            e.Prime(); e.Step(1); GL.Finish();
            for (int w = 0; w < 2; w++) { var o = e.GetState(w);
                for (int t = 0; t < 60; t++) { int x = rng.Next(n), y = rng.Next(n), p = rng.Next(c); double s = 0;
                    for (int q = 0; q < c; q++) { var k = Kern(p, q, w); for (int dy = -9; dy <= 9; dy++) for (int dx = -9; dx <= 9; dx++) s += k[(dy + n) % n * n + (dx + n) % n] * st[w][q * n * n + (y - dy + n) % n * n + (x - dx + n) % n]; }
                    maxErr = Math.Max(maxErr, Math.Abs(s - o[p * n * n + y * n + x])); } }
            Console.WriteLine($"N={n} C={c} real={real} split={e.Split}: max |fft - direct| = {maxErr:E2}   gl={GL.GetError()}");
        }
    }
    public static void Bench()
    {
        foreach (int w in new[] { 1 }) foreach (int n in new[] { 256, 512, 1024, 2048, 4096 }) foreach (int c in new[] { 1, 2, 3 }) 
        { try { Time(n, c, w); } catch (Exception ex) { Console.WriteLine($"N={n} C={c}: {ex.Message.Split('\n')[0]}"); } }
        Console.WriteLine("batched worlds:"); foreach (int w in new[] { 16, 64 }) Time(256, 2, w); Time(512, 2, 16); Time(256, 4, 32);
    }
    static void Time(int n, int c, int w)
    {
        using var e = new Engine(n, c, c, w, true, LeniaRule, 4 * c);
        var k = new double[n * n]; for (int dy = -13; dy <= 13; dy++) for (int dx = -13; dx <= 13; dx++) k[(dy + n) % n * n + (dx + n) % n] = 1.0 / 729 / c;
        var rng = new Random(1); var a = new float[c * n * n]; for (int i = 0; i < a.Length; i++) a[i] = (float)rng.NextDouble();
        for (int i = 0; i < w; i++) { if (i == 0) e.SetKernels(i, (p, q) => k); e.SetParams(i, Enumerable.Range(0, c).SelectMany(_ => new[] { .15f, .03f, .1f, 0 }).ToArray()); e.SetState(i, a); }
        e.Prime(); e.Step(8); GL.Finish();
        int steps = Math.Max(16, (int)(600L * 1024 * 1024 / ((long)n * n * c * w)));
        var sw = Stopwatch.StartNew(); e.Step(steps); GL.Finish(); double ms = sw.Elapsed.TotalMilliseconds / steps;
        Console.WriteLine($"N={n,5} C={c} worlds={w,3} split={e.Split,-5} {ms,8:F3} ms/step {1000 / ms,8:F0} steps/s   {(double)n * n * c * w / ms / 1e6,6:F2} Gcell/s   gl={GL.GetError()}");
    }
    public static void V1()
    {
        foreach (int n in new[] { 512, 1024, 2048 }) foreach (int c in new[] { 1, 2, 3 }) { if (n == 2048 && c > 1) continue; int st = n == 512 ? 40 : n == 1024 ? 12 : 4; double ms = V1Bench.Run(n, c, st); Console.WriteLine($"v1 N={n,5} C={c} {ms,8:F2} ms/step {1000 / ms,8:F1} steps/s gl={GL.GetError()}"); }
    }
}
