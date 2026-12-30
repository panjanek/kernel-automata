using System.IO.Compression;

namespace KernelAutomata.Core.Recipes;

/// <summary>A small piece of a state, usually holding one creature. Values as [channel][z][y][x].</summary>
/// <param name="Scale">Pixels per world unit.</param>
public sealed record Patch(int Channels, int Width, int Height, double Scale, float[] Values)
{
    /// <summary>In pixels; 1 for flat worlds.</summary>
    public int Depth { get; init; } = 1;

    /// <summary>The species it consists of, the most frequent one first; null without species.</summary>
    public string[]? Species { get; init; }

    /// <summary>Position in <see cref="Species"/> for every pixel; null when there is only one.</summary>
    public byte[]? Kinds { get; init; }

    /// <summary>One byte per value, compressed and written as text, so that a recipe stays one readable file.</summary>
    public PatchSpec ToSpec()
    {
        // only flowing matter can pile up above 1
        double? peak = Values.DefaultIfEmpty().Max() is > 1 and var most ? Math.Ceiling(most * 100) / 100 : null;
        float full = (float)(peak ?? 1);
        return new PatchSpec
        {
            Size = Depth == 1 ? [Width, Height] : [Width, Height, Depth], Scale = Scale, Peak = peak, Data = Pack(Array.ConvertAll(Values, v => (byte)(Math.Clamp(v / full, 0, 1) * 255 + 0.5f))),
            Species = Species, Kinds = Kinds == null ? null : Pack(Kinds),
        };
    }

    private static string Pack(byte[] bytes)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, true)) deflate.Write(bytes);
        return Convert.ToBase64String(packed.ToArray());
    }

    /// <returns>Null when the text does not hold exactly this many bytes.</returns>
    private static byte[]? Unpack(string text, int length)
    {
        var bytes = new byte[length];
        try
        {
            using var unpacked = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            unpacked.ReadExactly(bytes);
            return unpacked.ReadByte() >= 0 ? null : bytes;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or EndOfStreamException) { return null; }
    }

    /// <summary>The creature a recipe starts with, if it does.</summary>
    public static Patch? Of(Recipe recipe)
    {
        if (recipe.Init is not CreatureInit init) return null;
        var patch = FromSpec(init.Patch, recipe.Channels.Length);
        string? whole = init.Places?.FirstOrDefault()?.Species ?? (patch.Species == null ? init.Species?.FirstOrDefault() : null);
        return whole == null ? patch : patch with { Species = [whole], Kinds = null };
    }

    public static Patch FromSpec(PatchSpec spec, int channels, string path = "init.patch")
    {
        int cells = spec.Size.Aggregate((a, b) => a * b);
        string size = string.Join(" x ", spec.Size);
        var bytes = Unpack(spec.Data, channels * cells)
            ?? throw new RecipeException(path + ".data", $"does not hold {channels} channels of {size} values");
        byte[]? kinds = spec.Kinds == null ? null : Unpack(spec.Kinds, cells) is { } k && k.Max() < spec.Species?.Length ? k
            : throw new RecipeException(path + ".kinds", $"does not hold {size} positions in 'species'");
        float full = (float)(spec.Peak ?? 1);
        return new Patch(channels, spec.Size[0], spec.Size[1], spec.Scale, Array.ConvertAll(bytes, b => b / 255f * full))
        {
            Depth = spec.Size.Length == 3 ? spec.Size[2] : 1, Species = spec.Species, Kinds = kinds,
        };
    }

    /// <summary>The value at a place in pixels, between pixel centres by linear interpolation; 0 outside.</summary>
    /// <param name="z">Ignored in a flat patch.</param>
    public double At(int channel, double x, double y, double z = 0)
    {
        int left = (int)Math.Floor(x), top = (int)Math.Floor(y);
        double fx = x - left, fy = y - top;
        if (Depth == 1) return Layer(0);
        int front = (int)Math.Floor(z);
        double fz = z - front;
        return (1 - fz) * Layer(front) + fz * Layer(front + 1);

        double Layer(int pz) => pz < 0 || pz >= Depth ? 0
            : (1 - fy) * ((1 - fx) * Pixel(left, top, pz) + fx * Pixel(left + 1, top, pz))
            + fy * ((1 - fx) * Pixel(left, top + 1, pz) + fx * Pixel(left + 1, top + 1, pz));

        double Pixel(int px, int py, int pz) =>
            px < 0 || py < 0 || px >= Width || py >= Height ? 0 : Values[((channel * Depth + pz) * Height + py) * Width + px];
    }
}
