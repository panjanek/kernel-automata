using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace KernelAutomata.Core.Output;

/// <summary>
/// Stores a state as a compressed NumPy archive with one half-precision array "state" of shape
/// (channels, height, width). In Python: numpy.load(path)["state"].
/// </summary>
public static class Npz
{
    private const string EntryName = "state.npy";

    public static void Write(string path, float[] state, int channels, int width, int height)
    {
        if (state.Length != channels * width * height)
            throw new ArgumentException($"expected {channels * width * height} values, got {state.Length}");
        if (!BitConverter.IsLittleEndian)
            throw new PlatformNotSupportedException("state files are little-endian");

        string description = $"{{'descr': '<f2', 'fortran_order': False, 'shape': ({channels}, {height}, {width}), }}";
        int padding = 63 - (10 + description.Length) % 64;
        byte[] header = [0x93, .. "NUMPY"u8, 1, 0, .. BitConverter.GetBytes((ushort)(description.Length + padding + 1)),
            .. Encoding.ASCII.GetBytes(description + new string(' ', padding) + "\n")];

        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        using var entry = zip.CreateEntry(EntryName, CompressionLevel.Fastest).Open();
        entry.Write(header);
        entry.Write(MemoryMarshal.AsBytes(state.Select(v => (Half)v).ToArray().AsSpan()));
    }
}
