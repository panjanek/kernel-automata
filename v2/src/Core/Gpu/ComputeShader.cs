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

    /// <summary>Sets a uniform number or vector by its name. Names the shader does not use are ignored.</summary>
    public void Set(string name, params ReadOnlySpan<double> values)
    {
        int location = GL.GetUniformLocation(program, name);
        if (location < 0) return;
        float At(ReadOnlySpan<double> v, int i) => (float)v[i];
        switch (values.Length)
        {
            case 1: GL.ProgramUniform1(program, location, At(values, 0)); break;
            case 2: GL.ProgramUniform2(program, location, At(values, 0), At(values, 1)); break;
            case 3: GL.ProgramUniform3(program, location, At(values, 0), At(values, 1), At(values, 2)); break;
            default: throw new ArgumentException("1 to 3 values are supported", nameof(values));
        }
    }

    public void Dispose() => GL.DeleteProgram(program);
}
