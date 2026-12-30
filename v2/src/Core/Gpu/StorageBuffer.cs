using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

/// <summary>A shader storage buffer of floats.</summary>
internal sealed class StorageBuffer : IDisposable
{
    private readonly int handle;
    private readonly long length;

    public StorageBuffer(GpuContext gpu, string purpose, long floats)
    {
        long bytes = floats * sizeof(float);
        if (bytes > gpu.MaxBufferBytes)
            throw new GpuException($"{purpose} needs {bytes >> 20} MB, but {gpu.Name} allows {gpu.MaxBufferBytes >> 20} MB per buffer");

        length = floats;
        GL.CreateBuffers(1, out handle);
        GL.NamedBufferStorage(handle, (nint)bytes, IntPtr.Zero, BufferStorageFlags.DynamicStorageBit);
        GL.ClearNamedBufferData(handle, PixelInternalFormat.R32f, PixelFormat.Red, PixelType.Float, IntPtr.Zero);
        GpuContext.CheckErrors();
    }

    public void Bind(int slot) => GL.BindBufferBase(BufferRangeTarget.ShaderStorageBuffer, slot, handle);

    public void Write(float[] data, long offset)
    {
        CheckRange(data.Length, offset);
        GL.NamedBufferSubData(handle, (nint)(offset * sizeof(float)), data.Length * sizeof(float), data);
    }

    public void Read(float[] target, long offset)
    {
        CheckRange(target.Length, offset);
        GL.MemoryBarrier(MemoryBarrierFlags.BufferUpdateBarrierBit);
        GL.GetNamedBufferSubData(handle, (nint)(offset * sizeof(float)), target.Length * sizeof(float), target);
    }

    public void Dispose() => GL.DeleteBuffer(handle);

    private void CheckRange(long count, long offset)
    {
        if (offset < 0 || offset + count > length)
            throw new ArgumentOutOfRangeException(nameof(offset), $"{count} floats at {offset} exceed a buffer of {length}");
    }
}
