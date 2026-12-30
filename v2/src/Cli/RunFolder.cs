using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KernelAutomata.Cli;

/// <summary>The output folder of one run or sweep.</summary>
public sealed class RunFolder
{
    public const string Marker = "run.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public RunFolder(string path, bool force)
    {
        Root = path;
        if (Directory.Exists(Root) && Directory.EnumerateFileSystemEntries(Root).Any())
        {
            if (!force)
                throw new UsageException($"{path} is not empty; choose another --out or replace the run with --force");
            if (!File.Exists(PathOf(Marker)))
                throw new UsageException($"{path} does not look like a run folder (no {Marker}), so --force will not touch it");
            RemovePreviousRun();
        }
        Directory.CreateDirectory(Root);
    }

    /// <param name="path">Default: a new folder under "runs" with the name and the time.</param>
    /// <param name="sources">Files and folders the result is made from; replacing the folder must not delete them.</param>
    public static RunFolder Create(string? path, string name, bool force, params string[] sources)
    {
        path ??= Path.Combine("runs", $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}");
        string root = Path.GetFullPath(path);
        foreach (string source in sources)
            if (Path.GetRelativePath(root, Path.GetFullPath(source)) is var inside && !Path.IsPathRooted(inside) && inside != ".." && !inside.StartsWith(".." + Path.DirectorySeparatorChar))
                throw new UsageException($"{source} is inside the output folder {path} and would be deleted; choose another --out");
        return new RunFolder(path, force);
    }

    public string Root { get; }

    public string PathOf(string name) => Path.Combine(Root, name);

    /// <summary>Path of a numbered file such as frames/00001200.png.</summary>
    public string Numbered(string folder, long step, string extension)
    {
        Directory.CreateDirectory(PathOf(folder));
        return Path.Combine(Root, folder, $"{step:D8}.{extension}");
    }

    public void WriteSummary(object summary) =>
        File.WriteAllText(PathOf(Marker), JsonSerializer.Serialize(summary, Json));

    // only what a run creates; anything else in the folder belongs to the user
    private void RemovePreviousRun()
    {
        foreach (string name in new[] { Marker, "recipe.json", "metrics.csv", "creatures.csv", "tracks.csv", "sweep.csv", "creature.json", "archive.csv", "experiments.csv", "sheet.png" })
            File.Delete(PathOf(name));
        foreach (var (folder, extension) in new[] { ("frames", "png"), ("states", "npz"), ("creatures", "json") })
        {
            if (!Directory.Exists(PathOf(folder))) continue;
            foreach (string file in Directory.GetFiles(PathOf(folder), "*." + extension))
                File.Delete(file);
            if (!Directory.EnumerateFileSystemEntries(PathOf(folder)).Any())
                Directory.Delete(PathOf(folder));
        }
    }
}
