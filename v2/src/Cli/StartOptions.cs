using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Cli;

/// <summary>Options that decide what is simulated; shared by all commands that start from a recipe.</summary>
internal sealed record StartOptions(string RecipePath, double Scale, string[] Overrides, string[]? Watch)
{
    public static StartOptions Read(Arguments args, string recipePath)
    {
        string[] overrides = args.All("set");
        if (args.Integer("seed", 0) is long seed)
            overrides = [.. overrides, $"init.seed={seed}"];
        return new StartOptions(recipePath, args.Number("scale") ?? 1, overrides, args.Text("watch")?.Split(','));
    }

    public Recipe Load(params string[] moreOverrides) => File.Exists(RecipePath)
        ? RecipeFile.Load(RecipePath, [.. Overrides, .. moreOverrides])
        : throw new UsageException($"recipe '{RecipePath}' does not exist");

    /// <summary>The channels that make up the creatures, or null for all.</summary>
    public int[]? Watched(Recipe recipe) => Channels(Watch, recipe);

    public static int[]? Channels(string[]? names, Recipe recipe) => names?.Select(name => Array.IndexOf(recipe.Channels, name) is var c and >= 0 ? c
        : throw new UsageException(Suggestions.Unknown("channel", name, recipe.Channels))).ToArray();
}
