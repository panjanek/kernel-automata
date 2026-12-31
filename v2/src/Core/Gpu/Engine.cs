using System.Runtime.InteropServices;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Runs one or more independent worlds of the same size and structure on the GPU. Worlds may differ in kernels,
/// parameters and state.
/// </summary>
public sealed class Engine : IDisposable
{
    // Finish() is called after about this many cells so the driver never sees an unbounded queue
    private const long CellsPerFlush = 64L << 20;

    private readonly GpuContext gpu;
    private readonly List<ComputeShader> shaders = [];
    private readonly List<Pass> prime = [];
    private readonly List<Pass> step = [];
    private readonly StorageBuffer state, work, spectra, parameters, matter;
    private readonly StorageBuffer? moving;
    private uint clock;
    private readonly int stepsPerFlush;
    private readonly Func<IEnumerable<int>, string> matterSource;
    private (string Channels, Pass Pass)? matterPass; // for the channels asked for last
    private bool primed;

    /// <param name="sharedMemoryLimit">Lower than the device limit to force the split passes; for tests.</param>
    public Engine(GpuContext gpu, ModelStructure structure, Grid grid, int worlds = 1, int? sharedMemoryLimit = null)
    {
        this.gpu = gpu;
        Structure = structure;
        Grid = grid;
        Worlds = worlds;

        var (width, height, depth) = grid;
        var source = new StepShaders(structure, grid);
        int limit = Math.Min(sharedMemoryLimit ?? int.MaxValue, gpu.SharedMemoryBytes);
        if (source.MinimumBytes > limit)
            throw new GpuException($"a {grid} world needs {source.MinimumBytes} bytes of shared memory, available: {limit}");
        MergedColumns = source.MergedColumnBytes <= limit;
        MergedRows = source.MergedRowBytes <= limit && source.Flow == null;

        long cells = grid.Cells;
        SpectrumLength = (width / 2 + 1L) * grid.Rows * structure.FloatsPerFrequency;
        state = new StorageBuffer(gpu, "the state", worlds * cells * structure.Planes);
        work = new StorageBuffer(gpu, "the FFT work buffer", worlds * cells * source.Lanes * 2);
        spectra = new StorageBuffer(gpu, "kernel spectra", worlds * SpectrumLength);
        parameters = new StorageBuffer(gpu, "parameters", worlds * structure.Params);
        matter = new StorageBuffer(gpu, "the matter map", worlds * cells / 4);
        stepsPerFlush = (int)Math.Max(1, CellsPerFlush / (cells * worlds * source.Lanes));

        var rowsForward = new Pass(Shader("rows forward", source.SingleFft(true, false)), height, depth, worlds * source.InputLanes);
        prime.Add(new Pass(Shader("pack", source.Pack()), width / 64, height, worlds * depth));
        prime.Add(rowsForward);
        matterSource = source.Matter;

        if (!grid.IsFlat)
        {
            int beams = 4; // more gain nothing
            while (beams > 1 && beams * source.Lanes * height * 8 > limit) beams /= 2;
            step.Add(new Pass(Shader("lines along y forward", source.LinesAlongY(false, beams)), width / beams, depth, worlds));
            step.Add(new Pass(Shader("lines along z", source.MergedMix()), width / 2, height, worlds));
            step.Add(new Pass(Shader("lines along y inverse", source.LinesAlongY(true, beams)), width / beams, depth, worlds));
        }
        else if (MergedColumns)
            step.Add(new Pass(Shader("columns", source.MergedMix()), width / 2, 1, worlds));
        else
        {
            step.Add(new Pass(Shader("columns forward", source.SingleFft(false, false)), width, 1, worlds * source.InputLanes));
            step.Add(new Pass(Shader("mix", source.SeparateMix()), height / 64, width / 2 + 1, worlds));
            step.Add(new Pass(Shader("columns inverse", source.SingleFft(false, true)), width, 1, worlds * source.OutputLanes));
        }

        if (source.Flow is { } flow)
        {
            moving = new StorageBuffer(gpu, "moving matter", worlds * cells * flow.FloatsPerCell);
            int moves = structure.Flow!.Substeps;
            bool merged = flow.SameRule && source.AttractionRowBytes <= limit;
            if (!merged) step.Add(new Pass(Shader("rows inverse", source.SingleFft(true, true)), height, 1, worlds * source.OutputLanes));
            if (flow.SameRule)
            {
                // matter goes back and forth between two places and must end up in the state
                bool startsInState = moves % 2 == 0;
                step.Add(merged ? new Pass(Shader("rows inverse and attraction", source.MergedAttraction(startsInState)), height, worlds, 1)
                    : new Pass(Shader("attraction", source.SeparateAttraction(startsInState)), width / 64, height, worlds));
                step.Add(new Pass(Shader("outflow", flow.Outflow()), width / 64, height, worlds));
                ComputeShader? away = moves > 1 ? Shader("flow away", flow.Flow(false, false)) : null, back = moves > 2 ? Shader("flow back", flow.Flow(true, false)) : null;
                var last = Shader("flow", flow.Flow(true, true));
                for (int left = moves - 1; left >= 0; left--)
                    step.Add(new Pass(left == 0 ? last : left % 2 == 1 ? away! : back!, width / 64, height, worlds));
            }
            else
            {
                ComputeShader judgeFirst = Shader("judge", flow.Judge(true)), moveLast = Shader("move", flow.Move(true));
                ComputeShader judge = moves > 1 ? Shader("judge again", flow.Judge(false)) : judgeFirst, move = moves > 1 ? Shader("move on", flow.Move(false)) : moveLast;
                for (int i = 0; i < moves; i++)
                {
                    step.Add(new Pass(i == 0 ? judgeFirst : judge, width / 64, height, worlds));
                    step.Add(new Pass(i == moves - 1 ? moveLast : move, width / 64, height, worlds, ThrowsDice: true));
                }
            }
            step.Add(rowsForward);
        }
        else if (MergedRows)
            step.Add(new Pass(Shader("rows", source.MergedRows()), height, depth, worlds));
        else
        {
            step.Add(new Pass(Shader("rows inverse", source.SingleFft(true, true)), height, 1, worlds * source.OutputLanes));
            step.Add(new Pass(Shader("growth", source.SeparateGrowth()), width / 64, height, worlds));
            step.Add(rowsForward);
        }
    }

    public ModelStructure Structure { get; }

    public Grid Grid { get; }

    public int Worlds { get; }

    public bool MergedColumns { get; }

    public bool MergedRows { get; }

    public int DispatchesPerStep => step.Count;

    private long SpectrumLength { get; }

    private int StateLength => Structure.Planes * Grid.Cells;

    /// <summary>Creates an engine for a single world and loads the model into it.</summary>
    public static Engine Create(GpuContext gpu, SimulationModel model, float[]? initialState = null, int? sharedMemoryLimit = null)
    {
        var engine = new Engine(gpu, model.Structure, model.Grid, 1, sharedMemoryLimit);
        engine.Load(0, model, initialState);
        return engine;
    }

    public void Load(int world, SimulationModel model, float[]? initialState = null)
    {
        if (Structure.RuleOf(model.Structure) is not int rule || model.Grid != Grid)
            throw new ArgumentException("the model does not match the structure or size of this engine");
        spectra.Write(model.BuildSpectra(), world * SpectrumLength);
        parameters.Write(model.Params, (long)world * Structure.Params);
        if (Structure.Rules != null) parameters.Write([(float)rule], (world + 1L) * Structure.Params - 1);
        WriteState(world, initialState ?? model.BuildInitialState());
    }

    public void WriteState(int world, float[] values)
    {
        if (values.Length != StateLength)
            throw new ArgumentException($"a state has {StateLength} values, got {values.Length}");
        state.Write(values, (long)world * StateLength);
        primed = false;
        clock = 0;
    }

    /// <summary>State as [plane][z][y][x]: the channels, then what matter carries.</summary>
    public float[] ReadState(int world = 0)
    {
        var values = new float[StateLength];
        state.Read(values, (long)world * StateLength);
        return values;
    }

    /// <summary>
    /// Sum of the given channels, 0 to 1 as 0 to 255, for all worlds as [world][z][y][x]. Much smaller than the full
    /// state, so it can be read often.
    /// </summary>
    public byte[] ReadMatter(IReadOnlyList<int> channels)
    {
        string key = string.Join(',', channels);
        if (matterPass?.Channels != key)
            matterPass = (key, new Pass(Shader("matter", matterSource(channels)), Grid.Width / 64, Grid.Height, Worlds * Grid.Depth));
        state.Bind(0);
        matter.Bind(4);
        matterPass.Value.Pass.Run();
        var words = new float[Worlds * (Grid.Cells / 4)];
        matter.Read(words, 0);
        return MemoryMarshal.AsBytes(words.AsSpan()).ToArray();
    }

    /// <summary>Advances all worlds. Returns when the GPU has finished.</summary>
    public void Step(int steps)
    {
        if (steps <= 0) return;
        state.Bind(0);
        work.Bind(1);
        spectra.Bind(2);
        parameters.Bind(3);
        moving?.Bind(5);

        if (!primed)
        {
            foreach (var pass in prime) pass.Run();
            primed = true;
        }
        for (int i = 1; i <= steps; i++)
        {
            foreach (var pass in step)
            {
                if (pass.ThrowsDice) pass.Shader.SetClock(clock++);
                pass.Run();
            }
            if (i % stepsPerFlush == 0 || i == steps) gpu.Finish();
        }
    }

    public void Dispose()
    {
        foreach (var shader in shaders) shader.Dispose();
        state.Dispose();
        work.Dispose();
        spectra.Dispose();
        parameters.Dispose();
        matter.Dispose();
        moving?.Dispose();
    }

    private ComputeShader Shader(string name, string source)
    {
        var shader = new ComputeShader(name, source);
        shaders.Add(shader);
        return shader;
    }

    /// <param name="ThrowsDice">Needs another clock value every time.</param>
    private sealed record Pass(ComputeShader Shader, int X, int Y, int Z, bool ThrowsDice = false)
    {
        public void Run() => Shader.Dispatch(X, Y, Z);
    }
}
