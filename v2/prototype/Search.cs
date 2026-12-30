using System.Text.Json;
public static class Search
{
    static float U(Random r, double a, double b) => (float)(a + (b - a) * r.NextDouble());
    static KernelR RK(Random r, bool self) { int n = 1 + r.Next(3); var k = new KernelR { weight = self ? 1 : (r.NextDouble() < 0.25 ? 0 : U(r, -0.8, 0.8)), rings = new RingR[n] };
        for (int i = 0; i < n; i++) k.rings[i] = new RingR { maxR = 32, center = U(r, 2, 18), width = U(r, 1.2, 4), weight = i == 0 ? 1 : U(r, -1, 1) }; return k; }
    public static SimR Rand(int C, Random r) { var s = new SimR { size = 256, dt = 0.1f, channels = new ChannelR[C] };
        for (int c = 0; c < C; c++) { float mu = U(r, 0.05, 0.35); s.channels[c] = new ChannelR { mu = mu, sigma = mu * U(r, 0.08, 0.4), decay = r.NextDouble() < 0.5 ? 0 : U(r, 0, 0.15), kernels = Enumerable.Range(0, C).Select(j => RK(r, j == 0)).ToArray(), initialization = new InitR() };
            if (r.NextDouble() < 0.2) { s.channels[c].mu2 = U(r, 0.05, 0.6); s.channels[c].sigma2 = s.channels[c].mu2 * U(r, 0.08, 0.4); s.channels[c].weight2 = U(r, 0.2, 1); } }
        return s; }
    public static SimR Mutate(SimR a, Random r, double amt) { float J(float v) => (float)(v * Math.Exp(amt * (r.NextDouble() * 2 - 1)));
        var s = JsonSerializer.Deserialize<SimR>(JsonSerializer.Serialize(a, new JsonSerializerOptions { IncludeFields = true }), new JsonSerializerOptions { IncludeFields = true });
        foreach (var c in s.channels) { c.mu = J(c.mu); c.sigma = J(c.sigma); c.mu2 = J(c.mu2); c.sigma2 = J(c.sigma2); c.decay = J(c.decay); foreach (var k in c.kernels) { k.weight = J(k.weight); foreach (var g in k.rings) { g.center = J(g.center); g.width = J(g.width); g.weight = J(g.weight); } } }
        s.size = 256; return s; }
    // independent noise patches per channel (v1 used identical noise in every channel)
    public static float[] Patches(int C, int N, Random r) { var a = new float[C * N * N]; int np = 5; for (int p = 0; p < np; p++) { int px = r.Next(N), py = r.Next(N), R = 14 + r.Next(26); for (int c = 0; c < C; c++) { double d = 0.3 + 0.7 * r.NextDouble(); int g = 1 + r.Next(5); var nz = new double[40 * 40]; for (int i = 0; i < nz.Length; i++) nz[i] = r.NextDouble();
            for (int y = -R; y <= R; y++) for (int x = -R; x <= R; x++) if (x * x + y * y < R * R) a[c * N * N + (py + y + N) % N * N + (px + x + N) % N] = (float)(d * nz[(y + R) / g % 40 * 40 + (x + R) / g % 40]); } } return a; }
    public static string Classify(Stats s) { if (s.mass < 1e-4 || s.blobs == 0) return "dead"; if (s.occ > 0.6 || s.maxFrac > 0.25) return s.activity > 2e-3 ? "fill-active" : "fill-static"; if (s.maxFrac > 0.05 || s.elong > 4) return s.activity > 2e-3 ? "worms-active" : "worms-static";
        if (s.speed90 > 0.08) return s.blobs > s.blobsMid * 1.3 + 1 ? "movers+dividing" : "movers"; if (s.activity > 4e-3) return "pulsing"; return "static-spots"; }
    public static void Run(string mode, int C, int total, int steps, string outDir, int seed, string dir = null)
    {
        Directory.CreateDirectory(outDir); int N = 256, W = 32; var sw = System.Diagnostics.Stopwatch.StartNew(); var count = new SortedDictionary<string, int>(); var parents = dir == null ? null : Directory.GetFiles(dir, "*.json").Select(f => (Path.GetFileNameWithoutExtension(f), SimR.Load(f))).Where(p => p.Item2.channels.Length == C).ToArray();
        using var e = new Engine(N, C, C, W, true, V1Compat.Rule, 7 * C); var jl = new List<string>();
        for (int id = 0; id < total; id += W) {
            var rec = new SimR[W]; var nm = new string[W];
            for (int w = 0; w < W; w++) { var r = new Random(seed * 1000003 + id + w); if (parents == null) { rec[w] = Rand(C, r); nm[w] = "r"; } else { var p = parents[(id + w) % parents.Length]; rec[w] = Mutate(p.Item2, r, 0.25); nm[w] = p.Item1; }
                e.SetKernels(w, (p, q) => V1Compat.KernelFor(rec[w], p, q, N)); e.SetParams(w, V1Compat.Params(rec[w])); e.SetState(w, Patches(C, N, r)); }
            e.Prime(); var snaps = Enumerable.Range(0, W).Select(_ => new List<float[]>()).ToArray();
            for (int i = 0; i < 5; i++) { e.Step(i < 4 ? steps / 4 - (i == 3 ? 20 : 0) : 20); for (int w = 0; w < W; w++) snaps[w].Add(e.GetState(w)); }
            var st = new Stats[W]; Parallel.For(0, W, w => st[w] = Metrics.Compute(snaps[w], C, N, 20));
            for (int w = 0; w < W; w++) { var k = Classify(st[w]); count[k] = count.GetValueOrDefault(k) + 1; var name = $"{k}_{id + w:D4}_{nm[w]}"; if (k != "dead" && !k.EndsWith("static") && k != "static-spots") Png.Write(Path.Combine(outDir, name + ".png"), N, N, Viz.V1Rgb(snaps[w][^1], C, N));
                jl.Add(JsonSerializer.Serialize(new { id = id + w, parent = nm[w], cls = k, st = st[w], recipe = rec[w] }, new JsonSerializerOptions { IncludeFields = true })); }
        }
        File.WriteAllLines(Path.Combine(outDir, "log.jsonl"), jl);
        Console.WriteLine($"{mode} C={C} n={total} steps={steps} {sw.Elapsed.TotalSeconds:F1}s: " + string.Join("  ", count.Select(k => $"{k.Key}={100.0 * k.Value / total:F1}%")));
    }
    // resolution scaling: same recipe, kernel radii x s, grid x s, bilinear-upsampled init
    public static void Scale(string dir, string names, string outDir, int steps)
    {
        Directory.CreateDirectory(outDir);
        foreach (var name in names.Split(',')) { var r = SimR.Load(Path.Combine(dir, name + ".json")); int n = r.size, C = r.channels.Length; var a0 = V1Compat.Init(r, n);
            foreach (int s in new[] { 1, 2, 4 }) { int N = n * s; if (N > 2048) continue; var sw = System.Diagnostics.Stopwatch.StartNew(); using var e = new Engine(N, C, C, 1, true, V1Compat.Rule, 7 * C); e.SetKernels(0, (p, q) => V1Compat.KernelFor(r, p, q, N, s)); e.SetParams(0, V1Compat.Params(r)); 
                var a = new float[C * N * N]; for (int c = 0; c < C; c++) for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) a[c * N * N + y * N + x] = a0[c * n * n + y / s * n + x / s];
                e.SetState(0, a); e.Prime(); e.Step(steps); double ts = sw.Elapsed.TotalSeconds; var A = e.GetState(0); e.Step(20); var B = e.GetState(0); var m = Metrics.Compute(new List<float[]> { A, A, B }, C, N, 20);
                Console.WriteLine($"{name,-12} x{s} N={N}: mass={m.mass:F4} blobs={Metrics.Blobs(B, C, N, 0.1f, 12 * s * s).Count} occ={m.occ:F3} speed90/scale={m.speed90 / s:F3} [{ts:F1}s]"); Png.Write(Path.Combine(outDir, $"{name}_x{s}.png"), N, N, Viz.V1Rgb(B, C, N)); } }
    }
    // chirality: U_c += kappa_c * (V_a x V_b), V = vector-valued (odd) kernel response. Isotropic but parity-breaking.
    public const string ChiralRule = @"vec2 V0=vec2(U[2],U[3]), V1=vec2(U[4],U[5]); float cr=V0.x*V1.y-V0.y*V1.x; for(int c=0;c<C;c++) U[c]+=PAR(14+c)*cr; " + V1Compat.Rule;
    public static void Chiral(string dir, string name, string outDir, int steps, float ringC, string kappas)
    {
        Directory.CreateDirectory(outDir); var ks = kappas.Split(',').Select(k => float.Parse(k)).ToArray(); var r = SimR.Load(Path.Combine(dir, name + ".json")); int N = r.size, C = 2, W = ks.Length;
        using var e = new Engine(N, C, 6, W, false, ChiralRule, 16);
        double[] Vec(int ax) { var o = new double[N * N]; double sum = 0; for (int dy = -31; dy <= 31; dy++) for (int dx = -31; dx <= 31; dx++) { double d = Math.Sqrt(dx * dx + dy * dy); if (d == 0) continue; double f = Math.Exp(-(d - ringC) * (d - ringC) / (2 * 4 * 4)); sum += f; o[(dy + N) % N * N + (dx + N) % N] = f * (ax == 0 ? dx : dy) / d; } for (int i = 0; i < o.Length; i++) o[i] /= sum; return o; }
        for (int w = 0; w < W; w++) { e.SetKernels(w, (p, q) => p < 2 ? V1Compat.KernelFor(r, p, q, N) : (p - 2) / 2 == q ? Vec((p - 2) % 2) : null); e.SetParams(w, V1Compat.Params(r).Concat(ks.Select((_, i) => i < 2 ? ks[w] : 0).Take(2)).ToArray()); e.SetState(w, V1Compat.Init(r, N)); }
        e.Prime(); e.Step(steps); int T = 60, gap = 5; var fr = new List<List<(double x, double y, int area, double mass, double elong)>>[W]; for (int w = 0; w < W; w++) fr[w] = new();
        for (int t = 0; t < T; t++) { e.Step(gap); var st = Enumerable.Range(0, W).Select(w => e.GetState(w)).ToArray(); Parallel.For(0, W, w => fr[w].Add(Metrics.Blobs(st[w], C, N))); if (t == T - 1) for (int w = 0; w < W; w++) Png.Write(Path.Combine(outDir, $"{name}_k{ks[w]}.png"), N, N, Viz.V1Rgb(st[w], C, N)); }
        for (int w = 0; w < W; w++) { var tr = new List<List<(double x, double y)>>(); double D(double d) => d - N * Math.Round(d / N);
            foreach (var b in fr[w][0]) { var p = new List<(double x, double y)> { (b.x, b.y) }; for (int t = 1; t < T; t++) { var q = p[^1]; var best = fr[w][t].Select(z => (dx: D(z.x - q.x), dy: D(z.y - q.y))).OrderBy(z => z.dx * z.dx + z.dy * z.dy).FirstOrDefault(); if (fr[w][t].Count == 0 || best.dx * best.dx + best.dy * best.dy > 100) break; p.Add((q.x + best.dx, q.y + best.dy)); } if (p.Count == T) tr.Add(p); }
            var om = new List<double>(); var spd = new List<double>(); foreach (var p in tr) { double turn = 0, len = 0; for (int t = 1; t < T; t++) len += Math.Sqrt(Math.Pow(p[t].x - p[t - 1].x, 2) + Math.Pow(p[t].y - p[t - 1].y, 2)); spd.Add(len / (T - 1) / gap); if (len / (T - 1) / gap < 0.05) continue;
                for (int t = 2; t < T; t++) { double a1 = Math.Atan2(p[t].y - p[t - 1].y, p[t].x - p[t - 1].x), a0 = Math.Atan2(p[t - 1].y - p[t - 2].y, p[t - 1].x - p[t - 2].x), da = a1 - a0; da -= 2 * Math.PI * Math.Round(da / 2 / Math.PI); turn += da; } om.Add(turn / (T - 2) / gap * 1000 * 180 / Math.PI); }
            Console.WriteLine($"{name,-10} kappa={ks[w],6}: blobs={fr[w][^1].Count,3} tracked={tr.Count,3} movers={om.Count,3} speed={(spd.Count > 0 ? spd.Average() : 0):F3} turn(deg/1000 steps): mean={(om.Count > 0 ? om.Average() : 0),7:F1} sd={(om.Count > 1 ? Math.Sqrt(om.Average(v => Math.Pow(v - om.Average(), 2))) : 0),6:F1} same-sign={(om.Count > 0 ? Math.Max(om.Count(v => v > 0), om.Count(v => v < 0)) * 100 / om.Count : 0)}%"); }
    }
}
