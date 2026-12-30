using OpenTK.Graphics.OpenGL4;
public static class Replay
{
    public static void All(string dir, string outDir, int steps, string filter)
    {
        Directory.CreateDirectory(outDir); var log = new List<string>();
        foreach (var fn in Directory.GetFiles(dir, "*.json").OrderBy(f => f)) { var name = Path.GetFileNameWithoutExtension(fn); if (filter != null && !filter.Split(',').Contains(name)) continue;
            var sw = System.Diagnostics.Stopwatch.StartNew(); var r = SimR.Load(fn); int N = r.size, C = r.channels.Length;
            using var e = new Engine(N, C, C, 1, true, V1Compat.Rule, 7 * C); e.SetKernels(0, (p, q) => V1Compat.KernelFor(r, p, q, N)); e.SetParams(0, V1Compat.Params(r)); e.SetState(0, V1Compat.Init(r, N)); e.Prime();
            var snaps = new List<float[]>(); for (int i = 0; i < 4; i++) { e.Step(steps / 4 - (i == 3 ? 20 : 0)); snaps.Add(e.GetState(0)); } e.Step(20); snaps.Add(e.GetState(0));
            var s = Metrics.Compute(snaps, C, N, 20); Png.Write(Path.Combine(outDir, name + ".png"), N, N, Viz.V1Rgb(snaps[^1], C, N));
            var line = $"{name,-20} C={C} mass={s.mass:F3} massCV={s.massStd:F2} occ={s.occ:F2} blobs={s.blobs,4} medA={s.medArea,6:F0} maxFrac={s.maxFrac:F2} act={s.activity:E1} speed={s.speed:F3} p90={s.speed90:F3} elong={s.elong:F1} [{sw.Elapsed.TotalSeconds:F1}s]"; Console.WriteLine(line); log.Add(line); }
        File.WriteAllLines(Path.Combine(outDir, "metrics.txt"), log);
    }
}
