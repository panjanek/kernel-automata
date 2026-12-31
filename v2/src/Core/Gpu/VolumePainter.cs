using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Draws volumes by following rays through the matter. It is lit by a lamp at the upper left behind the viewer and throws
/// shadows. How it looks otherwise depends on its <see cref="Material"/>, see <see cref="VolumeShaders"/>.
/// </summary>
public sealed class VolumePainter : IDisposable
{
    private const int ChannelsPerTexture = 4;

    // so many box diagonals behind the middle everything has faded
    private const double EndlessReach = 2.5;

    /// <summary>Length of a shadow for a camera among the copies, in shares of the size of the world.</summary>
    private const double ShadowAmongCopies = 0.35;

    // the shadow map has half the resolution
    private const int ShadowShrink = 2;

    private readonly GpuContext gpu;
    private readonly Canvas canvas;
    private readonly Dictionary<(int, Material), ComputeShader> painters = [];
    private readonly Dictionary<int, ComputeShader> shadowers = [];
    private int[] textures = [];
    private int shadow;
    private (Grid Grid, int Channels) loaded;
    private (Palette, Box, double, bool, bool)? shadowOf;
    private (Palette Palette, int Texture)? shades;

    public VolumePainter(GpuContext gpu) => (this.gpu, canvas) = (gpu, new Canvas(gpu));

    /// <summary>Takes over a state, which can then be drawn any number of times.</summary>
    /// <param name="shown">[channel][z][y][x], see <see cref="SimulationModel.Show"/>.</param>
    public void Load(float[] shown, int channels, Grid grid)
    {
        if (loaded != (grid, channels)) Allocate(grid, channels);
        int cells = grid.Cells;
        shown = Smoothed(shown, channels, grid);
        for (int t = 0; t < textures.Length; t++)
        {
            int first = t * ChannelsPerTexture;
            var values = new Half[cells * ChannelsPerTexture];
            Parallel.For(0, grid.Depth, z =>
            {
                for (int i = z * grid.Width * grid.Height; i < (z + 1) * grid.Width * grid.Height; i++)
                    for (int c = 0; c < ChannelsPerTexture && first + c < channels; c++)
                        values[i * ChannelsPerTexture + c] = (Half)shown[(first + c) * cells + i];
            });
            GL.TextureSubImage3D(textures[t], 0, 0, 0, 0, grid.Width, grid.Height, grid.Depth, PixelFormat.Rgba, PixelType.HalfFloat, values);
            GL.GenerateTextureMipmap(textures[t]);
        }
        shadowOf = null;
        GpuContext.CheckErrors();
    }

    public Image Draw(Palette palette, Camera camera, VolumeLook look, int width, int height, Box? part = null)
    {
        if (textures.Length == 0) throw new InvalidOperationException("no state is loaded");
        if (camera.Eye != null && !look.Endless) throw new ArgumentException("a camera inside of a volume needs endless copies");
        var (grid, channels) = loaded;
        var box = part ?? new Box(0, 0, 0, grid.Width, grid.Height, grid.Depth);
        if ((camera.Eye ?? camera.At) is Place at) box = box with { Left = at.X - box.Width / 2, Top = at.Y - box.Height / 2, Front = at.Z - box.Depth / 2 };
        if (!painters.TryGetValue((channels, look.Material), out var painter))
            painters[(channels, look.Material)] = painter = new ComputeShader($"volume, {look.Material}", VolumeShaders.Paint(channels, look.Material));
        if (!shadowers.TryGetValue(channels, out var shadower))
            shadowers[channels] = shadower = new ComputeShader("volume shadow", VolumeShaders.Shadow(channels));
        if (shades?.Palette != palette)
        {
            if (shades != null) GL.DeleteTexture(shades.Value.Texture);
            shades = (palette, Shades(palette));
        }

        // Copies that nobody sees in the fog throw no shadow. A camera among them sees several; there shadows are shorter, or in a
        // crowd without end hardly any light would be left.
        bool crowd = look.Endless && (look.Fog == 0 || camera.Eye != null);
        for (int t = 0; t < textures.Length; t++) GL.BindTextureUnit(t, textures[t]);
        GL.BindTextureUnit(3, shades.Value.Texture);
        if (shadowOf != (palette, box, look.Density, crowd, camera.Eye != null))
        {
            SetScene(shadower, palette, look, box, crowd);
            shadower.Set("most", camera.Eye == null ? 0 : ShadowAmongCopies * Math.Max(box.Width, Math.Max(box.Height, box.Depth)));
            GL.BindImageTexture(0, shadow, 0, true, 0, TextureAccess.WriteOnly, SizedInternalFormat.R16f);
            var (w, h, d) = ShadowSize(grid);
            shadower.Dispatch((w + 3) / 4, (h + 3) / 4, (d + 3) / 4);
            GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit);
            gpu.Finish();
            shadowOf = (palette, box, look.Density, crowd, camera.Eye != null);
        }
        GL.BindTextureUnit(2, shadow);

        SetScene(painter, palette, look, box, crowd);
        var (sinTurn, cosTurn) = Math.SinCos(camera.Turn * Math.PI / 180);
        var (sinTilt, cosTilt) = Math.SinCos(Math.Clamp(camera.Tilt, -90, 90) * Math.PI / 180);
        painter.Set("ahead", sinTurn * cosTilt, sinTilt, cosTurn * cosTilt);
        painter.Set("right", cosTurn, 0, -sinTurn);
        painter.Set("frame", look.Frame && !look.Endless ? 1.0 : 0.0);
        painter.Set("grain", look.Grain);
        double radius = Math.Sqrt(box.Width * box.Width + box.Height * box.Height + box.Depth * box.Depth) / 2;
        // a box is seen from far away through a long lens; among endless copies the camera comes closer instead
        double lens = Math.Tan((look.Endless ? 25 : 14) * Math.PI / 180), distance = radius * 1.05 * Math.Sqrt(1 + 1 / (lens * lens));
        if (camera.Eye != null) distance = 1e-3; // it stands in the middle of the scene and of the fog
        painter.Set("distance", look.Endless ? distance / camera.Zoom : distance);
        painter.Set("lens", look.Endless ? lens : lens / camera.Zoom);
        painter.Set("fog", look.Endless ? look.Fog : 0);
        painter.Set("wires", look.Endless ? 0 : look.Wires / 100 * lens / camera.Zoom * distance);
        painter.Set("aperture", look.Endless ? look.Blur / 100 * lens * distance / camera.Zoom : 0);
        painter.Set("reach", look.Endless ? distance / camera.Zoom + EndlessReach * 2 * radius : 0.0);
        return canvas.Draw(painter, width, height, look.Samples);
    }

    public void Dispose()
    {
        foreach (var shader in painters.Values.Concat(shadowers.Values)) shader.Dispose();
        FreeTextures();
        if (shades != null) GL.DeleteTexture(shades.Value.Texture);
        canvas.Dispose();
    }

    private void SetScene(ComputeShader shader, Palette palette, VolumeLook look, Box box, bool crowd)
    {
        var grid = loaded.Grid;
        double largest = Math.Max(box.Width, Math.Max(box.Height, box.Depth));
        shader.Set("world", grid.Width, grid.Height, grid.Depth);
        shader.Set("corner", box.Left, box.Top, box.Front);
        shader.Set("extent", box.Width, box.Height, box.Depth);
        shader.Set("density", look.Density * 24 / largest); // bodies look the same whatever the resolution
        shader.Set("full", palette.Full);
        shader.Set("background", palette.Background.R, palette.Background.G, palette.Background.B);
        shader.Set("light", palette.HasLightBackground ? 1.0 : 0.0);
        shader.Set("endless", look.Endless ? 1.0 : 0.0);
        shader.Set("alone", crowd ? 0.0 : 1.0);
    }

    /// <summary>One row of colours per channel, from the dark to a glare.</summary>
    private static int Shades(Palette palette)
    {
        const int Rows = 2 * ChannelsPerTexture, Columns = VolumeShaders.ShadeSteps;
        var colors = new float[Rows * Columns * 3];
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                var color = palette.Lit(row, column * VolumeShaders.BrightestShade / (Columns - 1));
                (colors[3 * (row * Columns + column)], colors[3 * (row * Columns + column) + 1], colors[3 * (row * Columns + column) + 2]) = (color.R, color.G, color.B);
            }
        GL.CreateTextures(TextureTarget.Texture2D, 1, out int texture);
        GL.TextureStorage2D(texture, 1, SizedInternalFormat.Rgba16f, Columns, Rows);
        GL.TextureSubImage2D(texture, 0, 0, 0, Columns, Rows, PixelFormat.Rgb, PixelType.Float, colors);
        GL.TextureParameter(texture, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TextureParameter(texture, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TextureParameter(texture, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GpuContext.CheckErrors();
        return texture;
    }

    private void Allocate(Grid grid, int channels)
    {
        FreeTextures();
        textures = new int[(channels + ChannelsPerTexture - 1) / ChannelsPerTexture];
        if (textures.Length > 2) throw new GpuException("pictures of volumes can show 8 channels at most");
        for (int t = 0; t < textures.Length; t++)
            textures[t] = Texture(grid, SizedInternalFormat.Rgba16f, 1 + int.Log2(Math.Min(grid.Width, Math.Min(grid.Height, grid.Depth))), TextureMinFilter.LinearMipmapLinear);
        shadow = Texture(ShadowSize(grid), SizedInternalFormat.R16f, 1, TextureMinFilter.Linear);
        loaded = (grid, channels);

        static int Texture(Grid size, SizedInternalFormat format, int levels, TextureMinFilter filter)
        {
            GL.CreateTextures(TextureTarget.Texture3D, 1, out int texture);
            GL.TextureStorage3D(texture, levels, format, size.Width, size.Height, size.Depth);
            GL.TextureParameter(texture, TextureParameterName.TextureMinFilter, (int)filter);
            GL.TextureParameter(texture, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            foreach (var axis in new[] { TextureParameterName.TextureWrapS, TextureParameterName.TextureWrapT, TextureParameterName.TextureWrapR })
                GL.TextureParameter(texture, axis, (int)TextureWrapMode.Repeat);
            GpuContext.CheckErrors();
            return texture;
        }
    }

    /// <summary>
    /// Averages every cell with its neighbours, with weights 1 2 1 along every axis. Matter often ends from one cell to
    /// the next, and without this a surface would show the grid as a staircase.
    /// </summary>
    private static float[] Smoothed(float[] values, int channels, Grid grid)
    {
        foreach (var (stride, size) in new[] { (1, grid.Width), (grid.Width, grid.Height), (grid.Width * grid.Height, grid.Depth) })
        {
            var (from, to) = (values, new float[values.Length]);
            Parallel.For(0, channels * grid.Depth, layer =>
            {
                int cells = grid.Width * grid.Height;
                for (int i = layer * cells; i < (layer + 1) * cells; i++)
                {
                    int at = i / stride % size;
                    to[i] = 0.5f * from[i] + 0.25f * (from[at == 0 ? i + (size - 1) * stride : i - stride] + from[at == size - 1 ? i - at * stride : i + stride]);
                }
            });
            values = to;
        }
        return values;
    }

    private static Grid ShadowSize(Grid grid) => new(grid.Width / ShadowShrink, grid.Height / ShadowShrink, grid.Depth / ShadowShrink);

    private void FreeTextures()
    {
        foreach (int texture in textures) GL.DeleteTexture(texture);
        if (shadow != 0) GL.DeleteTexture(shadow);
        textures = [];
        shadow = 0;
        loaded = default;
    }
}
