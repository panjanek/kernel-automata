using System.Globalization;
using System.Runtime.InteropServices;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

/// <summary>
/// Draws volumes by following one ray per pixel through the matter. Matter is lit by a lamp at the upper left behind the
/// viewer, throws shadows, and is brighter where it is seen edge-on, so that skins stay visible around what they contain.
/// </summary>
public sealed class VolumePainter : IDisposable
{
    private const int ChannelsPerTexture = 4, Group = 8;

    // a picture is drawn in tiles, because one very long dispatch would make the driver give up
    private const int TileSize = 256;

    // the shadow map has half the resolution
    private const int ShadowShrink = 2;

    private readonly GpuContext gpu;
    private readonly Dictionary<int, ComputeShader> painters = [];
    private readonly Dictionary<int, ComputeShader> shadowers = [];
    private int[] textures = [];
    private int shadow;
    private (Grid Grid, int Channels) loaded;
    private StorageBuffer? picture;
    private int pictureCells;
    private (Palette, Box, double)? shadowOf;

    public VolumePainter(GpuContext gpu) => this.gpu = gpu;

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
        var (grid, channels) = loaded;
        var box = part ?? new Box(0, 0, 0, grid.Width, grid.Height, grid.Depth);
        if (!painters.TryGetValue(channels, out var painter))
        {
            painters[channels] = painter = new ComputeShader("volume", PaintSource(channels));
            shadowers[channels] = new ComputeShader("volume shadow", ShadowSource(channels));
        }
        if (picture == null || pictureCells < width * height)
        {
            picture?.Dispose();
            picture = new StorageBuffer(gpu, "the picture", width * height);
            pictureCells = width * height;
        }

        for (int t = 0; t < textures.Length; t++) GL.BindTextureUnit(t, textures[t]);
        if (shadowOf != (palette, box, look.Density))
        {
            var shadower = shadowers[channels];
            SetScene(shadower, palette, look, box);
            GL.BindImageTexture(0, shadow, 0, true, 0, TextureAccess.WriteOnly, SizedInternalFormat.R16f);
            var (w, h, d) = ShadowSize(grid);
            shadower.Dispatch((w + 3) / 4, (h + 3) / 4, (d + 3) / 4);
            GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit);
            gpu.Finish();
            shadowOf = (palette, box, look.Density);
        }
        GL.BindTextureUnit(2, shadow);

        SetScene(painter, palette, look, box);
        var (sinTurn, cosTurn) = Math.SinCos(camera.Turn * Math.PI / 180);
        var (sinTilt, cosTilt) = Math.SinCos(Math.Clamp(camera.Tilt, -90, 90) * Math.PI / 180);
        painter.Set("ahead", sinTurn * cosTilt, sinTilt, cosTurn * cosTilt);
        painter.Set("right", cosTurn, 0, -sinTurn);
        painter.Set("zoom", camera.Zoom);
        painter.Set("size", width, height);
        painter.Set("frame", look.Frame ? 1.0 : 0.0);
        picture.Bind(4);
        for (int y = 0; y < height; y += TileSize)
            for (int x = 0; x < width; x += TileSize)
            {
                painter.Set("tile", x, y);
                painter.Dispatch((Math.Min(TileSize, width - x) + Group - 1) / Group, (Math.Min(TileSize, height - y) + Group - 1) / Group, 1);
                GL.Flush();
            }
        gpu.Finish();

        var words = new float[width * height];
        picture.Read(words, 0);
        var pixels = MemoryMarshal.AsBytes(words.AsSpan());
        var rgb = new byte[width * height * 3];
        for (int i = 0; i < width * height; i++) pixels.Slice(4 * i, 3).CopyTo(rgb.AsSpan(3 * i));
        return new Image(width, height, rgb);
    }

    public void Dispose()
    {
        foreach (var shader in painters.Values.Concat(shadowers.Values)) shader.Dispose();
        FreeTextures();
        picture?.Dispose();
    }

    private void SetScene(ComputeShader shader, Palette palette, VolumeLook look, Box box)
    {
        var (grid, channels) = loaded;
        double largest = Math.Max(box.Width, Math.Max(box.Height, box.Depth));
        shader.Set("world", grid.Width, grid.Height, grid.Depth);
        shader.Set("corner", box.Left, box.Top, box.Front);
        shader.Set("extent", box.Width, box.Height, box.Depth);
        shader.Set("density", look.Density * 24 / largest); // bodies look the same whatever the resolution
        shader.Set("full", palette.Full);
        shader.Set("background", palette.Background.R, palette.Background.G, palette.Background.B);
        shader.Set("light", palette.HasLightBackground ? 1.0 : 0.0);
        for (int c = 0; c < channels; c++)
        {
            var color = palette.ColorOf(c);
            shader.Set($"colors[{c}]", color.R, color.G, color.B);
        }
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

    /// <summary>
    /// Lengths are in pixels of the state. matter() gives how much of every channel is there, from 0 to 1 and a little more.
    /// </summary>
    private static string Scene(int channels) => $$"""
        #version 450
        layout(binding = 0) uniform sampler3D first;
        layout(binding = 1) uniform sampler3D second;
        uniform vec3 world, corner, extent, background, colors[{{channels}}];
        uniform float density, full, light;
        const vec3 LAMP = normalize(vec3(-0.45, -0.8, -0.4)); // towards the lamp

        vec4 body(vec3 p, float level) { // colour times amount, and amount
            vec4 a = textureLod(first, p / world, level) / full;
            vec4 sum = vec4(0.0);
        {{string.Concat(Enumerable.Range(0, channels).Select(c => $"    {{ float m = max({(c < 4 ? $"a[{c}]" : $"textureLod(second, p / world, level)[{c - 4}] / full")}, 0.0); sum += vec4(colors[{c}], 1.0) * m; }}\n"))}}
            return sum;
        }
        float amount(vec3 p, float level) { return body(p, level).a; }
        // thin traces around a creature are not part of its body
        float opacity(float m) { return density * smoothstep(0.06, 0.55, m) * (0.35 + m); }

        """;

    private static string ShadowSource(int channels) => Scene(channels) + $$"""
        layout(local_size_x = 4, local_size_y = 4, local_size_z = 4) in;
        layout(binding = 0, r16f) uniform writeonly image3D result;
        void main() {
            ivec3 size = imageSize(result), at = ivec3(gl_GlobalInvocationID);
            if (any(greaterThanEqual(at, size))) return;
            vec3 p = (vec3(at) + 0.5) / vec3(size) * world;
            // matter outside of the drawn box throws no shadow
            vec3 inside = mod(p - corner, world) + corner;
            float passed = 0.0, step = max(1.5, max(extent.x, max(extent.y, extent.z)) / 48.0);
            for (float t = step; t < 40.0 * step; t += step) {
                vec3 q = inside + LAMP * t;
                if (any(lessThan(q, corner)) || any(greaterThan(q, corner + extent))) break;
                passed += opacity(amount(q, 1.0)) * step;
            }
            imageStore(result, at, vec4(exp(-0.55 * passed)));
        }
        """;

    private static string PaintSource(int channels) => Scene(channels) + $$"""
        layout(local_size_x = {{Group}}, local_size_y = {{Group}}) in;
        layout(binding = 2) uniform sampler3D shadows;
        layout(std430, binding = 4) writeonly buffer PictureBuffer { uint P[]; };
        uniform vec3 ahead, right;
        uniform vec2 size, tile;
        uniform float zoom, frame;

        // distance to the nearest edge of the box, for a point on its surface
        float edge(vec3 p) {
            vec3 d = min(p - corner, corner + extent - p);
            float low = min(d.x, min(d.y, d.z)), high = max(d.x, max(d.y, d.z));
            return d.x + d.y + d.z - low - high;
        }

        void main() {
            ivec2 pixel = ivec2(tile) + ivec2(gl_GlobalInvocationID.xy);
            if (pixel.x >= int(size.x) || pixel.y >= int(size.y)) return;
            const float LENS = {{Math.Tan(14 * Math.PI / 180).ToString("0.000000", CultureInfo.InvariantCulture)}}; // half of 28 degrees
            float radius = 0.5 * length(extent), distance = radius * 1.05 * sqrt(1.0 + 1.0 / (LENS * LENS));
            vec3 middle = corner + 0.5 * extent, down = cross(ahead, right), eye = middle - ahead * distance;
            vec2 place = (vec2(pixel) + 0.5 - 0.5 * size) / (0.5 * min(size.x, size.y)) * LENS / zoom;
            vec3 ray = normalize(ahead + place.x * right + place.y * down);
            float blur = 2.0 * LENS / zoom / min(size.x, size.y); // width of a pixel at distance 1

            // a little light in the middle of the background gives depth
            float vignette = dot(place, place) * zoom * zoom / (LENS * LENS);
            vec3 back = light > 0.5 ? background * (1.0 - 0.10 * min(vignette, 2.0)) : background + vec3(0.030, 0.036, 0.050) * exp(-1.2 * vignette);

            vec3 a = (corner - eye) / ray, b = (corner + extent - eye) / ray;
            vec3 low = min(a, b), high = max(a, b);
            float near = max(max(low.x, max(low.y, low.z)), 0.0), far = min(high.x, min(high.y, high.z));
            vec3 color = vec3(0.0);
            float passed = 1.0;
            vec3 line = light > 0.5 ? background * 0.55 : vec3(0.30, 0.34, 0.42);
            if (near < far) {
                float thick = 0.9 * blur;
                float front = frame * 0.55 * (1.0 - smoothstep(0.6 * thick * near, 1.6 * thick * near, edge(eye + ray * near)));
                color = line * front;
                passed = 1.0 - front;
                const float STEP = 0.5;
                int steps = int(min((far - near) / STEP, 2000.0));
                for (int i = 0; i < steps && passed > 0.01; i++) {
                    float t = near + (float(i) + 0.5) * STEP;
                    vec3 p = eye + ray * t;
                    vec4 m = body(p, 0.0);
                    if (m.a < 0.06) continue;
                    float thickness = opacity(m.a) * STEP;
                    vec3 slope = vec3(amount(p + vec3(1, 0, 0), 0.0) - amount(p - vec3(1, 0, 0), 0.0), amount(p + vec3(0, 1, 0), 0.0) - amount(p - vec3(0, 1, 0), 0.0),
                        amount(p + vec3(0, 0, 1), 0.0) - amount(p - vec3(0, 0, 1), 0.0));
                    float steep = length(slope);
                    vec3 normal = steep > 1e-5 ? -slope / steep : -ray;
                    float facing = abs(dot(normal, ray)), surface = clamp(4.0 * steep, 0.0, 1.0);
                    thickness *= 1.0 + 1.5 * surface * (1.0 - facing) * (1.0 - facing); // skins seen edge-on
                    vec3 own = m.rgb / m.a;
                    float lit = texture(shadows, p / world).r, crowded = smoothstep(0.0, 0.9, amount(p, 3.0));
                    float diffuse = mix(0.6, 0.5 + 0.5 * dot(normal, LAMP), surface);
                    float shine = surface * lit * pow(max(dot(normal, normalize(LAMP - ray)), 0.0), 40.0);
                    vec3 seen = own * (0.24 * (1.0 - 0.6 * crowded) + 1.05 * lit * diffuse) + own * 0.25 * pow(1.0 - facing, 3.0) * surface + 0.35 * shine;
                    float share = 1.0 - exp(-thickness);
                    color += passed * share * seen;
                    passed *= 1.0 - share;
                }
                float behind = frame * 0.35 * (1.0 - smoothstep(0.6 * thick * far, 1.6 * thick * far, edge(eye + ray * far)));
                color += passed * behind * line;
                passed *= 1.0 - behind;
            }
            color += passed * back;
            P[pixel.y * int(size.x) + pixel.x] = packUnorm4x8(vec4(color, 1.0));
        }
        """;
}
