using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Output;

/// <summary>
/// Stores a state as a compressed NumPy archive with one half-precision array "state" of shape
/// (channels, height, width), or (channels, depth, height, width) for a volume. In Python: numpy.load(path)["state"].
/// </summary>
public static partial class Npz
{
    private const string EntryName = "state.npy";

    public static void Write(string path, float[] state, int channels, Grid grid)
    {
        if (state.Length != channels * grid.Cells)
            throw new ArgumentException($"expected {channels * grid.Cells} values, got {state.Length}");
        if (!BitConverter.IsLittleEndian)
            throw new PlatformNotSupportedException("state files are little-endian");

        string description = $"{{'descr': '<f2', 'fortran_order': False, 'shape': ({channels}, {(grid.IsFlat ? "" : grid.Depth + ", ")}{grid.Height}, {grid.Width}), }}";
        int padding = 63 - (10 + description.Length) % 64;
        byte[] header = [0x93, .. "NUMPY"u8, 1, 0, .. BitConverter.GetBytes((ushort)(description.Length + padding + 1)),
            .. Encoding.ASCII.GetBytes(description + new string(' ', padding) + "\n")];

        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        using var entry = zip.CreateEntry(EntryName, CompressionLevel.Fastest).Open();
        entry.Write(header);
        entry.Write(MemoryMarshal.AsBytes(state.Select(v => (Half)v).ToArray().AsSpan()));
    }

    /// <summary>Reads a file written by <see cref="Write"/>; values as [channel][z][y][x].</summary>
    public static (float[] State, int Channels, Grid Grid) Read(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            using var entry = (zip.GetEntry(EntryName) ?? throw new InvalidDataException("it has no array called 'state'")).Open();
            using var reader = new BinaryReader(entry);
            reader.ReadBytes(8); // magic and version
            string description = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadUInt16()));
            var shape = Shape().Match(description);
            if (!shape.Success)
                throw new InvalidDataException("it is not a half-precision array of (channels, height, width) or (channels, depth, height, width)");
            int Size(int group) => shape.Groups[group].Success ? int.Parse(shape.Groups[group].Value) : 1;
            var (channels, grid) = (Size(1), new Grid(Size(4), Size(3), Size(2)));
            var values = new Half[channels * grid.Cells];
            entry.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
            return (Array.ConvertAll(values, v => (float)v), channels, grid);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
        {
            throw new IOException($"{path} is not a saved state: {e.Message}", e);
        }
    }

    [GeneratedRegex(@"'<f2', 'fortran_order': False, 'shape': \((\d+), (?:(\d+), )?(\d+), (\d+)\)")]
    private static partial Regex Shape();
}
