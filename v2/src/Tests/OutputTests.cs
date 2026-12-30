using KernelAutomata.Core.Model;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using KernelAutomata.Cli;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Tests;

public class OutputTests
{
    private string folder = "";

    [SetUp]
    public void CreateFolder() => folder = Directory.CreateTempSubdirectory("ka-tests-").FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(folder, true);

    [Test]
    public void PngHoldsThePixels()
    {
        byte[] rgb = [.. Enumerable.Range(0, 5 * 3 * 3).Select(i => (byte)(i * 37))];
        string path = Path.Combine(folder, "a.png");
        Png.Write(path, 5, 3, rgb);
        byte[] file = File.ReadAllBytes(path);

        Assert.That(file[^4..], Is.EqualTo(new byte[] { 0xAE, 0x42, 0x60, 0x82 })); // the published checksum of IEND
        int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(33));
        Assert.That(Encoding.ASCII.GetString(file, 37, 4), Is.EqualTo("IDAT"));
        using var zlib = new ZLibStream(new MemoryStream(file, 41, length), CompressionMode.Decompress);
        var lines = new byte[3 * 16];
        zlib.ReadExactly(lines);
        for (int y = 0; y < 3; y++)
            for (int i = 3; i < 15; i++)
                lines[y * 16 + 1 + i] += lines[y * 16 + 1 + i - 3];
        Assert.That(lines.Where((_, i) => i % 16 != 0), Is.EqualTo(rgb));
    }

    [Test]
    public void NpzHasAnAlignedNumpyHeaderAndHalfPrecisionValues()
    {
        string path = Path.Combine(folder, "a.npz");
        Npz.Write(path, [0, 0.5f, 1, 0.25f, 0.125f, 0], 1, new Grid(3, 2));
        using var zip = ZipFile.OpenRead(path);
        using var stream = new MemoryStream();
        using (var entry = zip.GetEntry("state.npy")!.Open()) entry.CopyTo(stream);
        byte[] data = stream.ToArray();
        int header = 10 + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
        Assert.Multiple(() =>
        {
            Assert.That(header % 64, Is.Zero);
            Assert.That(Encoding.ASCII.GetString(data, 10, header - 10), Does.Contain("'shape': (1, 2, 3)").And.EndWith("\n"));
            Assert.That(BinaryPrimitives.ReadHalfLittleEndian(data.AsSpan(header + 2)), Is.EqualTo((Half)0.5));
            Assert.That(data, Has.Length.EqualTo(header + 12));
        });
    }

    [Test]
    public void SavedStateCanBeReadBack()
    {
        string path = Path.Combine(folder, "a.npz");
        float[] state = [.. Enumerable.Range(0, 2 * 3 * 4).Select(i => i / 32f)]; // exact in half precision
        Npz.Write(path, state, 2, new Grid(4, 3));
        var (read, channels, (width, height, _)) = Npz.Read(path);
        Assert.That((channels, width, height), Is.EqualTo((2, 4, 3)));
        Assert.That(read, Is.EqualTo(state));

        File.WriteAllText(path, "something else");
        Assert.That(() => Npz.Read(path), Throws.TypeOf<IOException>().With.Message.Contains("not a saved state"));
    }

    [Test]
    public void ForceRemovesOnlyFilesOfAPreviousRun()
    {
        var run = new RunFolder(folder, false);
        run.WriteSummary(new { ok = true });
        File.WriteAllText(run.Numbered("frames", 1, "png"), "");
        File.WriteAllText(run.PathOf("notes.txt"), "mine");
        Assert.That(() => new RunFolder(folder, false), Throws.TypeOf<UsageException>());

        string creature = Path.Combine(folder, "creatures", "a.json");
        Assert.That(() => RunFolder.Create(folder, "x", true, creature), Throws.TypeOf<UsageException>(), "a source inside");
        Assert.That(() => RunFolder.Create(folder, "x", true, folder), Throws.TypeOf<UsageException>(), "the folder itself");
        Assert.That(() => RunFolder.Create(folder, "x", true, folder + "-other"), Throws.Nothing, "a neighbour with a similar name");
        run.WriteSummary(new { });

        _ = new RunFolder(folder, true);
        Assert.That(Directory.GetFileSystemEntries(folder).Select(Path.GetFileName), Is.EqualTo(new[] { "notes.txt" }));
        Assert.That(() => new RunFolder(folder, true), Throws.TypeOf<UsageException>()); // no longer recognisable as a run
    }

    [Test]
    public void BackgroundWriterReportsFailures()
    {
        var writer = new BackgroundWriter(2);
        writer.Run(() => throw new IOException("disk full"));
        Assert.That(writer.Finish, Throws.TypeOf<IOException>());
    }
}
