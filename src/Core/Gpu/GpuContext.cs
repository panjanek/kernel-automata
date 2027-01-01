using OpenTK.Graphics.OpenGL4;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;

namespace KernelAutomata.Core.Gpu;

public sealed class GpuException(string message) : Exception(message);

/// <summary>An OpenGL 4.5 compute context behind an invisible window. Use it from the thread that created it.</summary>
public sealed class GpuContext : IDisposable
{
    private const GetPName MaxComputeSharedMemorySize = (GetPName)0x8262;
    private const GetPName MaxShaderStorageBlockSize = (GetPName)0x90DE;

    private readonly NativeWindow window;

    public GpuContext()
    {
        // tests run on worker threads; that is fine on Windows and Linux as long as one thread does everything
        GLFWProvider.CheckForMainThread = false;
        try
        {
            window = new NativeWindow(new NativeWindowSettings
            {
                StartVisible = false,
                StartFocused = false,
                ClientSize = new(16, 16),
                API = ContextAPI.OpenGL,
                APIVersion = new Version(4, 5),
                Profile = ContextProfile.Core,
                Flags = ContextFlags.ForwardCompatible,
            });
        }
        catch (Exception e)
        {
            throw new GpuException($"could not create an OpenGL 4.5 context: {e.Message}");
        }
        window.MakeCurrent();
        Name = GL.GetString(StringName.Renderer);
        DriverVersion = GL.GetString(StringName.Version);
        SharedMemoryBytes = GL.GetInteger(MaxComputeSharedMemorySize);
        MaxBufferBytes = GL.GetInteger64(MaxShaderStorageBlockSize);
    }

    public string Name { get; }

    public string DriverVersion { get; }

    /// <summary>Memory one workgroup can share; decides how many FFT lines fit into one dispatch.</summary>
    public int SharedMemoryBytes { get; }

    public long MaxBufferBytes { get; }

    public void Finish()
    {
        GL.Finish();
        CheckErrors();
    }

    public static void CheckErrors()
    {
        var error = GL.GetError();
        if (error != ErrorCode.NoError)
            throw new GpuException($"OpenGL reported {error}");
    }

    public void Dispose() => window.Dispose();
}
