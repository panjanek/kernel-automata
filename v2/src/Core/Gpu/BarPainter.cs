using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Draws a flat world as a landscape that repeats up to the horizon: every cell is a bar as high as its value. Straight from
/// above it looks like the flat picture. Bars have the colours of the palette, from faint at the foot to the value at the
/// top, are lit by a lamp at the upper left of the flat picture, throw shadows and are mirrored a little in the floor.
/// </summary>
public sealed class BarPainter(GpuContext gpu) : IDisposable
{
    private const int ChannelsPerTexture = 4;

    // half of 40 degrees from the top to the bottom of the picture
    private static readonly double Lens = Math.Tan(20 * Math.PI / 180);

    private readonly Canvas canvas = new(gpu);
    private readonly Dictionary<(int, BarShape), ComputeShader> painters = [];
    private readonly int[] textures = new int[2];
    private int tops;
    private (int Texture, Palette Palette)? inks;
    private (int Width, int Height, int Channels) loaded;

    /// <summary>Takes over a state, which can then be drawn any number of times. Both sides must be powers of two.</summary>
    /// <param name="shown">[channel][y][x], see <see cref="SimulationModel.Show"/>.</param>
    public void Load(float[] shown, int channels, int width, int height, Palette palette)
    {
        if (loaded != (width, height, channels)) Allocate(width, height, channels);
        int cells = width * height;
        for (int t = 0; t * ChannelsPerTexture < channels; t++)
        {
            var values = new Half[cells * ChannelsPerTexture];
            for (int c = 0; c < ChannelsPerTexture && t * ChannelsPerTexture + c < channels; c++)
                for (int i = 0; i < cells; i++)
                    values[i * ChannelsPerTexture + c] = (Half)(shown[(t * ChannelsPerTexture + c) * cells + i] / palette.Full);
            GL.TextureSubImage2D(textures[t], 0, 0, 0, width, height, PixelFormat.Rgba, PixelType.HalfFloat, values);
            GL.GenerateTextureMipmap(textures[t]);
        }

        // Channels in the same cell do not simply add up, so that a full cell stays the highest there is.
        var top = new float[cells];
        for (int i = 0; i < cells; i++)
        {
            float missing = 1;
            for (int c = 0; c < channels; c++) missing *= 1 - Math.Clamp(shown[c * cells + i] / palette.Full, 0, 1);
            top[i] = 1 - missing;
        }
        // every further level holds the highest of four, so that rays can jump over what is lower than they are
        for (int level = 0, w = width, h = height; ; level++)
        {
            GL.TextureSubImage2D(tops, level, 0, 0, w, h, PixelFormat.Red, PixelType.Float, top);
            if (Math.Min(w, h) == 1) break;
            var (from, wide) = (top, w);
            (w, h) = (w / 2, h / 2);
            top = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = 2 * (y * wide + x);
                    top[y * w + x] = Math.Max(Math.Max(from[i], from[i + 1]), Math.Max(from[i + wide], from[i + wide + 1]));
                }
        }

        if (inks?.Palette != palette)
        {
            if (inks != null) GL.DeleteTexture(inks.Value.Texture);
            inks = (Inks(palette), palette);
        }
        GpuContext.CheckErrors();
    }

    /// <param name="wide">Width of the part of the world that fills the picture from above at zoom 1.</param>
    public Image Draw(Camera camera, BarLook look, double wide, int width, int height)
    {
        if (inks is not { } ink) throw new InvalidOperationException("no state is loaded");
        var (worldWidth, worldHeight, channels) = loaded;
        if (!painters.TryGetValue((channels, look.Shape), out var painter))
            painters[(channels, look.Shape)] = painter = new ComputeShader($"bars, {look.Shape}", BarShaders.Paint(channels, look.Shape));
        for (int t = 0; t < 2; t++) GL.BindTextureUnit(t, textures[t]);
        GL.BindTextureUnit(2, tops);
        GL.BindTextureUnit(3, ink.Texture);

        var at = camera.At ?? new Place(worldWidth / 2.0, worldHeight / 2.0);
        var (sinTurn, cosTurn) = Math.SinCos(camera.Turn * Math.PI / 180);
        var (sinTilt, cosTilt) = Math.SinCos(Math.Clamp(camera.Tilt, 2, 90) * Math.PI / 180);
        double distance = wide / 2 / Lens * height / width / camera.Zoom;
        painter.Set("eye", at.X - sinTurn * cosTilt * distance, at.Y + cosTurn * cosTilt * distance, sinTilt * distance);
        painter.Set("ahead", sinTurn * cosTilt, -cosTurn * cosTilt, -sinTilt);
        painter.Set("right", cosTurn, sinTurn, 0);
        painter.Set("over", sinTurn * sinTilt, -cosTurn * sinTilt, cosTilt);
        painter.Set("lens", Lens);
        painter.Set("world", worldWidth, worldHeight);
        painter.Set("levels", int.Log2(Math.Min(worldWidth, worldHeight)));
        painter.Set("high", Math.Max(look.Height, 1e-3));
        painter.Set("haze", Math.Max(distance * 1.5, 0) + 1.3 * Math.Max(worldWidth, worldHeight));
        painter.Set("background", ink.Palette.Background.R, ink.Palette.Background.G, ink.Palette.Background.B);
        painter.Set("light", ink.Palette.HasLightBackground ? 1 : 0);
        return canvas.Draw(painter, width, height, look.Samples);
    }

    public void Dispose()
    {
        foreach (var painter in painters.Values) painter.Dispose();
        Free();
        if (inks != null) GL.DeleteTexture(inks.Value.Texture);
        canvas.Dispose();
    }

    private void Allocate(int width, int height, int channels)
    {
        if (!int.IsPow2(width) || !int.IsPow2(height)) throw new ArgumentException($"sides must be powers of two, got {width} x {height}");
        if (channels > textures.Length * ChannelsPerTexture) throw new GpuException("bars can show 8 channels at most");
        Free();
        int levels = 1 + int.Log2(Math.Min(width, height));
        for (int t = 0; t < textures.Length; t++)
            textures[t] = Texture(SizedInternalFormat.Rgba16f, levels, TextureMinFilter.LinearMipmapLinear, TextureMagFilter.Linear);
        tops = Texture(SizedInternalFormat.R32f, levels, TextureMinFilter.NearestMipmapNearest, TextureMagFilter.Nearest);
        loaded = (width, height, channels);

        int Texture(SizedInternalFormat format, int count, TextureMinFilter min, TextureMagFilter mag)
        {
            GL.CreateTextures(TextureTarget.Texture2D, 1, out int texture);
            GL.TextureStorage2D(texture, count, format, width, height);
            GL.TextureParameter(texture, TextureParameterName.TextureMinFilter, (int)min);
            GL.TextureParameter(texture, TextureParameterName.TextureMagFilter, (int)mag);
            GL.TextureParameter(texture, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
            GL.TextureParameter(texture, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
            return texture;
        }
    }

    private void Free()
    {
        foreach (int texture in textures.Append(tops)) if (texture != 0) GL.DeleteTexture(texture);
        Array.Clear(textures);
        (tops, loaded) = (0, default);
    }

    /// <summary>What matter lets through of the background, one row per channel, as in flat pictures.</summary>
    private static int Inks(Palette palette)
    {
        const int Rows = 2 * ChannelsPerTexture;
        float[] values = [.. Enumerable.Range(0, Rows).SelectMany(row => palette.PassedBy(row).ToArray())];
        GL.CreateTextures(TextureTarget.Texture2D, 1, out int texture);
        GL.TextureStorage2D(texture, 1, SizedInternalFormat.Rgba16f, Palette.Levels, Rows);
        GL.TextureSubImage2D(texture, 0, 0, 0, Palette.Levels, Rows, PixelFormat.Rgb, PixelType.Float, values);
        GL.TextureParameter(texture, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TextureParameter(texture, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TextureParameter(texture, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        return texture;
    }
}
