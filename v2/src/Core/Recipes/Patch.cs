using System.IO.Compression;

namespace KernelAutomata.Core.Recipes;

/// <summary>A small piece of a state, usually holding one creature. Values as [channel][y][x].</summary>
/// <param name="Scale">Pixels per world unit.</param>
public sealed record Patch(int Channels, int Width, int Height, double Scale, float[] Values)
{
    /// <summary>One byte per value, compressed and written as text, so that a recipe stays one readable file.</summary>
    public PatchSpec ToSpec()
    {
        // only flowing matter can pile up above 1
        double? peak = Values.DefaultIfEmpty().Max() is > 1 and var most ? Math.Ceiling(most * 100) / 100 : null;
        float full = (float)(peak ?? 1);
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, true))
            deflate.Write(Array.ConvertAll(Values, v => (byte)(Math.Clamp(v / full, 0, 1) * 255 + 0.5f)));
        return new PatchSpec { Size = [Width, Height], Scale = Scale, Peak = peak, Data = Convert.ToBase64String(packed.ToArray()) };
    }

    public static Patch FromSpec(PatchSpec spec, int channels, string path = "init.patch")
    {
        int length = channels * spec.Size[0] * spec.Size[1];
        var bytes = new byte[length];
        try
        {
            using var unpacked = new DeflateStream(new MemoryStream(Convert.FromBase64String(spec.Data)), CompressionMode.Decompress);
            unpacked.ReadExactly(bytes);
            if (unpacked.ReadByte() >= 0) throw new InvalidDataException();
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or EndOfStreamException)
        {
            throw new RecipeException(path + ".data", $"does not hold {channels} channels of {spec.Size[0]} x {spec.Size[1]} values");
        }
        float full = (float)(spec.Peak ?? 1);
        return new Patch(channels, spec.Size[0], spec.Size[1], spec.Scale, Array.ConvertAll(bytes, b => b / 255f * full));
    }

    /// <summary>The value at a place in pixels, between pixel centres by linear interpolation; 0 outside.</summary>
    public double At(int channel, double x, double y)
    {
        int left = (int)Math.Floor(x), top = (int)Math.Floor(y);
        double fx = x - left, fy = y - top;
        return (1 - fy) * ((1 - fx) * Pixel(left, top) + fx * Pixel(left + 1, top))
            + fy * ((1 - fx) * Pixel(left, top + 1) + fx * Pixel(left + 1, top + 1));

        double Pixel(int px, int py) =>
            px < 0 || py < 0 || px >= Width || py >= Height ? 0 : Values[(channel * Height + py) * Width + px];
    }
}
