using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Numerics;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Model;

/// <summary>How the spectrum of a kernel is stored: symmetric kernels need one number per frequency, others two.</summary>
public enum SpectrumKind { Real, Imaginary, Complex }

/// <summary>One kernel spectrum: how strongly a channel contributes to a component of a potential.</summary>
public sealed record SpectrumSlot(int Potential, int Channel, SpectrumKind Kind, int Offset);

/// <summary>Everything that determines the shader source. Worlds with equal structure can share one engine.</summary>
public sealed record ModelStructure(
    int Channels, int Potentials, int Params, IReadOnlyList<SpectrumSlot> Slots, int FloatsPerFrequency, IReadOnlyList<string> GrowthGlsl)
{
    public string Signature => string.Join('|', [$"{Channels},{Potentials},{Params}", .. Slots.Select(s => s.ToString()), .. GrowthGlsl]);
}

/// <summary>A recipe prepared for one resolution.</summary>
public sealed class SimulationModel
{
    private readonly Dictionary<string, SampledKernel> kernels;
    private readonly Dictionary<string, int> firstPotential = [];

    public SimulationModel(Recipe recipe, double scale = 1)
    {
        Recipe = recipe;
        Scale = scale;
        Width = Pixels(recipe.World.Size[0]);
        Height = Pixels(recipe.World.Size[1]);
        kernels = recipe.Kernels.ToDictionary(k => k.Key, k => KernelSampler.Sample(k.Value, scale));
        Structure = BuildStructure();
        Params = [(float)recipe.World.Dt, .. recipe.Params.Values.Select(v => (float)v)];
        Warnings = FindWarnings().ToArray();
    }

    public Recipe Recipe { get; }

    /// <summary>Pixels per world unit.</summary>
    public double Scale { get; }

    public int Width { get; }

    public int Height { get; }

    public ModelStructure Structure { get; }

    /// <summary>The time step followed by the recipe parameters in order.</summary>
    public float[] Params { get; }

    public string[] Warnings { get; }

    public float[] BuildInitialState() => InitialState.Build(Recipe, Scale, Width, Height);

    /// <summary>
    /// Kernel spectra in the layout the shader reads: [kx 0..W/2][ky 0..H-1][slot floats], including the 1/(W*H)
    /// factor of the inverse transform.
    /// </summary>
    public float[] BuildSpectra()
    {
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

    /// <summary>The combined kernel of a slot on a (2R+1)² square; used for spectra and by the self-test.</summary>
    public SampledKernel SpatialKernel(SpectrumSlot slot)
    {
        var (name, first) = firstPotential.Where(p => p.Value <= slot.Potential).MaxBy(p => p.Value);
        int component = slot.Potential - first;
        var terms = Recipe.Potentials[name].Where(t => t.From == Recipe.Channels[slot.Channel]).ToArray();
        int radius = terms.Max(t => kernels[t.Kernel].Radius);
        var sum = new double[(2 * radius + 1) * (2 * radius + 1)];
        foreach (var term in terms)
        {
            var kernel = kernels[term.Kernel];
            int shift = radius - kernel.Radius;
            for (int y = 0; y < kernel.Side; y++)
                for (int x = 0; x < kernel.Side; x++)
                    sum[(y + shift) * (2 * radius + 1) + x + shift] += term.Weight * kernel.Components[component][y * kernel.Side + x];
        }
        return new SampledKernel(radius, [sum]);
    }

    private ModelStructure BuildStructure()
    {
        var symbols = new List<Symbol>();
        var slots = new List<SpectrumSlot>();
        int potentials = 0, floats = 0;

        foreach (var (name, terms) in Recipe.Potentials)
        {
            var kind = RecipeValidator.KindOf(Recipe, terms);
            firstPotential[name] = potentials;
            symbols.Add(new Symbol(name, kind,
                kind == ValueKind.Vector ? $"vec2(U[{potentials}], U[{potentials + 1}])" : $"U[{potentials}]"));

            for (int component = 0; component < (kind == ValueKind.Vector ? 2 : 1); component++, potentials++)
                for (int c = 0; c < Recipe.Channels.Length; c++)
                {
                    var used = terms.Where(t => t.From == Recipe.Channels[c]).Select(t => Recipe.Kernels[t.Kernel]).ToArray();
                    if (used.Length == 0) continue;
                    var spectrum = used.Any(k => k.Skew is { Amount: > 0 }) ? SpectrumKind.Complex
                        : used[0].Angular % 2 == 0 ? SpectrumKind.Real : SpectrumKind.Imaginary;
                    slots.Add(new SpectrumSlot(potentials, c, spectrum, floats));
                    floats += spectrum == SpectrumKind.Complex ? 2 : 1;
                }
        }

        symbols.AddRange(Recipe.Channels.Select((c, i) => new Symbol(c, ValueKind.Scalar, $"a[{i}]")));
        symbols.AddRange(Recipe.Params.Keys.Select((p, i) => new Symbol(p, ValueKind.Scalar, $"PAR({i + 1})")));
        var growth = Recipe.Channels.Select(c => Expression.Parse(Recipe.Growth[c], symbols).ToGlsl()).ToArray();
        return new ModelStructure(Recipe.Channels.Length, potentials, Recipe.Params.Count + 1, slots, floats, growth);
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

    private int Pixels(int units)
    {
        double pixels = units * Scale;
        if (pixels != Math.Floor(pixels) || pixels is < 64 or > 4096 || !int.IsPow2((int)pixels))
            throw new RecipeException("world.size", $"{units} units at scale {Scale} give {pixels} pixels; must be a power of two from 64 to 4096");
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
            yield return $"params.{name}: no growth formula reads it";
        foreach (string name in Recipe.Potentials.Keys.Where(p => !used.Contains(p)))
            yield return $"potentials.{name}: no growth formula reads it, but it still costs time";
    }
}
