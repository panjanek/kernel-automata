using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using KernelAutomata.Core.Expressions;

namespace KernelAutomata.Core.Recipes;

public static class RecipeFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowOutOfOrderMetadataProperties = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static Recipe Load(string path, IEnumerable<string>? overrides = null) =>
        Parse(File.ReadAllText(path), overrides);

    /// <summary>Reads a recipe, applies "path=value" overrides and validates the result.</summary>
    public static Recipe Parse(string json, IEnumerable<string>? overrides = null)
    {
        Recipe recipe;
        try
        {
            var root = JsonNode.Parse(json, documentOptions: DocumentOptions)
                ?? throw new RecipeException("", "the recipe is empty");
            foreach (string item in overrides ?? [])
                Override(root, item);
            recipe = root.Deserialize<Recipe>(Options)!;
        }
        catch (JsonException e)
        {
            string line = e.LineNumber is long n && e.Path is null or "$" ? $" (line {e.LineNumber + 1})" : "";
            throw new RecipeException(e.Path?.TrimStart('$', '.') ?? "", Shorten(e.Message) + line);
        }

        RecipeValidator.Validate(recipe);
        RejectUselessOverrides(recipe, overrides ?? []);
        return recipe;
    }

    /// <summary>A mistyped "params.kapa=2" would otherwise add a parameter that nothing reads.</summary>
    private static void RejectUselessOverrides(Recipe recipe, IEnumerable<string> overrides)
    {
        const string Prefix = "params.";
        var used = RecipeValidator.UsedNames(recipe);
        foreach (string path in overrides.Select(o => o.Split('=')[0].Trim()).Where(p => p.StartsWith(Prefix)))
        {
            string name = path[Prefix.Length..];
            if (!used.Contains(name))
                throw new RecipeException(path, "no growth formula reads it; "
                    + Suggestions.Unknown("parameter", name, recipe.Params.Keys.Where(used.Contains)));
        }
    }

    public static Recipe Copy(Recipe recipe) => JsonSerializer.Deserialize<Recipe>(ToJson(recipe), Options)!;

    public static string ToJson(Recipe recipe) => JsonSerializer.Serialize(recipe, Options);

    private static void Override(JsonNode root, string assignment)
    {
        int equals = assignment.IndexOf('=');
        if (equals <= 0)
            throw new RecipeException("", $"override '{assignment}' must look like path=value");

        string path = assignment[..equals].Trim(), text = assignment[(equals + 1)..].Trim();
        JsonNode? value;
        try { value = JsonNode.Parse(text); }
        catch (JsonException) { value = JsonValue.Create(text); }

        string[] keys = path.Split('.');
        JsonNode node = root;
        foreach (string key in keys[..^1])
            node = Child(node, key) ?? throw new RecipeException(path, $"there is no '{key}' to override");

        if (node is JsonObject obj)
            obj[keys[^1]] = value;
        else if (node is JsonArray array && int.TryParse(keys[^1], out int index) && index >= 0 && index < array.Count)
            array[index] = value;
        else
            throw new RecipeException(path, $"there is no '{keys[^1]}' to override");
    }

    private static JsonNode? Child(JsonNode node, string key) => node switch
    {
        JsonObject obj => obj[key],
        JsonArray array when int.TryParse(key, out int i) && i >= 0 && i < array.Count => array[i],
        _ => null,
    };

    // System.Text.Json appends the path and position to its messages; they are reported separately here
    private static string Shorten(string message)
    {
        int cut = message.IndexOf(" Path: ", StringComparison.Ordinal);
        return (cut < 0 ? message : message[..cut])
            .Replace("could not be mapped to any .NET member contained in type", "is not a known field of")
            .Replace("KernelAutomata.Core.Recipes.", "");
    }
}
