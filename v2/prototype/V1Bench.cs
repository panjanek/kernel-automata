using OpenTK.Graphics.OpenGL4;
// Faithful headless replay of v1's per-step dispatch sequence (same shaders, same textures, same copies).
public static class V1Bench
{
    static readonly string Dir = FindShaders();
    static string FindShaders() { for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) { var p = Path.Combine(d.FullName, "v1", "src", "KernelAutomata", "shaders"); if (Directory.Exists(p)) return p + Path.DirectorySeparatorChar; } throw new Exception("v1 shaders not found"); }
    static int fft, mul, grow, N;
    static int Tex() { int t = GL.GenTexture(); GL.BindTexture(TextureTarget.Texture2D, t); GL.TexStorage2D(TextureTarget2d.Texture2D, 1, SizedInternalFormat.Rgba32f, N, N); return t; }
    static void Img(int u, int t, TextureAccess a) => GL.BindImageTexture(u, t, 0, false, 0, a, SizedInternalFormat.Rgba32f);
    static int Fft(int src, int dst, bool inv)
    {
        GL.UseProgram(fft); int st = (int)Math.Log2(N);
        GL.Uniform1(GL.GetUniformLocation(fft, "uSize"), N); GL.Uniform1(GL.GetUniformLocation(fft, "uInverse"), inv ? -1 : 1);
        for (int h = 1; h >= 0; h--) {
            GL.Uniform1(GL.GetUniformLocation(fft, "uHorizontal"), h);
            for (int s = -1; s < st; s++) {
                GL.Uniform1(GL.GetUniformLocation(fft, "uStage"), s);
                Img(0, src, TextureAccess.ReadOnly); Img(1, dst, TextureAccess.WriteOnly);
                GL.DispatchCompute((N + 255) / 256, 1, N); GL.MemoryBarrier(MemoryBarrierFlags.ShaderImageAccessBarrierBit);
                (src, dst) = (dst, src);
            }
        }
        return src;
    }
    static void Copy(int a, int b) => GL.CopyImageSubData(a, ImageTarget.Texture2D, 0, 0, 0, 0, b, ImageTarget.Texture2D, 0, 0, 0, 0, N, N, 1);
    static void Up(int t, float[] a) { var d = new float[N * N * 4]; for (int i = 0; i < N * N; i++) d[4 * i] = a[i]; GL.BindTexture(TextureTarget.Texture2D, t); GL.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, N, N, PixelFormat.Rgba, PixelType.Float, d); }
    // exact v1 semantics incl. sequential channel update (stale cross-channel convolutions)
    public static double Run(int n, int channels, int steps, SimR rec = null, string png = null)
    {
        N = n;
        fft = Gpu.Compile(File.ReadAllText(Dir + "fft_cooley.comp").TrimStart('\uFEFF'));
        mul = Gpu.Compile(File.ReadAllText(Dir + "multiply.comp").TrimStart('\uFEFF'));
        grow = Gpu.Compile(File.ReadAllText(Dir + "growth.comp").TrimStart('\uFEFF'));
        var field = Enumerable.Range(0, channels).Select(_ => Tex()).ToArray(); var next = Enumerable.Range(0, channels).Select(_ => Tex()).ToArray();
        var kf = Enumerable.Range(0, channels * channels).Select(_ => Tex()).ToArray();
        var set = Enumerable.Range(0, channels * channels).Select(_ => (tmp: Tex(), src: Tex(), ft: Tex())).ToArray(); var conv = new int[channels * channels];
        var all = field.Concat(next).Concat(kf).Concat(set.SelectMany(s => new[] { s.tmp, s.src, s.ft })).ToArray();
        int zero = Tex(); Up(zero, new float[N * N]);
        if (rec != null) { var ini = V1Compat.Init(rec, N); for (int c = 0; c < channels; c++) { Up(field[c], ini.AsSpan(c * N * N, N * N).ToArray());
            for (int k = 0; k < channels; k++) { var kr = rec.channels[c].kernels[k]; var save = kr.weight; kr.weight = 1; var kk = V1Compat.Kernel(kr, N); kr.weight = save; Up(set[0].src, kk.Select(v => (float)v).ToArray()); int res = Fft(set[0].src, set[0].tmp, false); Copy(res, kf[c * channels + k]); } } }
        void Step() {
            for (int c = 0; c < channels; c++) {
                for (int k = 0; k < channels; k++) {
                    int i = c * channels + k; Copy(field[c], set[i].src);
                    int ff = Fft(set[i].src, set[i].tmp, false);
                    GL.UseProgram(mul); Img(0, ff, TextureAccess.ReadOnly); Img(1, kf[i], TextureAccess.ReadOnly); Img(2, set[i].ft, TextureAccess.WriteOnly);
                    GL.DispatchCompute(N / 16, N / 16, 1); GL.MemoryBarrier(MemoryBarrierFlags.ShaderImageAccessBarrierBit);
                    conv[i] = Fft(set[i].ft, set[i].tmp, true);
                }
                GL.UseProgram(grow);
                if (rec != null) { var R = rec.channels[c]; foreach (var (nm, v) in new[] { ("uMu", R.mu), ("uSigma", R.sigma), ("uMu2", R.mu2), ("uSigma2", R.sigma2), ("uSpike2Weight", R.weight2), ("uDecay", R.decay), ("uDt", rec.dt),
                    ("uWeight1", R.kernels[0].weight), ("uWeight2", channels > 1 ? rec.channels[(c + 1) % channels].kernels[1].weight : 0f), ("uWeight3", channels > 2 ? rec.channels[(c + 2) % channels].kernels[2].weight : 0f) }) GL.Uniform1(GL.GetUniformLocation(grow, nm), v); }
                else foreach (var (nm, v) in new[] { ("uMu", .1f), ("uSigma", .02f), ("uDt", .1f), ("uWeight1", 1f), ("uWeight2", channels > 1 ? 1f : 0f), ("uWeight3", channels > 2 ? 1f : 0f) }) GL.Uniform1(GL.GetUniformLocation(grow, nm), v);
                GL.Uniform1(GL.GetUniformLocation(grow, "uSize"), N);
                Img(0, field[c], TextureAccess.ReadOnly);
                for (int k = 0; k < channels; k++) { int s = (c + k) % channels; int t = conv[s * channels + k]; Img(1 + k, t == 0 ? zero : t, TextureAccess.ReadOnly); }
                Img(4, next[c], TextureAccess.WriteOnly);
                GL.DispatchCompute(N / 16, N / 16, 1); GL.MemoryBarrier(MemoryBarrierFlags.ShaderImageAccessBarrierBit);
                (field[c], next[c]) = (next[c], field[c]);
            }
        }
        Step(); GL.Finish();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int s = 0; s < steps; s++) { Step(); if (s % 4 == 3) GL.Finish(); }
        GL.Finish(); double ms = sw.Elapsed.TotalMilliseconds / steps;
        if (png != null) { var o = new float[channels * N * N]; for (int c = 0; c < channels; c++) { var d = new float[N * N * 4]; GL.BindTexture(TextureTarget.Texture2D, field[c]); GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.Float, d); for (int i = 0; i < N * N; i++) o[c * N * N + i] = d[4 * i]; }
            Png.Write(png, N, N, Viz.V1Rgb(o, channels, N)); var b = Metrics.Blobs(o, channels, N); Console.WriteLine($"  v1-exact mass={o.Sum() / N / N:F3} blobs={b.Count}"); }
        GL.DeleteTextures(all.Length, all);
        return ms;
    }
}
