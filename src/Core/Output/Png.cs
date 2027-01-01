using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace KernelAutomata.Core.Output;

/// <summary>Writes 8-bit RGB images.</summary>
public static class Png
{
    private static ReadOnlySpan<byte> Magic => [137, 80, 78, 71, 13, 10, 26, 10];

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++)
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    public static void Write(string path, int width, int height, byte[] rgb)
    {
        if (rgb.Length != width * height * 3)
            throw new ArgumentException($"{width} x {height} RGB pixels need {width * height * 3} bytes, got {rgb.Length}");

        using var file = File.Create(path);
        file.Write(Magic);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bits per sample
        header[9] = 2; // RGB
        Chunk(file, "IHDR", header);
        Chunk(file, "IDAT", Compress(width, height, rgb));
        Chunk(file, "IEND", []);
    }

    private static byte[] Compress(int width, int height, byte[] rgb)
    {
        int stride = width * 3;
        var line = new byte[stride + 1];
        line[0] = 1; // "sub" filter: difference to the pixel on the left
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Fastest, true))
            for (int y = 0; y < height; y++)
            {
                var row = rgb.AsSpan(y * stride, stride);
                for (int i = 0; i < stride; i++)
                    line[i + 1] = (byte)(row[i] - (i >= 3 ? row[i - 3] : 0));
                zlib.Write(line);
            }
        return buffer.ToArray();
    }

    private static void Chunk(Stream file, string type, byte[] data)
    {
        byte[] content = [.. Encoding.ASCII.GetBytes(type), .. data];
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(content);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(content));
        file.Write(number);
    }

    private static uint Crc(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
            c = CrcTable[(c ^ b) & 255] ^ (c >> 8);
        return ~c;
    }
}
