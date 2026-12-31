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
    private int tops, relief;
    private (int Texture, Palette Palette)? inks;
    private (int Width, int Height, int Channels) loaded;
    private BarShape shape;

    /// <summary>Takes over a state, which can then be drawn any number of times in this shape. Both sides must be powers of two.</summary>
    /// <param name="shown">[channel][y][x], see <see cref="SimulationModel.Show"/>.</param>
    public void Load(float[] shown, int channels, int width, int height, Palette palette, BarShape shape)
    {
        if (loaded != (width, height, channels)) Allocate(width, height, channels);
        this.shape = shape;
        int cells = width * height;
        if (shape == BarShape.Smooth)
            shown = [.. Enumerable.Range(0, channels).SelectMany(c => Smoothed(shown[(c * cells)..((c + 1) * cells)], width, height))];
        for (int t = 0; t * ChannelsPerTexture < channels; t++)
        {
            int first = t * ChannelsPerTexture;
            var values = new Half[cells * ChannelsPerTexture];
            Parallel.For(0, height, y =>
            {
                for (int i = y * width; i < (y + 1) * width; i++)
                    for (int c = 0; c < ChannelsPerTexture && first + c < channels; c++)
                        values[i * ChannelsPerTexture + c] = (Half)(shown[(first + c) * cells + i] / palette.Full);
            });
            GL.TextureSubImage2D(textures[t], 0, 0, 0, width, height, PixelFormat.Rgba, PixelType.HalfFloat, values);
            GL.GenerateTextureMipmap(textures[t]);
        }

        // Channels in the same cell do not simply add up, so that a full cell stays the highest there is.
        var top = new float[cells];
        Parallel.For(0, height, y =>
        {
            for (int i = y * width; i < (y + 1) * width; i++)
            {
                float missing = 1;
                for (int c = 0; c < channels; c++) missing *= 1 - Math.Clamp(shown[c * cells + i] / palette.Full, 0, 1);
                top[i] = 1 - missing;
            }
        });
        if (shape == BarShape.Smooth)
        {
            GL.TextureSubImage2D(relief, 0, 0, 0, width, height, PixelFormat.Red, PixelType.Float, top);
            top = Widened(top, width, height);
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
    /// <param name="shutter">Where the camera is when its shutter opens and closes; its motion in between blurs the picture. Needs several samples.</param>
    public Image Draw(Camera camera, BarLook look, double wide, int width, int height, (Camera Opens, Camera Closes)? shutter = null)
    {
        if (inks is not { } ink) throw new InvalidOperationException("no state is loaded");
        if (look.Shape != shape) throw new InvalidOperationException($"the state was loaded for {shape} bars");
        var (worldWidth, worldHeight, channels) = loaded;
        if (!painters.TryGetValue((channels, look.Shape), out var painter))
            painters[(channels, look.Shape)] = painter = new ComputeShader($"bars, {look.Shape}", BarShaders.Paint(channels, look.Shape));
        for (int t = 0; t < 2; t++) GL.BindTextureUnit(t, textures[t]);
        GL.BindTextureUnit(2, tops);
        GL.BindTextureUnit(3, ink.Texture);
        GL.BindTextureUnit(4, relief);

        var (views, at, distance) = Stand(camera);
        string[] names = ["eye", "ahead", "right", "over"];
        for (int i = 0; i < names.Length; i++) painter.Set(names[i], views[i].X, views[i].Y, views[i].Z);
        var (opens, closes) = shutter is { } s ? (Stand(s.Opens).Views, Stand(s.Closes).Views) : (views, views);
        for (int i = 0; i < names.Length; i++) painter.Set(names[i] + "Moves", closes[i].X - opens[i].X, closes[i].Y - opens[i].Y, closes[i].Z - opens[i].Z);
        painter.Set("lens", Lens);
        painter.Set("world", worldWidth, worldHeight);
        painter.Set("levels", int.Log2(Math.Min(worldWidth, worldHeight)));
        painter.Set("high", Math.Max(look.Height, 1e-3));
        painter.Set("haze", Math.Max(distance * 1.5, 0) + 1.3 * Math.Max(worldWidth, worldHeight));
        painter.Set("background", ink.Palette.Background.R, ink.Palette.Background.G, ink.Palette.Background.B);
        painter.Set("light", ink.Palette.HasLightBackground ? 1 : 0);
        painter.Set("middle", at.X, at.Y);
        painter.Set("fog", look.Fog);
        painter.Set("lines", look.Lines);
        painter.Set("ruled", Math.Clamp(3 * views[3].Z, 0, 1));
        painter.Set("focus", distance);
        painter.Set("aperture", look.Blur / 100 * Lens * distance);
        return canvas.Draw(painter, width, height, look.Samples);

        // the place of a camera and its directions ahead, right and up; the place on the plane it looks at, and how far away that is
        (Place[] Views, Place At, double Distance) Stand(Camera camera)
        {
            var at = camera.At ?? new Place(worldWidth / 2.0, worldHeight / 2.0);
            var (sinTurn, cosTurn) = Math.SinCos(camera.Turn * Math.PI / 180);
            var (sinTilt, cosTilt) = Math.SinCos(Math.Clamp(camera.Tilt, camera.Eye == null ? 2 : -90, 90) * Math.PI / 180);
            double distance = wide / 2 / Lens * height / width / camera.Zoom;
            var ahead = new Place(sinTurn * cosTilt, -cosTurn * cosTilt, -sinTilt);
            if (camera.Eye is { } eye)
            {
                distance = Math.Min(eye.Z / Math.Max(sinTilt, 1e-3), Math.Max(worldWidth, worldHeight) / 2.0); // not too far away
                at = new(eye.X + ahead.X * distance, eye.Y + ahead.Y * distance);
            }
            else eye = new(at.X - ahead.X * distance, at.Y - ahead.Y * distance, sinTilt * distance);
            return ([eye, ahead, new(cosTurn, sinTurn), new(sinTurn * sinTilt, -cosTurn * sinTilt, cosTilt)], at, distance);
        }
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
        relief = Texture(SizedInternalFormat.R32f, 1, TextureMinFilter.Linear, TextureMagFilter.Linear);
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
        foreach (int texture in (int[])[.. textures, tops, relief]) if (texture != 0) GL.DeleteTexture(texture);
        Array.Clear(textures);
        (tops, relief, loaded) = (0, 0, default);
    }

    /// <summary>
    /// The mean of every cell and its neighbours, with weights 1 2 1 in both directions. Matter often ends from one cell to the
    /// next, and without this the walls of a smooth surface would show the grid as grooves.
    /// </summary>
    private static float[] Smoothed(float[] values, int width, int height)
    {
        var rows = new float[values.Length];
        var result = new float[values.Length];
        Parallel.For(0, height, y =>
        {
            for (int x = 0, row = y * width; x < width; x++)
                rows[row + x] = 0.5f * values[row + x] + 0.25f * (values[row + ((x - 1) & (width - 1))] + values[row + ((x + 1) & (width - 1))]);
        });
        Parallel.For(0, height, y =>
        {
            int row = y * width, above = ((y - 1) & (height - 1)) * width, below = ((y + 1) & (height - 1)) * width;
            for (int x = 0; x < width; x++) result[row + x] = 0.5f * rows[row + x] + 0.25f * (rows[above + x] + rows[below + x]);
        });
        return result;
    }

    /// <summary>The highest value up to two cells away: so far a cell reaches in a smooth surface.</summary>
    private static float[] Widened(float[] values, int width, int height)
    {
        const int Reach = 2;
        var rows = new float[values.Length];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                float most = 0;
                for (int d = -Reach; d <= Reach; d++) most = Math.Max(most, values[y * width + ((x + d) & (width - 1))]);
                rows[y * width + x] = most;
            }
        });
        var result = new float[values.Length];
        Parallel.For(0, height, y =>
        {
            for (int d = -Reach; d <= Reach; d++)
            {
                int row = ((y + d) & (height - 1)) * width;
                for (int x = 0; x < width; x++) result[y * width + x] = Math.Max(result[y * width + x], rows[row + x]);
            }
        });
        return result;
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
