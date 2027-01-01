using System.Runtime.InteropServices;
using KernelAutomata.Core.Output;
using OpenTK.Graphics.OpenGL4;

namespace KernelAutomata.Core.Gpu;

/// <summary>A picture that a shader fills pixel by pixel, in tiles, because the driver gives up on a very long dispatch.</summary>
internal sealed class Canvas(GpuContext gpu) : IDisposable
{
    private const int Group = 8, Slot = 4;

    private StorageBuffer? pixels;
    private int length;

    /// <summary>
    /// Goes in front of the main function vec3 look(vec2 at), where at is a place in the picture in pixels. Several rays per
    /// pixel are spread evenly and averaged.
    /// </summary>
    public const string Header = """
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(std430, binding = 4) writeonly buffer PictureBuffer { uint P[]; };
        uniform vec2 size, tile;
        uniform float samples;
        // where in the round opening of the lens this ray starts, in shares of its radius
        vec2 opening;
        // when it starts while the shutter is open, from -0.5 to 0.5
        float moment;
        """;

    public const string Main = """
        const float SAME = 0.02;
        void main() {
            ivec2 pixel = ivec2(tile) + ivec2(gl_GlobalInvocationID.xy);
            if (pixel.x >= int(size.x) || pixel.y >= int(size.y)) return;
            int n = int(samples), count = n * n, stride = n % 7 == 0 ? 9 : n == 3 ? 2 : 7, used = 0; // the stride spreads the first rays over the pixel
            int later = n == 3 ? 4 : n == 6 ? 11 : max(count / 3, 1); // the first four rays start when the shutter opens, closes and in between
            vec3 sum = vec3(0.0), low = vec3(1.0), high = vec3(0.0);
            for (; used < count; used++) {
                // where the first four rays agree, more would not change anything
                if (used == 4 && all(lessThan(high - low, vec3(SAME)))) break;
                int i = n > 2 ? used * stride % count : used;
                // rows and columns are a little shifted against each other, so that edges get more steps
                vec2 grid = vec2(i % n, i / n), shift = (grid + (grid.yx + 0.5) / float(n)) / float(n);
                opening = sqrt(float(i) / float(count)) * vec2(cos(2.39996 * float(i)), sin(2.39996 * float(i)));
                moment = (float(used * later % count) + 0.5) / float(count) - 0.5;
                vec3 seen = clamp(look(vec2(pixel) + shift), 0.0, 1.0);
                sum += seen;
                low = min(low, seen);
                high = max(high, seen);
            }
            P[pixel.y * int(size.x) + pixel.x] = packUnorm4x8(vec4(sum / float(used), 1.0));
        }
        """;

    public Image Draw(ComputeShader shader, int width, int height, int samples)
    {
        if (pixels == null || length < width * height)
        {
            pixels?.Dispose();
            pixels = new StorageBuffer(gpu, "the picture", width * height);
            length = width * height;
        }
        pixels.Bind(Slot);
        shader.Set("size", width, height);
        shader.Set("samples", samples);
        int side = Math.Max(64, 256 / samples / Group * Group);
        for (int y = 0; y < height; y += side)
            for (int x = 0; x < width; x += side)
            {
                shader.Set("tile", x, y);
                shader.Dispatch((Math.Min(side, width - x) + Group - 1) / Group, (Math.Min(side, height - y) + Group - 1) / Group, 1);
                GL.Flush();
            }
        gpu.Finish();

        var words = new float[width * height];
        pixels.Read(words, 0);
        var bytes = MemoryMarshal.AsBytes(words.AsSpan());
        var rgb = new byte[width * height * 3];
        for (int i = 0; i < width * height; i++) bytes.Slice(4 * i, 3).CopyTo(rgb.AsSpan(3 * i));
        return new Image(width, height, rgb);
    }

    public void Dispose() => pixels?.Dispose();
}
