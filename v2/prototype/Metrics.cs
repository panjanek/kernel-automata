public class Stats { public double mass, massStd, occ, activity, speed, speed90, elong, maxFrac, medArea; public int blobs, blobsMid; public double[] chMass; }
public static class Metrics
{
    // toroidal connected components on summed field > thr; returns centroid, area, elongation
    public static List<(double x, double y, int area, double mass, double elong)> Blobs(float[] a, int C, int N, float thr = 0.1f, int minArea = 12)
    {
        int S = N * N; var m = new float[S]; for (int c = 0; c < C; c++) for (int i = 0; i < S; i++) m[i] += a[c * S + i];
        var seen = new bool[S]; var res = new List<(double, double, int, double, double)>(); var st = new Stack<(int, int)>();
        for (int i0 = 0; i0 < S; i0++) { if (seen[i0] || m[i0] <= thr) continue; seen[i0] = true; st.Push((i0 % N, i0 / N)); double sx = 0, sy = 0, sm = 0, xx = 0, yy = 0, xy = 0; int ar = 0;
            while (st.Count > 0) { var (x, y) = st.Pop(); int i = ((y % N + N) % N) * N + (x % N + N) % N; double w = m[i]; sm += w; sx += w * x; sy += w * y; xx += w * x * x; yy += w * y * y; xy += w * x * y; ar++;
                void T(int X, int Y) { int j = ((Y % N + N) % N) * N + (X % N + N) % N; if (!seen[j] && m[j] > thr) { seen[j] = true; st.Push((X, Y)); } }
                T(x + 1, y); T(x - 1, y); T(x, y + 1); T(x, y - 1); }
            if (ar < minArea) continue; double cx = sx / sm, cy = sy / sm, vx = xx / sm - cx * cx, vy = yy / sm - cy * cy, vxy = xy / sm - cx * cy; double tr = vx + vy, dd = Math.Sqrt(Math.Max(0, (vx - vy) * (vx - vy) + 4 * vxy * vxy)); 
            res.Add(((cx % N + N) % N, (cy % N + N) % N, ar, sm, Math.Sqrt((tr + dd) / Math.Max(1e-6, tr - dd)))); }
        return res;
    }
    // snaps: consecutive states; last two are `gap` steps apart and used for tracking
    public static Stats Compute(List<float[]> snaps, int C, int N, int gap)
    {
        int S = N * N; var s = new Stats(); var L = snaps[^1]; var L0 = snaps[^2];
        var masses = snaps.Take(snaps.Count - 1).Select(z => z.Sum(v => (double)v) / S).ToArray(); s.mass = L.Sum(v => (double)v) / S; double mm = masses.Average(); s.massStd = mm > 1e-9 ? Math.Sqrt(masses.Average(v => (v - mm) * (v - mm))) / mm : 0;
        s.chMass = Enumerable.Range(0, C).Select(c => { double t = 0; for (int i = 0; i < S; i++) t += L[c * S + i]; return t / S; }).ToArray();
        double act = 0; int oc = 0; for (int i = 0; i < S; i++) { double tot = 0; for (int c = 0; c < C; c++) { act += Math.Abs(L[c * S + i] - L0[c * S + i]); tot += L[c * S + i]; } if (tot > 0.1) oc++; }
        s.occ = (double)oc / S; s.activity = act / S / Math.Max(1e-9, s.mass) / gap;
        var b1 = Blobs(L, C, N); var b0 = Blobs(L0, C, N); s.blobs = b1.Count; s.blobsMid = Blobs(snaps[snaps.Count / 2 - 1], C, N).Count;
        if (b1.Count > 0) { s.maxFrac = b1.Max(b => b.area) / (double)S; var ar = b1.Select(b => (double)b.area).OrderBy(v => v).ToArray(); s.medArea = ar[ar.Length / 2]; var el = b1.Select(b => b.elong).OrderBy(v => v).ToArray(); s.elong = el[el.Length / 2]; }
        var sp = new List<double>(); double TD(double d) { d = Math.Abs(d); return Math.Min(d, N - d); }
        foreach (var b in b1) { double best = 1e9; foreach (var q in b0) { if (q.area > b.area * 1.6 || b.area > q.area * 1.6) continue; double d = Math.Sqrt(Math.Pow(TD(b.x - q.x), 2) + Math.Pow(TD(b.y - q.y), 2)); best = Math.Min(best, d); } if (best < Math.Sqrt(b.area)) sp.Add(best / gap); }
        if (sp.Count > 0) { sp.Sort(); s.speed = sp[sp.Count / 2]; s.speed90 = sp[(int)(sp.Count * 0.9)]; }
        return s;
    }
}
