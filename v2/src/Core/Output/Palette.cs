using System.Globalization;

namespace KernelAutomata.Core.Output;

/// <summary>Red, green and blue from 0 to 1.</summary>
public readonly record struct Color(float R, float G, float B)
{
    public static readonly Color White = new(1, 1, 1), Black = new(0, 0, 0);

    /// <summary>Reads "#ff8800", "ff8800" or "#f80".</summary>
    public static bool TryParse(string text, out Color color)
    {
        string hex = text.Trim().TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}"));
        bool ok = int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) && hex.Length == 6;
        color = new Color((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        return ok;
    }

    public Color Towards(Color other, float share) =>
        new(R + (other.R - R) * share, G + (other.G - G) * share, B + (other.B - B) * share);
}

/// <summary>
/// Turns states into pictures. On a dark background channels add up like coloured lights, on a light one they cover it
/// like inks; either way overlapping channels stay visible.
/// </summary>
public sealed class Palette
{
    private const int Levels = 1024;

    private static readonly Dictionary<string, Palette> Named = new()
    {
        ["neon"] = new("#000000", "#33f2a6", "#ff5233", "#4d73ff", "#ffcc33", "#e64df2", "#40d9ff", "#f28c26", "#bfbfcc"),
        ["ember"] = new("#0a0406", "#ff6a1a", "#c4245c", "#ffd166", "#7a3cff", "#ff8fa3", "#2ec4b6", "#e0a96d", "#d9d0c7"),
        ["ocean"] = new("#020a18", "#1fc8c0", "#3b6cff", "#ff7f6b", "#b8f2e6", "#8e6bff", "#f7d488", "#5fa8d3", "#cfd8dc"),
        ["paper"] = new("#f6f1e5", "#1d3557", "#d1495b", "#2a9d8f", "#edae49", "#6a4c93", "#8a5a44", "#457b9d", "#444444"),
        ["mono"] = new("#000000", "#e8e8e8", "#9a9a9a", "#c4c4c4", "#7a7a7a", "#b0b0b0", "#8c8c8c", "#d6d6d6", "#6a6a6a"),
    };

    private readonly Color background;
    private readonly Color[] colors;
    private readonly bool light;
    private readonly float full = 1;
    private readonly float[][] passed; // per channel: share of red, green, blue left over at every level

    private Palette(string background, params string[] colors) : this(Parse(background), colors.Select(Parse).ToArray())
    {
    }

    public Palette(Color background, Color[] colors)
    {
        this.background = background;
        this.colors = colors;
        light = background.R + background.G + background.B > 1.5f;
        passed = [.. colors.Select(c => light ? Ink(c) : Light(c))];
    }

    private Palette(Palette source, float full)
    {
        (background, colors, light, passed) = (source.background, source.colors, source.light, source.passed);
        this.full = full;
    }

    /// <summary>The same colours, but this value gets the full brightness instead of 1.</summary>
    public Palette WithFull(double value) => new(this, (float)value);

    public Color Background => background;

    public bool HasLightBackground => light;

    /// <summary>The value with full brightness.</summary>
    public float Full => full;

    public Color ColorOf(int channel) => colors[channel % colors.Length];

    public static IEnumerable<string> Names => Named.Keys;

    public static Palette Default => Named["neon"];

    public static bool TryGet(string name, out Palette palette) => Named.TryGetValue(name, out palette!);

    public Image Paint(float[] state, int channels, int width, int height)
    {
        int cells = width * height;
        var rgb = new byte[cells * 3];
        for (int i = 0; i < cells; i++)
        {
            float r = 1, g = 1, b = 1;
            for (int c = 0; c < channels; c++)
            {
                var table = passed[c % passed.Length];
                int level = 3 * (int)(Math.Clamp(state[c * cells + i] / full, 0, 1) * (Levels - 1) + 0.5f);
                r *= table[level];
                g *= table[level + 1];
                b *= table[level + 2];
            }
            rgb[3 * i] = Image.ToByte(light ? background.R * r : 1 - (1 - background.R) * r);
            rgb[3 * i + 1] = Image.ToByte(light ? background.G * g : 1 - (1 - background.G) * g);
            rgb[3 * i + 2] = Image.ToByte(light ? background.B * b : 1 - (1 - background.B) * b);
        }
        return new Image(width, height, rgb);
    }

    /// <summary>From black through the colour to a brighter tint.</summary>
    private static float[] Light(Color color) => Table(v =>
    {
        float lifted = 1 - (1 - v) * (1 - v); // makes faint structures visible
        return Color.Black.Towards(color, lifted).Towards(Color.White, 0.3f * v * v * v);
    });

    private static float[] Ink(Color color) => Table(v => Color.Black.Towards(new Color(1 - color.R, 1 - color.G, 1 - color.B), 1 - (1 - v) * (1 - v)));

    private static float[] Table(Func<float, Color> covered) =>
        [.. Enumerable.Range(0, Levels).Select(i => covered(i / (Levels - 1f))).SelectMany(c => new[] { 1 - c.R, 1 - c.G, 1 - c.B })];

    private static Color Parse(string text) => Color.TryParse(text, out var c) ? c : throw new ArgumentException($"'{text}' is not a colour");
}
