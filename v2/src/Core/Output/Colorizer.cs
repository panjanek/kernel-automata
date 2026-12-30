namespace KernelAutomata.Core.Output;

/// <summary>Turns a state into an image by adding up one colour per channel.</summary>
public static class Colorizer
{
    private static readonly (float R, float G, float B)[] Palette =
    [
        (0.20f, 0.95f, 0.65f), // green
        (1.00f, 0.32f, 0.20f), // coral
        (0.30f, 0.45f, 1.00f), // blue
        (1.00f, 0.80f, 0.20f), // yellow
        (0.90f, 0.30f, 0.95f), // violet
        (0.25f, 0.85f, 1.00f), // cyan
        (0.95f, 0.55f, 0.15f), // orange
        (0.75f, 0.75f, 0.80f), // grey
    ];

    public static byte[] ToRgb(float[] state, int channels, int width, int height)
    {
        int cells = width * height;
        var rgb = new byte[cells * 3];
        for (int i = 0; i < cells; i++)
        {
            float r = 0, g = 0, b = 0;
            for (int c = 0; c < channels; c++)
            {
                float faint = 1 - Math.Clamp(state[c * cells + i], 0, 1);
                float v = 1 - faint * faint; // lifts faint structures
                var color = Palette[c % Palette.Length];
                r += v * color.R;
                g += v * color.G;
                b += v * color.B;
            }
            rgb[3 * i] = ToByte(r);
            rgb[3 * i + 1] = ToByte(g);
            rgb[3 * i + 2] = ToByte(b);
        }
        return rgb;
    }

    private static byte ToByte(float v) => (byte)(Math.Min(v, 1) * 255 + 0.5f);
}
