using System.Text.Json;
using System.Text.Json.Nodes;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>Reads what "ka run" has left in a folder.</summary>
public sealed class RunReader
{
    private readonly JsonNode summary;

    public RunReader(string folder)
    {
        Folder = folder;
        if (!IsRun(folder))
            throw new UsageException($"{folder} is not the output of a run (no {RunFolder.Marker})");
        try { summary = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, RunFolder.Marker)))!; }
        catch (JsonException e) { throw new IOException($"{folder}/{RunFolder.Marker} is damaged: {e.Message}", e); }

        string states = Path.Combine(folder, "states");
        States = Directory.Exists(states)
            ? [.. Directory.GetFiles(states, "*.npz").Select(f => (Step: long.TryParse(Path.GetFileNameWithoutExtension(f), out long s) ? s : -1, Path: f))
                .Where(f => f.Step >= 0).OrderBy(f => f.Step)]
            : [];
    }

    public string Folder { get; }

    public string Name => Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)));

    public string Outcome => (string?)summary["outcome"] ?? "unknown";

    public string RecipePath => Path.Combine(Folder, "recipe.json");

    public string[]? Watch => summary["watch"] is JsonArray names ? [.. names.Select(n => (string)n!)] : null;

    /// <summary>Pixels per world unit.</summary>
    public double Scale => (double?)summary["scale"] ?? 1;

    public IReadOnlyList<(long Step, string Path)> States { get; }

    public static bool IsRun(string folder) => File.Exists(Path.Combine(folder, RunFolder.Marker));

    public static Image Thumbnail(string statePath, int limit, Palette palette)
    {
        var (state, channels, width, height) = Npz.Read(statePath);
        return Thumbnail(state, channels, width, height, limit, palette);
    }

    public static Image Thumbnail(float[] state, int channels, int width, int height, int limit, Palette palette)
    {
        var view = View.Thumbnail(width, height, limit);
        return palette.Paint(view.Apply(state, channels, width, height), channels, view.OutputWidth, view.OutputHeight);
    }
}
