using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

internal sealed class ComputeShader : IDisposable
{
    private readonly int program;

    public ComputeShader(string name, string source)
    {
        int shader = GL.CreateShader(ShaderType.ComputeShader);
        GL.ShaderSource(shader, source);
        GL.CompileShader(shader);
        GL.GetShader(shader, ShaderParameter.CompileStatus, out int ok);
        if (ok == 0)
            throw new GpuException($"shader '{name}' does not compile: {GL.GetShaderInfoLog(shader)}");

        program = GL.CreateProgram();
        GL.AttachShader(program, shader);
        GL.LinkProgram(program);
        GL.DeleteShader(shader);
        GL.GetProgram(program, GetProgramParameterName.LinkStatus, out ok);
        if (ok == 0)
            throw new GpuException($"shader '{name}' does not link: {GL.GetProgramInfoLog(program)}");
    }

    public void Dispatch(int x, int y, int z)
    {
        GL.UseProgram(program);
        GL.DispatchCompute(x, y, z);
        GL.MemoryBarrier(MemoryBarrierFlags.ShaderStorageBarrierBit);
    }

    /// <summary>Sets the uniform at location 0.</summary>
    public void SetClock(uint value) => GL.ProgramUniform1((uint)program, 0, value);

    public void Dispose() => GL.DeleteProgram(program);
}
