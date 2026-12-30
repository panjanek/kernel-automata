using System.Text.Json;
using System.Text.Json.Nodes;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Cli;

/// <summary>Reads what "ka run" has left in a folder.</summary>
public sealed class RunReader
{
    private readonly JsonNode summary;
    private readonly Lazy<SimulationModel> model;

    public RunReader(string folder)
    {
        Folder = folder;
        if (!IsRun(folder))
            throw new UsageException($"{folder} is not the output of a run (no {RunFolder.Marker})");
        try { summary = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, RunFolder.Marker)))!; }
        catch (JsonException e) { throw new IOException($"{folder}/{RunFolder.Marker} is damaged: {e.Message}", e); }

        model = new(() => new SimulationModel(RecipeFile.Load(RecipePath), Scale));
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

    public SimulationModel Model => model.Value;

    public IReadOnlyList<(long Step, string Path)> States { get; }

    public static bool IsRun(string folder) => File.Exists(Path.Combine(folder, RunFolder.Marker));

    /// <summary>A saved state as it came from the engine.</summary>
    public float[] Read(string statePath)
    {
        var (state, planes, grid) = Npz.Read(statePath);
        return planes == Model.Structure.Planes && grid == Model.Grid ? state : throw new IOException($"{statePath} does not belong to the recipe in {Folder}");
    }
}
