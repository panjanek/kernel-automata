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

    public IReadOnlyList<(long Step, string Path)> States { get; }

    public static bool IsRun(string folder) => File.Exists(Path.Combine(folder, RunFolder.Marker));

    /// <summary>A saved state for pictures: channels, or species of moving matter.</summary>
    public (float[] State, int Channels, int Width, int Height) ReadShown(string statePath)
    {
        var (state, planes, width, height) = Npz.Read(statePath);
        if (planes != model.Value.Structure.Planes || width != model.Value.Width || height != model.Value.Height)
            throw new IOException($"{statePath} does not belong to the recipe in {Folder}");
        return (model.Value.Show(state), model.Value.Shown.Length, width, height);
    }

    public Image Thumbnail(string statePath, int limit, Palette palette) => Thumbnail(model.Value, Npz.Read(statePath).State, limit, palette);

    public static Image Thumbnail(SimulationModel model, float[] state, int limit, Palette palette)
    {
        var view = View.Thumbnail(model.Width, model.Height, limit);
        int channels = model.Shown.Length;
        return palette.Paint(view.Apply(model.Show(state), channels, model.Width, model.Height), channels, view.OutputWidth, view.OutputHeight);
    }
}
