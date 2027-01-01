using System.Text.RegularExpressions;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Search;

public static partial class Variation
{
    private const int LongestFormula = 300;

    /// <summary>What a formula of growth responds to: bump(x, center, width). Centre and width are params.</summary>
    private sealed record Sense(string Text, string X, string Center, string Width);

    /// <summary>
    /// A copy in which the formula of one channel has changed, not only its numbers: another shape of growth, or one that
    /// a second condition adds to, damps, limits or switches. All new numbers are params, so <see cref="Mutate"/> can
    /// change them later. The copy equals the parent when there is nothing to start from.
    /// </summary>
    public static Recipe Reform(Recipe parent, Dice dice)
    {
        var recipe = RecipeFile.Copy(parent);
        var senses = recipe.Growth.ToDictionary(g => g.Key, g => SensesOf(recipe, g.Value));
        string[] editable = [.. recipe.Growth.Keys.Where(c => senses[c].Length > 0 && recipe.Growth[c].Length < LongestFormula)];
        if (editable.Length == 0 || recipe.Flow != null) return recipe;

        string to = dice.Pick(editable), growth = recipe.Growth[to];
        var own = dice.Pick(senses[to]);
        var other = dice.Pick(senses.Values.SelectMany(s => s).ToArray());
        string channel = dice.Pick(recipe.Channels);
        double center = recipe.Params[own.Center], width = recipe.Params[own.Width];
        recipe.Growth[to] = (int)(10 * dice.Next()) switch
        {
            // the shape of growth
            0 => Replaced($"skewbump({own.X}, {own.Center}, {New(width * dice.Between(0.4, 2))}, {New(width * dice.Between(0.4, 2))})"),
            1 => Replaced($"plateau({own.X}, {New(center - 1.18 * width * dice.Between(0.7, 1.4))}, {New(center + 1.18 * width * dice.Between(0.7, 1.4))}, {New(width * dice.Between(0.05, 0.35))})"),
            2 => $"mix({growth}, 2*(gauss({own.X}, {own.Center}, {own.Width}) - {to}), {New(dice.Between(0.1, 0.9))})",
            // what it responds to
            3 => Replaced($"bump({own.X} + {New(center * dice.Between(-1, 1))}*{channel}, {own.Center}, {own.Width})"),
            4 => Replaced($"bump(({own.X})*(1 + {New(dice.Between(-3, 3))}*({other.X})), {own.Center}, {own.Width})"),
            // a second condition
            5 => $"{growth} + {New(dice.Between(0.05, 0.7) * (dice.Chance(0.5) ? 1 : -1))}*{Gate()}",
            6 => $"({growth})*(1 - {New(dice.Between(0.2, 0.95))}*{Gate()})",
            7 => $"mix({growth}, {Another(0.6, 2)}, {Gate()})",
            8 => $"max({growth}, {Another(0.4, 1)})",
            _ => $"min({growth}, {Another(1, 4)})",
        };
        foreach (string unused in recipe.Params.Keys.Where(p => !IsUsed(recipe, p)).ToArray()) recipe.Params.Remove(unused);
        return recipe;

        string Replaced(string by) => growth.Replace(own.Text, by);

        string Another(double narrow, double wide) => $"bump({other.X}, {New(recipe.Params[other.Center] * dice.Between(0.6, 1.6))}, {New(recipe.Params[other.Width] * dice.Between(narrow, wide))})";

        // 0 to 1: near the best density, above some density, or as much as there is of a channel
        string Gate() => (int)(4 * dice.Next()) switch
        {
            0 => $"gauss({other.X}, {other.Center}, {New(recipe.Params[other.Width] * dice.Between(1, 4))})",
            1 or 2 => $"sigmoid({other.X}, {New(recipe.Params[other.Center] * dice.Between(0.6, 1.8))}, {New(recipe.Params[other.Width] * dice.Between(0.3, 2))})",
            _ => channel,
        };

        string New(double value)
        {
            int number = 1;
            while (recipe.Params.ContainsKey($"p{number}") || IsUsed(recipe, $"p{number}")) number++;
            recipe.Params[$"p{number}"] = Rounded(value);
            return $"p{number}";
        }
    }

    private static Sense[] SensesOf(Recipe recipe, string growth) =>
        [.. Bump().Matches(growth).Where(m => m.Value.StartsWith("bump") && recipe.Params.ContainsKey(m.Groups["center"].Value) && recipe.Params.ContainsKey(m.Groups["width"].Value))
            .Select(m => new Sense(m.Value, m.Groups["x"].Value.Trim(), m.Groups["center"].Value, m.Groups["width"].Value))];

    private static bool IsUsed(Recipe recipe, string name) =>
        recipe.Growth.Values.Concat(recipe.Signals?.Values ?? Enumerable.Empty<string>()).Any(f => Regex.IsMatch(f, $@"\b{name}\b"))
        || recipe.Channels.Contains(name) || recipe.Potentials.ContainsKey(name) || recipe.Species?.Values.Any(s => s.ContainsKey(name)) == true;
}
