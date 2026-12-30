using OpenTK.Graphics.OpenGL4;
public static class Det
{
    public static void Run(string dir, string names, int steps)
    {
        foreach (var name in names.Split(',')) { var r = SimR.Load(Path.Combine(dir, name + ".json")); int N = r.size, C = r.channels.Length;
            using var e = new Engine(N, C, C, 3, true, V1Compat.Rule, 7 * C); var ini = V1Compat.Init(r, N); var rng = new Random(3);
            for (int w = 0; w < 3; w++) { e.SetKernels(w, (p, q) => V1Compat.KernelFor(r, p, q, N)); e.SetParams(w, V1Compat.Params(r)); e.SetState(w, w < 2 ? ini : ini.Select(v => v > 0 && v < 1 ? (float)(v * (1 + 1e-6 * (rng.NextDouble() - .5))) : v).ToArray()); }
            e.Prime(); Console.Write($"{name,-10}");
            for (int k = 1; k <= 4; k++) { e.Step(steps / 4); var a = e.GetState(0); var b = e.GetState(1); var c = e.GetState(2); double D(float[] x) { double s = 0, m = 0; for (int i = 0; i < x.Length; i++) { s += Math.Abs(x[i] - a[i]); m += a[i]; } return s / Math.Max(m, 1e-9); }
                Console.Write($" | step {k * steps / 4}: rerun diff={D(b):E1}, 1e-6 perturbed diff={D(c):E1}"); }
            Console.WriteLine(); }
        foreach (var (c, p) in new[] { (2, 2), (2, 4), (2, 6), (4, 4) }) { using var e = new Engine(512, c, p, 1, false, "o=a;", 16); e.Prime(); e.Step(50); GL.Finish(); var sw = System.Diagnostics.Stopwatch.StartNew(); e.Step(1000); GL.Finish(); Console.WriteLine($"512 C={c} P={p} complex kernels: {sw.Elapsed.TotalMilliseconds / 1000:F3} ms/step"); }
    }
}
