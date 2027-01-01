namespace KernelAutomata.Core.Output;

/// <summary>An 8-bit RGB picture that can be pasted and written on.</summary>
public sealed class Image(int width, int height, byte[] rgb)
{
    public Image(int width, int height, Color fill) : this(width, height, new byte[width * height * 3])
    {
        for (int i = 0; i < width * height; i++) Set(i, fill);
    }

    public int Width { get; } = width;

    public int Height { get; } = height;

    public byte[] Rgb { get; } = rgb.Length == width * height * 3 ? rgb
        : throw new ArgumentException($"{width} x {height} RGB pixels need {width * height * 3} bytes, got {rgb.Length}");

    public void Save(string path) => Png.Write(path, Width, Height, Rgb);

    public void Paste(Image source, int left, int top)
    {
        for (int y = Math.Max(0, -top); y < source.Height && top + y < Height; y++)
        {
            int from = Math.Max(0, -left), count = Math.Min(source.Width, Width - left) - from;
            if (count > 0)
                source.Rgb.AsSpan((y * source.Width + from) * 3, count * 3).CopyTo(Rgb.AsSpan(((top + y) * Width + left + from) * 3));
        }
    }

    /// <summary>Writes text with its top left corner at the given place; what does not fit is cut off.</summary>
    public void Write(string text, int left, int top, Color color, int size = 1)
    {
        for (int i = 0; i < text.Length; i++)
            for (int y = 0; y < Font.Height * size; y++)
                for (int x = 0; x < Font.Width * size; x++)
                {
                    int px = left + i * Font.Advance * size + x, py = top + y;
                    if (Font.IsSet(text[i], x / size, y / size) && px >= 0 && px < Width && py >= 0 && py < Height)
                        Set(py * Width + px, color);
                }
    }

    private void Set(int pixel, Color color)
    {
        Rgb[3 * pixel] = ToByte(color.R);
        Rgb[3 * pixel + 1] = ToByte(color.G);
        Rgb[3 * pixel + 2] = ToByte(color.B);
    }

    internal static byte ToByte(float v) => (byte)(Math.Clamp(v, 0, 1) * 255 + 0.5f);
}
