using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

/// <summary>A shader storage buffer of floats.</summary>
internal sealed class StorageBuffer : IDisposable
{
    private readonly int handle;
    private readonly long length;
    private int staging; // created on first read
    private int stagingLength;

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
        int bytes = target.Length * sizeof(float);
        if (stagingLength < target.Length)
        {
            if (staging != 0) GL.DeleteBuffer(staging);
            GL.CreateBuffers(1, out staging);
            GL.NamedBufferStorage(staging, bytes, IntPtr.Zero, BufferStorageFlags.MapReadBit | BufferStorageFlags.ClientStorageBit);
            stagingLength = target.Length;
        }

        GL.MemoryBarrier(MemoryBarrierFlags.BufferUpdateBarrierBit);
        GL.CopyNamedBufferSubData(handle, staging, (nint)(offset * sizeof(float)), 0, bytes);
        nint source = GL.MapNamedBufferRange(staging, 0, bytes, BufferAccessMask.MapReadBit);
        if (source == 0)
            throw new GpuException("could not read results back from the GPU");
        MappedMemory.Copy(source, target);
        GL.UnmapNamedBuffer(staging);
        GpuContext.CheckErrors();
    }

    public void Dispose()
    {
        GL.DeleteBuffer(handle);
        if (staging != 0) GL.DeleteBuffer(staging);
    }

    private void CheckRange(long count, long offset)
    {
        if (offset < 0 || offset + count > length)
            throw new ArgumentOutOfRangeException(nameof(offset), $"{count} floats at {offset} exceed a buffer of {length}");
    }
}
