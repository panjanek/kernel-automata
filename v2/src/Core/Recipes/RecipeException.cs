namespace KernelAutomata.Core.Recipes;

/// <summary>A mistake in a recipe, with the place where it was found.</summary>
public sealed class RecipeException(string path, string message)
    : Exception(path.Length == 0 ? message : $"{path}: {message}");
