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
/// like inks; either way overlapping channels stay visible. A channel has one colour, or a ramp of several from faint to
/// strong.
/// </summary>
public sealed class Palette
{
    /// <summary>Steps from no matter to full matter in the tables.</summary>
    public const int Levels = 1024;

    private const char Then = '>';

    private static readonly Dictionary<string, Palette> Named = new()
    {
        ["neon"] = new("#000000", "#33f2a6", "#ff5233", "#4d73ff", "#ffcc33", "#e64df2", "#40d9ff", "#f28c26", "#bfbfcc"),
        ["ember"] = new("#0a0406", "#ff6a1a", "#c4245c", "#ffd166", "#7a3cff", "#ff8fa3", "#2ec4b6", "#e0a96d", "#d9d0c7"),
        ["ocean"] = new("#020a18", "#1fc8c0", "#3b6cff", "#ff7f6b", "#b8f2e6", "#8e6bff", "#f7d488", "#5fa8d3", "#cfd8dc"),
        ["paper"] = new("#f6f1e5", "#1d3557", "#d1495b", "#2a9d8f", "#edae49", "#6a4c93", "#8a5a44", "#457b9d", "#444444"),
        ["mono"] = new("#000000", "#e8e8e8", "#9a9a9a", "#c4c4c4", "#7a7a7a", "#b0b0b0", "#8c8c8c", "#d6d6d6", "#6a6a6a"),
        ["lava"] = new("#030106", "#3b0f70>#b5367a>#fb7a55>#ffd98c", "#06304a>#12889a>#8fe6cb", "#2c1a00>#a86a00>#ffd04a", "#10244f>#4a7be0>#bcd4ff", "#3a0a2a>#c0307a>#ffb0d8", "#10301a>#4aa84a>#d4f5a8"),
        ["aurora"] = new("#040714", "#0b3d5c>#12a67c>#6ff09a>#d2ffb4", "#2b1055>#8a3ffc>#ff7ad2", "#0a2a6b>#2f7bff>#94d2ff", "#5c2a00>#ff9a3c>#ffe09a", "#3a0a30>#e0409a>#ffc0e0", "#0a3a44>#20c0c8>#b8fff4"),
        ["abyss"] = new("#01040c", "#04265c>#0a6fd6>#2fcdfb>#b4f1ff", "#3a0a3f>#d02a7c>#ff9f85", "#0a3a35>#19b394>#a6f7c4", "#4a2a00>#e6a100>#ffe683", "#241050>#7a50e6>#d0c0ff", "#3a1808>#e0622a>#ffc8a0"),
        ["dusk"] = new("#120b1e", "#4a1c5e>#c93b63>#ff8d52>#ffd894", "#0f3a4f>#2aa3a0>#a4edcb", "#2a2466>#6f6bea>#c4bbff", "#5a1230>#e0507a>#ffbccb", "#3a3208>#b09a2a>#f5e8a0", "#103018>#3f9a58>#bcecb4"),
        ["gold"] = new("#050403", "#3a2408>#a86f1f>#f0bd55>#ffe9ae", "#12222e>#4e7b91>#bcdce8", "#3a1208>#a8452a>#ffab84", "#22261a>#77834f>#d6dfae", "#2a1030>#86508e>#e8c4ec", "#0c2a26>#3a8a7a>#b4e6d6"),
        ["botanic"] = new("#f4efe2", "#a9c29a>#3f8a5f>#1c5a42", "#f0b8a0>#d1553f>#8c2a26", "#f3d489>#cf9320>#8a5a0a", "#a9bfe0>#4865a8>#26357a", "#c9b0dc>#8a55ad>#4a2466", "#9fd0cc>#2f8f8a>#0f4c4a"),
        ["blueprint"] = new("#eef3f8", "#9cc3e6>#2f6db5>#123f86", "#f6c39c>#e0742d>#a33d08", "#b9b2dc>#6a55b0>#3d2a86", "#a8d8c8>#2f9a80>#10695a", "#f0b3c4>#c9456e>#7a1838", "#d9d08a>#a08a1a>#5a4a04"),
    };

    private readonly Color background;
    private readonly Color[][] ramps;
    private readonly bool light;
    private readonly float full = 1;
    private readonly float[][] passed; // per channel: share of red, green, blue left over at every level

    private Palette(string background, params string[] ramps) : this(Parse(background)[0], [.. ramps.Select(Parse)])
    {
    }

    public Palette(Color background, Color[][] ramps)
    {
        this.background = background;
        this.ramps = ramps;
        light = background.R + background.G + background.B > 1.5f;
        passed = [.. ramps.Select(r => light ? Ink(r) : Light(r))];
    }

    private Palette(Palette source, float full)
    {
        (background, ramps, light, passed) = (source.background, source.ramps, source.light, source.passed);
        this.full = full;
    }

    /// <summary>The same colours, but this value gets the full brightness instead of 1.</summary>
    public Palette WithFull(double value) => new(this, (float)value);

    public Color Background => background;

    public bool HasLightBackground => light;

    /// <summary>The value with full brightness.</summary>
    public float Full => full;

    /// <summary>For a level of a channel, the share of red, green and blue of the background that its matter lets through.</summary>
    public ReadOnlySpan<float> PassedBy(int channel) => passed[channel % passed.Length];

    /// <summary>
    /// The colour of a solid body in this much light: 0 in the dark, 1 fully lit, more in a glare. A ramp runs from its first
    /// colour in the shade to its last one in the light.
    /// </summary>
    public Color Lit(int channel, float amount)
    {
        var ramp = ramps[channel % ramps.Length];
        if (ramp.Length == 1) return Color.Black.Towards(ramp[0], amount);
        // on a light background a ramp begins with the pale colour
        var steps = light ? ramp.Reverse() : ramp;
        const float Dark = 0.22f, Glare = 1.15f;
        var color = Along([.. steps], Math.Clamp((amount - Dark) / (Glare - Dark), 0, 1));
        return amount < Dark ? Color.Black.Towards(color, 0.35f + 0.65f * amount / Dark) : color;
    }

    public static IEnumerable<string> Names => Named.Keys;

    public static Palette Default => Named["neon"];

    public static bool TryGet(string name, out Palette palette) => Named.TryGetValue(name, out palette!);

    /// <summary>Reads one colour, or several from faint to strong like "#301050>#ff6a1a>#fff0c0".</summary>
    public static bool TryParseRamp(string text, out Color[] ramp)
    {
        var parts = text.Split(Then).Select(t => (Ok: Color.TryParse(t, out var c), Color: c)).ToArray();
        ramp = [.. parts.Select(p => p.Color)];
        return parts.All(p => p.Ok);
    }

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

    /// <summary>One colour: from black through it to a brighter tint. A ramp: from black quickly to its first colour, then along it.</summary>
    private static float[] Light(Color[] ramp) => Table(v =>
    {
        float lifted = 1 - (1 - v) * (1 - v); // makes faint structures visible
        return ramp.Length == 1 ? Color.Black.Towards(ramp[0], lifted).Towards(Color.White, 0.3f * v * v * v) : Along([Color.Black, .. ramp], lifted);
    });

    private static float[] Ink(Color[] ramp) => Table(v =>
    {
        float lifted = 1 - (1 - v) * (1 - v);
        var color = Along([Color.White, .. ramp], lifted);
        return new Color(1 - color.R, 1 - color.G, 1 - color.B);
    });

    /// <summary>The colour at a share of the way through evenly spaced colours.</summary>
    private static Color Along(Color[] ramp, float share)
    {
        float at = Math.Clamp(share, 0, 1) * (ramp.Length - 1);
        int index = Math.Min((int)at, ramp.Length - 2);
        return ramp[index].Towards(ramp[index + 1], at - index);
    }

    private static float[] Table(Func<float, Color> covered) =>
        [.. Enumerable.Range(0, Levels).Select(i => covered(i / (Levels - 1f))).SelectMany(c => new[] { 1 - c.R, 1 - c.G, 1 - c.B })];

    private static Color[] Parse(string text) => TryParseRamp(text, out var ramp) ? ramp : throw new ArgumentException($"'{text}' is not a colour");
}
