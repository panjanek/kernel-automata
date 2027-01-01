using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace KernelAutomata.Core.Gpu;

internal static class MappedMemory
{
    private const int Block = 32; // floats per loop: four 256-bit registers
    private const int Alignment = 32; // bytes, required by streaming loads

    /// <summary>
    /// Copies from mapped GPU memory. Integrated GPUs map buffers as uncached memory, where ordinary loads reach only
    /// about 150 MB/s; streaming loads are several times faster and harmless on normal memory.
    /// </summary>
    public static unsafe void Copy(nint source, float[] target)
    {
        if (!Avx2.IsSupported || source % Alignment != 0)
        {
            Marshal.Copy(source, target, 0, target.Length);
            return;
        }

        fixed (float* to = target)
        {
            float* from = (float*)source;
            int i = 0;
            for (; i + Block <= target.Length; i += Block)
            {
                var a = Avx2.LoadAlignedVector256NonTemporal((byte*)(from + i));
                var b = Avx2.LoadAlignedVector256NonTemporal((byte*)(from + i + 8));
                var c = Avx2.LoadAlignedVector256NonTemporal((byte*)(from + i + 16));
                var d = Avx2.LoadAlignedVector256NonTemporal((byte*)(from + i + 24));
                Avx.Store((byte*)(to + i), a);
                Avx.Store((byte*)(to + i + 8), b);
                Avx.Store((byte*)(to + i + 16), c);
                Avx.Store((byte*)(to + i + 24), d);
            }
            for (; i < target.Length; i++)
                to[i] = from[i];
        }
    }
}
