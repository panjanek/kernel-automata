using OpenTK.Graphics.OpenGL4;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using System.IO.Compression;

public static class Gpu
{
    static NativeWindow win;
    public static void Init()
    {
        win = new NativeWindow(new NativeWindowSettings {
            StartVisible = false, ClientSize = new(64, 64), API = ContextAPI.OpenGL,
            APIVersion = new Version(4, 5), Profile = ContextProfile.Core, Flags = ContextFlags.ForwardCompatible });
        win.MakeCurrent();
    }
    public static string Info() => $"{GL.GetString(StringName.Renderer)} | {GL.GetString(StringName.Version)} | SLM {GL.GetInteger((GetPName)0x8262)} | maxInv {GL.GetInteger((GetPName)0x90EB)} | SSBO {GL.GetInteger64((GetPName)0x90DE) / (1<<20)}MB";
    public static int Compile(string src)
    {
        int s = GL.CreateShader(ShaderType.ComputeShader);
        GL.ShaderSource(s, src); GL.CompileShader(s);
        GL.GetShader(s, ShaderParameter.CompileStatus, out int ok);
        if (ok == 0) { File.WriteAllText("failed.comp", src); throw new Exception(GL.GetShaderInfoLog(s)); }
        int p = GL.CreateProgram(); GL.AttachShader(p, s); GL.LinkProgram(p);
        GL.GetProgram(p, GetProgramParameterName.LinkStatus, out ok);
        if (ok == 0) throw new Exception(GL.GetProgramInfoLog(p));
        GL.DeleteShader(s);
        return p;
    }
    public static int Buffer(long bytes)
    {
        int b = GL.GenBuffer();
        GL.BindBuffer(BufferTarget.ShaderStorageBuffer, b);
        GL.BufferStorage(BufferTarget.ShaderStorageBuffer, (IntPtr)bytes, IntPtr.Zero, BufferStorageFlags.DynamicStorageBit);
        GL.ClearBufferData(BufferTarget.ShaderStorageBuffer, PixelInternalFormat.R32f, PixelFormat.Red, PixelType.Float, IntPtr.Zero);
        var e = GL.GetError(); if (e != ErrorCode.NoError) throw new Exception($"buffer {bytes}: {e}");
        return b;
    }
    public static void Upload<T>(int b, T[] d, long off = 0) where T : unmanaged
    {
        GL.BindBuffer(BufferTarget.ShaderStorageBuffer, b);
        unsafe { GL.BufferSubData(BufferTarget.ShaderStorageBuffer, (IntPtr)off, d.Length * sizeof(T), d); }
    }
    public static float[] Read(int b, int n, long off = 0)
    {
        var d = new float[n];
        GL.BindBuffer(BufferTarget.ShaderStorageBuffer, b);
        GL.GetBufferSubData(BufferTarget.ShaderStorageBuffer, (IntPtr)off, n * 4, d);
        return d;
    }
    public static void Bind(int slot, int b) => GL.BindBufferBase(BufferRangeTarget.ShaderStorageBuffer, slot, b);
}

public static class Png
{
    static readonly uint[] T = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; return c; }).ToArray();
    static uint Crc(byte[] a, uint c = 0xFFFFFFFF) { foreach (var b in a) c = T[(c ^ b) & 255] ^ (c >> 8); return c; }
    static byte[] BE(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
    public static void Write(string fn, int w, int h, byte[] rgb)
    {
        using var f = File.Create(fn);
        f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string t, byte[] d) { var tb = System.Text.Encoding.ASCII.GetBytes(t).Concat(d).ToArray(); f.Write(BE((uint)d.Length)); f.Write(tb); f.Write(BE(~Crc(tb))); }
        Chunk("IHDR", BE((uint)w).Concat(BE((uint)h)).Concat(new byte[] { 8, 2, 0, 0, 0 }).ToArray());
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true))
            for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgb, y * w * 3, w * 3); }
        Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }
}
