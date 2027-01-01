using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Numerics;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Model;

/// <summary>How the spectrum of a kernel is stored: symmetric kernels need one number per frequency, others two.</summary>
public enum SpectrumKind { Real, Imaginary, Complex }

/// <summary>One kernel spectrum: how strongly an input contributes to a component of a potential.</summary>
/// <param name="Input">A channel, or a signal; signals come after the channels.</param>
public sealed record SpectrumSlot(int Potential, int Input, SpectrumKind Kind, int Offset);

/// <summary>How matter moves.</summary>
/// <param name="AttractionGlsl">One formula per channel, null for channels that stay in place.</param>
/// <param name="Substeps">Matter moves this many times per step, at most one cell each time.</param>
public sealed record FlowStructure(IReadOnlyList<string?> AttractionGlsl, string StrengthGlsl, int Substeps)
{
    public string Signature => string.Join('|', [.. AttractionGlsl.Select(a => a ?? "-"), StrengthGlsl, Substeps.ToString()]);
}

/// <summary>Everything that determines the shader source. Worlds with equal structure can share one engine.</summary>
/// <param name="Carried">Number of params that travel with matter; they follow the channels in the state.</param>
/// <param name="Params">Without flow: the time step and the params of the recipe. With flow four more numbers, see <see cref="SimulationModel.Params"/>.</param>
public sealed record ModelStructure(
    int Channels, int Carried, int Potentials, int Params, IReadOnlyList<SpectrumSlot> Slots, int FloatsPerFrequency,
    IReadOnlyList<string> GrowthGlsl, IReadOnlyList<string> SignalGlsl, FlowStructure? Flow)
{
    public int Inputs => Channels + SignalGlsl.Count;

    /// <summary>Values per cell.</summary>
    public int Planes => Channels + Carried;

    /// <summary>
    /// Growth formulas of worlds that share one program though their formulas differ, one rule per kind of world. The last
    /// of the <see cref="Params"/> is then the number of the rule. Null when all worlds follow <see cref="GrowthGlsl"/>.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>>? Rules { get; init; }

    public string Signature => string.Join('|', [$"{Params}", .. GrowthGlsl, Layout]);

    /// <summary>Equal when worlds can share a program after <see cref="Together"/>: all but growth is the same.</summary>
    public string Layout => string.Join('|', [$"{Channels},{Carried},{Potentials}", .. Slots.Select(s => s.ToString()), "signals", .. SignalGlsl,
        "flow", Flow == null ? "none" : string.Join('|', [Flow.Signature, $"{Params}", .. GrowthGlsl])]);

    /// <summary>One structure for worlds with the same <see cref="Layout"/>.</summary>
    public static ModelStructure Together(IReadOnlyList<ModelStructure> structures)
    {
        var different = structures.DistinctBy(s => s.Signature).ToArray();
        if (different.Length == 1) return different[0];
        if (different.Any(s => s.Layout != different[0].Layout)) throw new ArgumentException("these worlds cannot share a program");
        return different[0] with { Params = different.Max(s => s.Params) + 1, Rules = [.. different.Select(s => s.GrowthGlsl)] };
    }

    /// <summary>Which of the <see cref="Rules"/> a world follows, or null when it does not fit this structure.</summary>
    public int? RuleOf(ModelStructure world)
    {
        if (Rules == null) return world.Signature == Signature ? 0 : null;
        if (world.Layout != Layout || world.Params >= Params) return null;
        for (int r = 0; r < Rules.Count; r++)
            if (Rules[r].SequenceEqual(world.GrowthGlsl)) return r;
        return null;
    }
}

/// <summary>A recipe prepared for one resolution.</summary>
public sealed class SimulationModel
{
    /// <summary>
    /// Matter that spreads without attraction hops to the next cell on each side this often per move at most. More would
    /// make the result depend on the size of the pixels.
    /// </summary>
    private const double MostHops = 0.12;

    private readonly Dictionary<string, SampledKernel> kernels;
    private readonly string[] inputs;
    private readonly Dictionary<string, int> firstPotential = [];

    public SimulationModel(Recipe recipe, double scale = 1)
    {
        Recipe = recipe;
        Scale = scale;
        Grid = new Grid(Pixels(0), Pixels(1), recipe.World.IsVolume ? Pixels(2) : 1);
        kernels = recipe.Kernels.ToDictionary(k => k.Key, k => KernelSampler.Sample(k.Value, scale, recipe.World.IsVolume));
        inputs = RecipeValidator.InputsOf(recipe);
        Carried = RecipeValidator.CarriedBy(recipe);
        SpeciesValues = [.. (recipe.Species?.Values ?? Enumerable.Empty<Dictionary<string, double>>())
            .Select(s => Carried.Select(p => (float)(s.TryGetValue(p, out double v) ? v : recipe.Params[p])).ToArray())];
        Structure = BuildStructure();
        Params = [(float)recipe.World.Dt, .. recipe.Params.Values.Select(v => (float)v), .. recipe.Flow == null ? Array.Empty<float>() :
            [(float)(HopsPerStep / Structure.Flow!.Substeps), (float)(1 / recipe.Flow.Spread), (float)StrengthPerMove, BitConverter.UInt32BitsToSingle((uint)recipe.Init.Seed & 0xffffff)]];
        Warnings = FindWarnings().ToArray();
    }

    public Recipe Recipe { get; }

    /// <summary>Pixels per world unit.</summary>
    public double Scale { get; }

    public Grid Grid { get; }

    public int Width => Grid.Width;

    public int Height => Grid.Height;

    public ModelStructure Structure { get; }

    /// <summary>
    /// The time step followed by the recipe parameters in order. With flow also: hops to a neighbouring cell per move
    /// without attraction, how much a difference in attraction counts, how much strength counts, and a number for the dice.
    /// </summary>
    public float[] Params { get; }

    /// <summary>The names of the params that travel with matter.</summary>
    public string[] Carried { get; }

    /// <summary>What each species carries.</summary>
    public float[][] SpeciesValues { get; }

    /// <summary>
    /// What a unit of strength counts when matter meets once. A cell gets the share h = 10/3 hops of its matter from its 8
    /// neighbours, so in a mixture an advantage b in one move shifts the shares by 2 h b p (1 - p). Finer pixels meet more often.
    /// </summary>
    private double StrengthPerMove => 1 / (20.0 / 3 * Recipe.Flow!.Spread * Scale * Scale);

    private double HopsPerStep => Recipe.Flow!.Spread * Recipe.World.Dt * Scale * Scale;

    public string[] Warnings { get; }

    /// <summary>[plane][z][y][x]: the channels, then what matter carries.</summary>
    public float[] BuildInitialState()
    {
        var channels = InitialState.Build(Recipe, Scale, Grid);
        if (Carried.Length == 0) return channels;
        int cells = Width * Height;
        var species = InitialState.SpeciesMap(Recipe, Scale, Width, Height);
        var state = new float[Structure.Planes * cells];
        channels.CopyTo(state, 0);
        for (int p = 0; p < Carried.Length; p++)
            for (int i = 0; i < cells; i++)
                state[(Recipe.Channels.Length + p) * cells + i] = SpeciesValues[species[i]][p];
        return state;
    }

    /// <summary>
    /// Kernel spectra in the layout the shader reads: [kx 0..W/2][ky 0..H-1][slot floats], in a volume
    /// [kx 0..W/2][ky 0..H-1][kz 0..D-1][slot floats]; including the 1/cells factor of the inverse transform.
    /// </summary>
    public float[] BuildSpectra()
    {
        if (!Grid.IsFlat) return BuildVolumeSpectra();
        int columns = Width / 2 + 1, floats = Structure.FloatsPerFrequency;
        var result = new float[(long)columns * Height * floats];
        double norm = 1.0 / ((double)Width * Height);
        Fft rows = new(Width), cols = new(Height);

        foreach (var slot in Structure.Slots)
        {
            var (re, im) = Transform(SpatialKernel(slot), rows, cols);
            Parallel.For(0, columns, kx =>
            {
                for (int ky = 0; ky < Height; ky++)
                {
                    int source = kx * Height + ky;
                    long target = (long)source * floats + slot.Offset;
                    if (slot.Kind != SpectrumKind.Imaginary) result[target] = (float)(re[source] * norm);
                    if (slot.Kind == SpectrumKind.Imaginary) result[target] = (float)(im[source] * norm);
                    if (slot.Kind == SpectrumKind.Complex) result[target + 1] = (float)(im[source] * norm);
                }
            });
        }
        return result;
    }

    private float[] BuildVolumeSpectra()
    {
        int columns = Width / 2 + 1, depth = Grid.Depth, floats = Structure.FloatsPerFrequency;
        var result = new float[(long)columns * Height * depth * floats];
        double norm = 1.0 / Grid.Cells;
        Fft alongX = new(Width), alongY = new(Height), alongZ = new(depth);
        foreach (var slot in Structure.Slots)
        {
            var kernel = SpatialKernel(slot);
            int radius = kernel.Radius, side = kernel.Side;
            // the kernel is small, so most lines are empty and need no transform; [z][y][kx], z and y from -radius
            double[] rowRe = new double[side * side * columns], rowIm = new double[rowRe.Length];
            Parallel.For(0, side * side, row =>
            {
                double[] re = new double[Width], im = new double[Width];
                for (int dx = -radius; dx <= radius; dx++) re[(dx + Width) % Width] = kernel.Components[0][row * side + dx + radius];
                alongX.Forward(re, im);
                re.AsSpan(0, columns).CopyTo(rowRe.AsSpan(row * columns));
                im.AsSpan(0, columns).CopyTo(rowIm.AsSpan(row * columns));
            });
            Parallel.For(0, columns, kx =>
            {
                double[] re = new double[Height * depth], im = new double[re.Length]; // [ky][z]
                double[] lineRe = new double[Height], lineIm = new double[Height];
                for (int dz = -radius; dz <= radius; dz++)
                {
                    Array.Clear(lineRe);
                    Array.Clear(lineIm);
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        int source = ((dz + radius) * side + dy + radius) * columns + kx, y = (dy + Height) % Height;
                        (lineRe[y], lineIm[y]) = (rowRe[source], rowIm[source]);
                    }
                    alongY.Forward(lineRe, lineIm);
                    int z = (dz + depth) % depth;
                    for (int ky = 0; ky < Height; ky++) (re[ky * depth + z], im[ky * depth + z]) = (lineRe[ky], lineIm[ky]);
                }
                for (int ky = 0; ky < Height; ky++)
                {
                    alongZ.Forward(re.AsSpan(ky * depth, depth), im.AsSpan(ky * depth, depth));
                    for (int kz = 0; kz < depth; kz++)
                    {
                        int source = ky * depth + kz;
                        long target = ((long)(kx * Height + ky) * depth + kz) * floats + slot.Offset;
                        result[target] = (float)((slot.Kind == SpectrumKind.Imaginary ? im : re)[source] * norm);
                        if (slot.Kind == SpectrumKind.Complex) result[target + 1] = (float)(im[source] * norm);
                    }
                }
            });
        }
        return result;
    }

    /// <summary>The combined kernel of a slot on a (2R+1)² square or (2R+1)³ cube; used for spectra and by the self-test.</summary>
    public SampledKernel SpatialKernel(SpectrumSlot slot)
    {
        var (name, first) = firstPotential.Where(p => p.Value <= slot.Potential).MaxBy(p => p.Value);
        int component = slot.Potential - first;
        var terms = Recipe.Potentials[name].Where(t => t.From == inputs[slot.Input]).ToArray();
        int radius = terms.Max(t => kernels[t.Kernel].Radius);
        int side = 2 * radius + 1;
        var sum = new double[side * side * (Grid.IsFlat ? 1 : side)];
        var result = new SampledKernel(radius, [sum], !Grid.IsFlat);
        foreach (var term in terms)
        {
            var kernel = kernels[term.Kernel];
            int r = kernel.Radius, deep = kernel.DepthRadius;
            for (int dz = -deep; dz <= deep; dz++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        sum[result.IndexOf(dx, dy, dz)] += term.Weight * kernel.Components[component][kernel.IndexOf(dx, dy, dz)];
        }
        return result;
    }

    /// <summary>
    /// What pictures and metrics show: the channels, but flowing matter once per species if there are any. Species are
    /// called by their own names when only one channel flows, else for example "body_red".
    /// </summary>
    public (string Name, int Channel, int Species)[] Shown => [.. Recipe.Channels.SelectMany((c, i) =>
        SpeciesValues.Length == 0 || Structure.Flow!.AttractionGlsl[i] == null ? [(c, i, -1)]
        : Recipe.Species!.Keys.Select((s, n) => (Recipe.Flow!.Attraction.Count == 1 && !Recipe.Channels.Contains(s) ? s : $"{c}_{s}", i, n)))];

    /// <summary>A state as [shown][z][y][x], see <see cref="Shown"/>.</summary>
    public float[] Show(float[] state)
    {
        if (SpeciesValues.Length == 0) return state;
        int cells = Width * Height;
        var species = SpeciesOf(state);
        var shown = Shown;
        var result = new float[shown.Length * cells];
        for (int s = 0; s < shown.Length; s++)
            for (int i = 0; i < cells; i++)
                if (shown[s].Species < 0 || shown[s].Species == species[i])
                    result[s * cells + i] = state[shown[s].Channel * cells + i];
        return result;
    }

    /// <summary>For every cell the species whose params are most similar to what the matter there carries.</summary>
    public int[] SpeciesOf(float[] state)
    {
        int cells = Width * Height, first = Recipe.Channels.Length * cells;
        double[] weights = [.. Enumerable.Range(0, Carried.Length).Select(p =>
            SpeciesValues.Max(s => s[p]) - SpeciesValues.Min(s => s[p]) is > 0 and var range ? 1.0 / range / range : 0)];
        var result = new int[cells];
        Parallel.For(0, Height, y =>
        {
            for (int i = y * Width; i < (y + 1) * Width; i++)
            {
                double nearest = double.MaxValue;
                for (int s = 0; s < SpeciesValues.Length; s++)
                {
                    double distance = 0;
                    for (int p = 0; p < Carried.Length; p++)
                    {
                        double d = state[first + p * cells + i] - SpeciesValues[s][p];
                        distance += weights[p] * d * d;
                    }
                    if (distance < nearest) (nearest, result[i]) = (distance, s);
                }
            }
        });
        return result;
    }

    private ModelStructure BuildStructure()
    {
        var symbols = new List<Symbol>();
        var slots = new List<SpectrumSlot>();
        int potentials = 0, floats = 0, dimensions = Recipe.World.Size.Length;

        foreach (var (name, terms) in Recipe.Potentials)
        {
            var kind = RecipeValidator.KindOf(Recipe, terms);
            firstPotential[name] = potentials;
            symbols.Add(new Symbol(name, kind,
                kind == ValueKind.Scalar ? $"U[{potentials}]" : dimensions == 2 ? $"vec2(U[{potentials}], U[{potentials + 1}])"
                : $"vec3(U[{potentials}], U[{potentials + 1}], U[{potentials + 2}])"));

            for (int component = 0; component < (kind == ValueKind.Vector ? dimensions : 1); component++, potentials++)
                for (int c = 0; c < inputs.Length; c++)
                {
                    var used = terms.Where(t => t.From == inputs[c]).Select(t => Recipe.Kernels[t.Kernel]).ToArray();
                    if (used.Length == 0) continue;
                    var spectrum = used.Any(k => k.Skew is { Amount: > 0 }) ? SpectrumKind.Complex
                        : used[0].Angular % 2 == 0 ? SpectrumKind.Real : SpectrumKind.Imaginary;
                    slots.Add(new SpectrumSlot(potentials, c, spectrum, floats));
                    floats += spectrum == SpectrumKind.Complex ? 2 : 1;
                }
        }

        symbols.AddRange(Recipe.Channels.Select((c, i) => new Symbol(c, ValueKind.Scalar, $"a[{i}]")));
        symbols.AddRange(Recipe.Params.Keys.Select((p, i) => new Symbol(p, ValueKind.Scalar, $"PAR({i + 1})")).Where(p => !Carried.Contains(p.Name)));
        symbols.AddRange(Carried.Select((p, i) => new Symbol(p, ValueKind.Scalar, $"g[{i}]")));
        string Glsl(string formula) => Expression.Parse(formula, symbols, Recipe.World.IsVolume).ToGlsl();
        var growth = Recipe.Channels.Select(c => Recipe.Growth.TryGetValue(c, out string? f) ? Glsl(f) : "0.0").ToArray();
        string[] signals = [.. (Recipe.Signals?.Values ?? Enumerable.Empty<string>()).Select(Glsl)];
        var flow = Recipe.Flow == null ? null : new FlowStructure(
            [.. Recipe.Channels.Select(c => Recipe.Flow.Attraction.TryGetValue(c, out string? f) ? Glsl(f) : null)],
            Glsl(Recipe.Flow.Strength ?? "0"), (int)Math.Max(1, Math.Ceiling(HopsPerStep / MostHops - 1e-9)));
        return new ModelStructure(
            Recipe.Channels.Length, Carried.Length, potentials, Recipe.Params.Count + 1 + (flow == null ? 0 : 4), slots, floats, growth, signals, flow);
    }

    /// <summary>2D transform of a small centred kernel. Returns columns first: [kx][ky], kx up to W/2.</summary>
    private (double[] Re, double[] Im) Transform(SampledKernel kernel, Fft rows, Fft cols)
    {
        int columns = Width / 2 + 1;
        double[] re = new double[columns * Height], im = new double[columns * Height];

        Parallel.For(-kernel.Radius, kernel.Radius + 1, dy =>
        {
            double[] rowRe = new double[Width], rowIm = new double[Width];
            for (int dx = -kernel.Radius; dx <= kernel.Radius; dx++)
                rowRe[(dx + Width) % Width] = kernel.Components[0][(dy + kernel.Radius) * kernel.Side + dx + kernel.Radius];
            rows.Forward(rowRe, rowIm);
            int y = (dy + Height) % Height;
            for (int kx = 0; kx < columns; kx++)
            {
                re[kx * Height + y] = rowRe[kx];
                im[kx * Height + y] = rowIm[kx];
            }
        });

        Parallel.For(0, columns, kx => cols.Forward(re.AsSpan(kx * Height, Height), im.AsSpan(kx * Height, Height)));
        return (re, im);
    }

    private int Pixels(int axis)
    {
        int units = Recipe.World.Size[axis], most = Recipe.World.IsVolume ? 512 : 4096;
        double pixels = units * Scale;
        if (pixels != Math.Floor(pixels) || pixels < 64 || pixels > most || !int.IsPow2((int)pixels))
            throw new RecipeException("world.size", $"{units} units at scale {Scale} give {pixels} pixels; must be a power of two from 64 to {most}");
        return (int)pixels;
    }

    private IEnumerable<string> FindWarnings()
    {
        foreach (var (name, kernel) in Recipe.Kernels)
            foreach (var ring in kernel.Rings ?? [])
                if (ring.Width * Scale < 0.8)
                    yield return $"kernels.{name}: a ring is only {ring.Width * Scale:0.##} pixels wide; use a larger --scale";

        var used = RecipeValidator.UsedNames(Recipe);
        foreach (string name in Recipe.Params.Keys.Where(p => !used.Contains(p)))
            yield return $"params.{name}: no formula reads it";
        foreach (string name in Recipe.Potentials.Keys.Where(p => !used.Contains(p)))
            yield return $"potentials.{name}: no formula reads it, but it still costs time";
        foreach (string name in Recipe.Signals?.Keys.Where(s => Recipe.Potentials.Values.All(p => p.All(t => t.From != s))) ?? [])
            yield return $"signals.{name}: no kernel looks at it, but it still costs time";
    }
}
