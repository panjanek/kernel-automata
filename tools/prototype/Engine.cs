using OpenTK.Graphics.OpenGL4;
using System.Text;
// Lenia-family engine: linear part in Fourier space, nonlinear part pointwise. 2 dispatches per step.
public class Engine : IDisposable
{
    public readonly int N, C, P, W, SL; public readonly bool Real, Split; readonly int nParams;
    int pInit, pCol, pRow, pColF, pMix, pColI;
    public int bState, bSpec, bKern, bPar;
    public long StepCount;
    static int SLMMAX = 0;
    public Engine(int n, int c, int p, int w, bool realKernels, string rule, int paramsPerWorld, bool forceSplit = false)
    {
        N = n; C = c; P = p; W = w; Real = realKernels; SL = Math.Max((c + 1) / 2, (p + 1) / 2); nParams = paramsPerWorld;
        if (SLMMAX == 0) SLMMAX = GL.GetInteger((GetPName)0x8262);
        Split = forceSplit || 2 * SL * N * 8 > SLMMAX;
        bState = Gpu.Buffer(4L * W * C * N * N); bSpec = Gpu.Buffer(8L * W * SL * N * N);
        bKern = Gpu.Buffer((Real ? 4L : 8L) * W * (N / 2 + 1) * N * P * C); bPar = Gpu.Buffer(4L * W * nParams);
        pInit = Gpu.Compile(Row(rule, true)); pRow = Gpu.Compile(Row(rule, false));
        if (!Split) pCol = Gpu.Compile(Col(2 * SL, true, true, true));
        else { pColF = Gpu.Compile(Col(1, true, false, false)); pColI = Gpu.Compile(Col(1, false, false, true)); pMix = Gpu.Compile(MixOnly()); }
    }
    string Head(int lanes, int ls) => $@"#version 450
layout(local_size_x={ls}) in;
layout(std430,binding=0) buffer B0 {{ float A[]; }};
layout(std430,binding=1) buffer B1 {{ vec2 Z[]; }};
layout(std430,binding=2) readonly buffer B2 {{ {(Real ? "float" : "vec2")} K[]; }};
layout(std430,binding=3) readonly buffer B3 {{ float PR[]; }};
const int N={N}, C={C}, P={P}, SL={SL}, L={lanes}, LS={ls}, NPAR={nParams};
{(lanes > 0 ? "shared vec2 S[L*N];" : "")}
#define ZI(w,x,y,s) ((((w)*N+(y))*N+(x))*SL+(s))
#define AI(w,c,x,y) ((((w)*C+(c))*N+(y))*N+(x))
vec2 cmul(vec2 a, vec2 b){{ return vec2(a.x*b.x-a.y*b.y, a.x*b.y+a.y*b.x); }}
vec2 cj(vec2 a){{ return vec2(a.x,-a.y); }}
vec2 mi(vec2 a, float d){{ return vec2(-d*a.y, d*a.x); }}
void r4(inout vec2 a, inout vec2 b, inout vec2 c, inout vec2 e, float d){{ vec2 s0=a+c, s1=a-c, s2=b+e, s3=mi(b-e,d); a=s0+s2; b=s1+s3; c=s0-s2; e=s1-s3; }}
";
    int[] Radices() { int lg = (int)Math.Log2(N); var r = new List<int>(); while (lg >= 3 && lg != 4 && lg != 2) { r.Add(8); lg -= 3; } while (lg >= 2) { r.Add(4); lg -= 2; } if (lg == 1) r.Add(2); return r.ToArray(); }
    string Fft(string name, float dir)
    {
        var sb = new StringBuilder($"void {name}(int lid){{ vec2 t[L*8]; vec2 v[8]; int j; float a; vec2 w1,w2,w3,w4,w5,w6,w7;\n");
        int Ns = 1; string D = dir > 0 ? "1.0" : "-1.0";
        foreach (int R in Radices())
        {
            int blocks = 8 / R;
            sb.Append("for(int l=0;l<L;l++){\n");
            for (int b = 0; b < blocks; b++)
            {
                sb.Append($"j=lid+{b}*LS;\n");
                for (int r = 0; r < R; r++) sb.Append($"v[{r}]=S[l*N+j+{r * (N / R)}];\n");
                if (Ns > 1)
                {
                    sb.Append($"a={D}*6.283185307179586*float(j%{Ns})/{(float)(Ns * R):0.0}; w1=vec2(cos(a),sin(a)); v[1]=cmul(v[1],w1);\n");
                    for (int r = 2; r < R; r++) sb.Append($"w{r}={(r % 2 == 0 ? $"cmul(w{r / 2},w{r / 2})" : $"cmul(w{r - 1},w1)")}; v[{r}]=cmul(v[{r}],w{r});\n");
                }
                if (R == 2) sb.Append("w1=v[0]-v[1]; v[0]=v[0]+v[1]; v[1]=w1;\n");
                else if (R == 4) sb.Append($"r4(v[0],v[1],v[2],v[3],{D});\n");
                else sb.Append($@"r4(v[0],v[2],v[4],v[6],{D}); r4(v[1],v[3],v[5],v[7],{D});
v[3]=cmul(v[3],vec2(0.70710678118,{D}*0.70710678118)); v[5]=mi(v[5],{D}); v[7]=cmul(v[7],vec2(-0.70710678118,{D}*0.70710678118));
w1=v[0];w2=v[2];w3=v[4];w4=v[6]; w5=v[1];w6=v[3];w7=v[5]; vec2 o3=v[7];
v[0]=w1+w5; v[1]=w2+w6; v[2]=w3+w7; v[3]=w4+o3; v[4]=w1-w5; v[5]=w2-w6; v[6]=w3-w7; v[7]=w4-o3;
".Replace("vec2 o3", $"vec2 o3"));
                for (int r = 0; r < R; r++) sb.Append($"t[l*8+{b * R + r}]=v[{r}];\n");
            }
            sb.Append("}\nmemoryBarrierShared(); barrier();\nfor(int l=0;l<L;l++){\n");
            for (int b = 0; b < blocks; b++)
            {
                sb.Append($"j=lid+{b}*LS; j=(j/{Ns})*{Ns * R}+(j%{Ns});\n");
                for (int r = 0; r < R; r++) sb.Append($"S[l*N+j+{r * Ns}]=t[l*8+{b * R + r}];\n");
            }
            sb.Append("}\nmemoryBarrierShared(); barrier();\n");
            Ns *= R;
        }
        return sb.Append("}\n").ToString();
    }
    string MixFn() => $@"
void mixk(int w, int kx, int ky, vec2 a[SL], vec2 b[SL], out vec2 oa[SL], out vec2 ob[SL]){{
  vec2 F[2*SL]; vec2 U[2*SL];
  for(int s=0;s<SL;s++){{ vec2 q=cj(b[s]); F[2*s]=0.5*(a[s]+q); vec2 d=0.5*(a[s]-q); F[2*s+1]=vec2(d.y,-d.x); }}
  int ki=((w*(N/2+1)+kx)*N+ky)*(P*C);
  for(int p=0;p<2*SL;p++) U[p]=vec2(0);
  for(int p=0;p<P;p++) for(int c=0;c<C;c++) U[p]+={(Real ? "K[ki+p*C+c]*F[c]" : "cmul(K[ki+p*C+c],F[c])")};
  for(int s=0;s<SL;s++){{ vec2 u=U[2*s], v=U[2*s+1]; oa[s]=u+vec2(-v.y,v.x); ob[s]=cj(u)+vec2(v.y,v.x); }}
}}";
    string Col(int lanes, bool fwd, bool mix, bool inv)
    {
        int ls = N / 8; var sb = new StringBuilder(Head(lanes, ls));
        if (fwd) sb.Append(Fft("fftF", -1)); if (inv) sb.Append(Fft("fftI", 1)); if (mix) sb.Append(MixFn());
        string addr = mix ? "int cx = l<SL ? g : (g==0 ? N/2 : N-g); int zi=ZI(w,cx,y,l%SL);" : "int zi=ZI(w,g,y,int(gl_WorkGroupID.z));";
        sb.Append($@"void main(){{ int lid=int(gl_LocalInvocationID.x), g=int(gl_WorkGroupID.x), w=int(gl_WorkGroupID.y);
for(int l=0;l<L;l++) for(int b=0;b<8;b++){{ int y=lid+b*LS; {addr} S[l*N+y]=Z[zi]; }}
memoryBarrierShared(); barrier();
{(fwd ? "fftF(lid);" : "")}
");
        if (mix) sb.Append(@"
vec2 t[L*8]; vec2 a[SL],b2[SL],oa[SL],ob[SL];
for(int b=0;b<8;b++){ int ky=lid+b*LS, km=(N-ky)%N;
 if(g!=0){ for(int s=0;s<SL;s++){a[s]=S[s*N+ky]; b2[s]=S[(SL+s)*N+km];} mixk(w,g,ky,a,b2,oa,ob); for(int s=0;s<SL;s++){t[b*SL*2+s]=oa[s]; t[b*SL*2+SL+s]=ob[s];} }
 else { for(int s=0;s<SL;s++){a[s]=S[s*N+ky]; b2[s]=S[s*N+km];} mixk(w,0,ky,a,b2,oa,ob); for(int s=0;s<SL;s++)t[b*SL*2+s]=oa[s];
        for(int s=0;s<SL;s++){a[s]=S[(SL+s)*N+ky]; b2[s]=S[(SL+s)*N+km];} mixk(w,N/2,ky,a,b2,oa,ob); for(int s=0;s<SL;s++)t[b*SL*2+SL+s]=oa[s]; } }
memoryBarrierShared(); barrier();
for(int b=0;b<8;b++){ int ky=lid+b*LS, km=(g!=0)?(N-ky)%N:ky; for(int s=0;s<SL;s++){ S[s*N+ky]=t[b*SL*2+s]; S[(SL+s)*N+km]=t[b*SL*2+SL+s]; } }
memoryBarrierShared(); barrier();
");
        sb.Append($@"{(inv ? "fftI(lid);" : "")}
for(int l=0;l<L;l++) for(int b=0;b<8;b++){{ int y=lid+b*LS; {addr} Z[zi]=S[l*N+y]; }} }}");
        return sb.ToString();
    }
    string MixOnly() => Head(0, 64) + MixFn() + @"
void main(){ int ky=int(gl_GlobalInvocationID.x), kx=int(gl_WorkGroupID.y), w=int(gl_WorkGroupID.z); int km=(N-ky)%N, kxm=(N-kx)%N;
 if((kx==0||kx==N/2) && ky>N/2) return;
 vec2 a[SL],b[SL],oa[SL],ob[SL]; for(int s=0;s<SL;s++){a[s]=Z[ZI(w,kx,ky,s)]; b[s]=Z[ZI(w,kxm,km,s)];}
 mixk(w,kx,ky,a,b,oa,ob); for(int s=0;s<SL;s++){ Z[ZI(w,kx,ky,s)]=oa[s]; Z[ZI(w,kxm,km,s)]=ob[s]; } }";
    string Row(string rule, bool init)
    {
        var sb = new StringBuilder(Head(SL, N / 8)); sb.Append(Fft("fftF", -1)); if (!init) sb.Append(Fft("fftI", 1));
        sb.Append($@"#define PAR(i) PR[w*NPAR+(i)]
void rule(int w, float U[2*SL], float a[C], out float o[C]){{ {rule} }}
void main(){{ int lid=int(gl_LocalInvocationID.x), y=int(gl_WorkGroupID.x), w=int(gl_WorkGroupID.y);
{(init ? "" : @"for(int l=0;l<L;l++) for(int b=0;b<8;b++){ int x=lid+b*LS; S[l*N+x]=Z[ZI(w,x,y,l)]; }
memoryBarrierShared(); barrier(); fftI(lid);")}
for(int b=0;b<8;b++){{ int x=lid+b*LS; float a[C]; float o[C]; float U[2*SL];
 for(int c=0;c<C;c++) a[c]=A[AI(w,c,x,y)];
 {(init ? "o=a;" : "for(int s=0;s<SL;s++){ vec2 u=S[s*N+x]; U[2*s]=u.x; U[2*s+1]=u.y; } rule(w,U,a,o); for(int c=0;c<C;c++) A[AI(w,c,x,y)]=o[c];")}
 for(int s=0;s<SL;s++) S[s*N+x]=vec2(2*s<C?o[min(2*s,C-1)]:0.0, 2*s+1<C?o[min(2*s+1,C-1)]:0.0); }}
memoryBarrierShared(); barrier(); fftF(lid);
for(int l=0;l<L;l++) for(int b=0;b<8;b++){{ int x=lid+b*LS; Z[ZI(w,x,y,l)]=S[l*N+x]; }} }}");
        return sb.ToString();
    }
    // spatial kernels -> spectra, computed on CPU. k[p,c] = real-space kernel N*N (origin at 0,0, wrapped)
    public void SetKernels(int w, Func<int, int, double[]> k)
    {
        int H = N / 2 + 1; int cc = P * C; var o = new float[(long)H * N * cc * (Real ? 1 : 2)];
        double norm = 1.0 / ((double)N * N);
        Parallel.For(0, cc, i => {
            var kr = k(i / C, i % C); if (kr == null) return;
            var (re, im) = Cpu.Fft2(kr, N);
            for (int kx = 0; kx < H; kx++) for (int ky = 0; ky < N; ky++) {
                long q = ((long)kx * N + ky) * cc + i; int f = ky * N + kx;
                if (Real) o[q] = (float)(re[f] * norm); else { o[2 * q] = (float)(re[f] * norm); o[2 * q + 1] = (float)(im[f] * norm); }
            }
        });
        Gpu.Upload(bKern, o, (long)w * o.Length * 4);
    }
    public void SetParams(int w, float[] p) => Gpu.Upload(bPar, p, (long)w * nParams * 4);
    public void SetState(int w, float[] a) => Gpu.Upload(bState, a, (long)w * C * N * N * 4);
    public float[] GetState(int w) => Gpu.Read(bState, C * N * N, (long)w * C * N * N * 4);
    void Bind() { Gpu.Bind(0, bState); Gpu.Bind(1, bSpec); Gpu.Bind(2, bKern); Gpu.Bind(3, bPar); }
    static void Bar() => GL.MemoryBarrier(MemoryBarrierFlags.ShaderStorageBarrierBit);
    public void Prime() { Bind(); GL.UseProgram(pInit); Bar(); GL.DispatchCompute(N, W, 1); Bar(); }
    public void Step(int n)
    {
        Bind(); int flush = Math.Max(1, (int)(64L * 1024 * 1024 / ((long)N * N * W * SL)));
        for (int i = 0; i < n; i++) {
            if (!Split) { GL.UseProgram(pCol); GL.DispatchCompute(N / 2, W, 1); Bar(); }
            else { GL.UseProgram(pColF); GL.DispatchCompute(N, W, SL); Bar(); GL.UseProgram(pMix); GL.DispatchCompute(N / 64, N / 2 + 1, W); Bar(); GL.UseProgram(pColI); GL.DispatchCompute(N, W, SL); Bar(); }
            GL.UseProgram(pRow); GL.DispatchCompute(N, W, 1); Bar();
            if (i % flush == flush - 1) GL.Finish();
        }
        StepCount += n;
    }
    public void Dispose() { foreach (var b in new[] { bState, bSpec, bKern, bPar }) GL.DeleteBuffer(b); foreach (var p in new[] { pInit, pCol, pRow, pColF, pMix, pColI }) if (p != 0) GL.DeleteProgram(p); }
}
public static class Cpu
{
    public static (double[], double[]) Fft2(double[] a, int n)
    {
        var re = (double[])a.Clone(); var im = new double[n * n];
        for (int y = 0; y < n; y++) Fft1(re, im, y * n, 1, n);
        for (int x = 0; x < n; x++) Fft1(re, im, x, n, n);
        return (re, im);
    }
    static void Fft1(double[] re, double[] im, int off, int st, int n)
    {
        var r = new double[n]; var m = new double[n]; int lg = (int)Math.Log2(n);
        bool any = false; for (int i = 0; i < n; i++) if (re[off + i * st] != 0 || im[off + i * st] != 0) { any = true; break; }
        if (!any) return;
        for (int i = 0; i < n; i++) { int j = 0; for (int b = 0; b < lg; b++) if ((i >> b & 1) != 0) j |= 1 << (lg - 1 - b); r[j] = re[off + i * st]; m[j] = im[off + i * st]; }
        for (int s = 1; s <= lg; s++) { int M = 1 << s, h = M / 2; for (int k = 0; k < h; k++) { double an = -2 * Math.PI * k / M, wr = Math.Cos(an), wi = Math.Sin(an);
            for (int i = k; i < n; i += M) { double tr = r[i + h] * wr - m[i + h] * wi, ti = r[i + h] * wi + m[i + h] * wr; r[i + h] = r[i] - tr; m[i + h] = m[i] - ti; r[i] += tr; m[i] += ti; } } }
        for (int i = 0; i < n; i++) { re[off + i * st] = r[i]; im[off + i * st] = m[i]; }
    }
}
