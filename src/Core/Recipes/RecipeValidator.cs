using System.Text.RegularExpressions;
using KernelAutomata.Core.Expressions;

namespace KernelAutomata.Core.Recipes;

/// <summary>Checks everything that can be checked without choosing a resolution or touching the GPU.</summary>
public static partial class RecipeValidator
{
    public static void Validate(Recipe recipe)
    {
        Require(recipe.Schema == Recipe.CurrentSchema, "schema", $"must be {Recipe.CurrentSchema}, got {recipe.Schema}");
        Require(recipe.Name.Length > 0, "name", "must not be empty");
        Require(recipe.World.Size.Length is 2 or 3 && recipe.World.Size.All(s => s > 0), "world.size", "must be [width, height] or [width, height, depth]");
        Require(recipe.World.Dt is > 0 and <= 1, "world.dt", $"must be above 0 and at most 1, got {recipe.World.Dt}");

        ValidateNames(recipe);
        foreach (var (name, kernel) in recipe.Kernels)
            ValidateKernel($"kernels.{name}", kernel, recipe.World);
        foreach (var (name, terms) in recipe.Potentials)
            ValidatePotential($"potentials.{name}", terms, recipe);
        ValidateSpecies(recipe);
        ValidateFormulas(recipe);
        ValidateInit(recipe);
    }

    /// <summary>What kernels can look at: channels, then signals.</summary>
    public static string[] InputsOf(Recipe recipe) => [.. recipe.Channels, .. recipe.Signals?.Keys ?? Enumerable.Empty<string>()];

    /// <summary>The params that matter takes along, in the order in which species mention them first.</summary>
    public static string[] CarriedBy(Recipe recipe) => [.. (recipe.Species?.Values ?? Enumerable.Empty<Dictionary<string, double>>()).SelectMany(s => s.Keys).Distinct()];

    /// <summary>Number or vector, decided by the kernels a potential uses.</summary>
    public static ValueKind KindOf(Recipe recipe, TermSpec[] terms) =>
        recipe.Kernels[terms[0].Kernel].Angular == 0 ? ValueKind.Scalar : ValueKind.Vector;

    /// <summary>The distance beyond which no kernel sees anything.</summary>
    public static double ReachOf(Recipe recipe) => recipe.Kernels.Values.Max(ReachOf);

    public static double ReachOf(KernelSpec kernel) => kernel.Rings?.Max(r => r.EffectiveCutoff) ?? kernel.Cutoff!.Value;

    private static void ValidateNames(Recipe recipe)
    {
        Require(recipe.Channels.Length is >= 1 and <= 8, "channels", "there must be 1 to 8 channels");
        Require(recipe.Potentials.Count > 0, "potentials", "at least one is needed");

        var seen = new Dictionary<string, string>();
        void Add(string kind, IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                Require(NamePattern().IsMatch(name), kind, $"'{name}' is not a valid name (letters, digits and _ only)");
                Require(!Builtins.All.ContainsKey(name), kind, $"'{name}' is the name of a built-in function");
                Require(seen.TryAdd(name, kind), kind, $"'{name}' is already used in {seen[name]}");
            }
        }

        Add("channels", recipe.Channels);
        Add("signals", recipe.Signals?.Keys ?? Enumerable.Empty<string>());
        Add("potentials", recipe.Potentials.Keys);
        Add("params", recipe.Params.Keys);
        Add("species", CarriedBy(recipe).Except(recipe.Params.Keys));
        foreach (var (name, value) in recipe.Params)
            Require(double.IsFinite(value), $"params.{name}", "must be a finite number");
    }

    private static void ValidateKernel(string path, KernelSpec kernel, WorldSpec world)
    {
        Require(kernel.Rings != null ^ kernel.Profile != null, path, "needs either 'rings' or 'profile'");
        Require(kernel.Angular is >= 0 and <= 8, $"{path}.angular", "must be 0 to 8");
        Require(kernel.Angular <= 1 || !world.IsVolume, $"{path}.angular", "must be 0 or 1 in a world with three dimensions");

        if (kernel.Rings != null)
        {
            Require(kernel.Rings.Length > 0, $"{path}.rings", "at least one ring is needed");
            Require(kernel.Cutoff == null, $"{path}.cutoff", "applies to 'profile'; rings have their own cutoff");
            for (int i = 0; i < kernel.Rings.Length; i++)
            {
                var ring = kernel.Rings[i];
                string at = $"{path}.rings.{i}";
                Require(ring.R >= 0, $"{at}.r", "must not be negative");
                Require(ring.Width > 0, $"{at}.width", "must be above 0");
                Require(ring.InnerSlope > 0, $"{at}.innerSlope", "must be above 0");
                Require(ring.OuterSlope > 0, $"{at}.outerSlope", "must be above 0");
                Require(ring.Cutoff is null or > 0, $"{at}.cutoff", "must be above 0");
            }
        }
        else
        {
            Require(kernel.Cutoff is > 0, $"{path}.cutoff", "is required with 'profile' and must be above 0");
            Parse($"{path}.profile", kernel.Profile!, [KernelRadius]);
        }

        double reach = ReachOf(kernel), limit = world.Size.Min() / 2.0;
        Require(reach < limit, path, $"reaches {reach:0.#} units, but must stay below half the world ({limit:0.#})");

        if (kernel.Skew != null)
        {
            Require(kernel.Angular == 0, $"{path}.skew", "cannot be combined with 'angular'");
            Require(kernel.Skew.Amount is >= 0 and <= 1, $"{path}.skew.amount", "must be 0 to 1");
        }
    }

    private static void ValidatePotential(string path, TermSpec[] terms, Recipe recipe)
    {
        Require(terms.Length > 0, path, "needs at least one term");
        for (int i = 0; i < terms.Length; i++)
        {
            Require(recipe.Kernels.ContainsKey(terms[i].Kernel), $"{path}.{i}.kernel",
                Suggestions.Unknown("kernel", terms[i].Kernel, recipe.Kernels.Keys));
            string[] inputs = InputsOf(recipe);
            Require(inputs.Contains(terms[i].From), $"{path}.{i}.from", Suggestions.Unknown("channel", terms[i].From, inputs));
        }
        int angular = recipe.Kernels[terms[0].Kernel].Angular;
        Require(terms.All(t => recipe.Kernels[t.Kernel].Angular == angular), path,
            "all kernels of one potential must have the same 'angular' value");
    }

    private static void ValidateSpecies(Recipe recipe)
    {
        if (recipe.Species == null) return;
        Require(recipe.Flow != null, "species", "need 'flow', because it is the matter that takes them along");
        Require(recipe.Species.Count is >= 1 and <= 8, "species", "there must be 1 to 8 species");
        string[] carried = CarriedBy(recipe);
        Require(carried.Length <= 16, "species", "matter can carry at most 16 params");
        foreach (var (name, values) in recipe.Species)
        {
            Require(NamePattern().IsMatch(name), "species", $"'{name}' is not a valid name (letters, digits and _ only)");
            foreach (string param in carried)
                Require(values.ContainsKey(param) || recipe.Params.ContainsKey(param), $"species.{name}", $"has no value for '{param}', and neither do params");
            foreach (var (param, value) in values)
                Require(double.IsFinite(value), $"species.{name}.{param}", "must be a finite number");
        }
    }

    private static void ValidateFormulas(Recipe recipe)
    {
        foreach (string name in recipe.Growth.Keys)
            Require(recipe.Channels.Contains(name), "growth", Suggestions.Unknown("channel", name, recipe.Channels));
        if (recipe.Flow is { } flow)
        {
            Require(!recipe.World.IsVolume, "flow", "works only in flat worlds so far");
            Require(flow.Spread is > 0 and <= 100, "flow.spread", $"must be above 0 and at most 100, got {flow.Spread}");
            Require(flow.Attraction.Count > 0, "flow.attraction", "at least one channel must flow");
            foreach (string name in flow.Attraction.Keys)
                Require(recipe.Channels.Contains(name), "flow.attraction", Suggestions.Unknown("channel", name, recipe.Channels));
            Require(flow.Strength == null || recipe.Species != null, "flow.strength", "has no meaning without 'species'");
        }
        foreach (string channel in recipe.Channels)
            Require(recipe.Growth.ContainsKey(channel) || recipe.Flow?.Attraction.ContainsKey(channel) == true, "growth", $"has no formula for channel '{channel}'");
        foreach (var (path, formula, symbols) in Formulas(recipe))
            Require(Parse(path, formula, symbols, recipe.World.IsVolume).Kind == ValueKind.Scalar, path, "must be a number, not a vector; use dot, length, or " + (recipe.World.IsVolume ? "triple" : "cross"));
        foreach (var (path, formula, symbols) in Formulas(recipe).Where(f => f.Path.StartsWith("flow.attraction.")))
            foreach (string channel in Expression.Parse(formula, symbols, recipe.World.IsVolume).UsedNames().Where(n => recipe.Flow!.Attraction.ContainsKey(n)))
                throw new RecipeException(path, $"must not read '{channel}' itself, because that makes matter flicker between neighbouring cells; "
                    + $"look at it through a small kernel instead, such as {{ \"rings\": [ {{ \"r\": 0, \"width\": 1 }} ] }}");
    }

    /// <summary>All formulas of a recipe except kernel profiles, with their place and what they may read.</summary>
    private static IEnumerable<(string Path, string Text, Symbol[] Symbols)> Formulas(Recipe recipe)
    {
        Symbol[] local =
        [
            .. recipe.Channels.Select(c => new Symbol(c, ValueKind.Scalar, c)),
            .. recipe.Params.Keys.Union(CarriedBy(recipe)).Select(p => new Symbol(p, ValueKind.Scalar, p)),
        ];
        Symbol[] all = [.. local, .. recipe.Potentials.Select(p => new Symbol(p.Key, KindOf(recipe, p.Value), p.Key))];
        return
        [
            .. recipe.Growth.Select(f => ($"growth.{f.Key}", f.Value, all)),
            .. (recipe.Signals ?? []).Select(f => ($"signals.{f.Key}", f.Value, local)),
            .. (recipe.Flow?.Attraction ?? []).Select(f => ($"flow.attraction.{f.Key}", f.Value, all)),
            .. recipe.Flow?.Strength is { } strength ? [("flow.strength", strength, all)] : Array.Empty<(string, string, Symbol[])>(),
        ];
    }

    /// <summary>The channels, potentials and parameters that formulas read.</summary>
    public static HashSet<string> UsedNames(Recipe recipe) =>
        Formulas(recipe).SelectMany(f => Expression.Parse(f.Text, f.Symbols, recipe.World.IsVolume).UsedNames()).ToHashSet();

    private static void ValidateInit(Recipe recipe)
    {
        Require(recipe.Init.Species is not { Length: 0 }, "init.species", "at least one is needed");
        foreach (string name in recipe.Init.Species ?? []) Species("init.species", name);
        switch (recipe.Init)
        {
            case NoiseInit noise:
                Range("init.density", noise.Density, 0, 1);
                Range("init.grain", noise.Grain, 1, double.MaxValue);
                Channels(noise.Channels);
                break;
            case PatchesInit patches:
                Require(patches.Count > 0, "init.count", "must be above 0");
                Range("init.radius", patches.Radius, 0, double.MaxValue);
                Range("init.density", patches.Density, 0, 1);
                Range("init.grain", patches.Grain, 1, double.MaxValue);
                Channels(patches.Channels);
                break;
            case CreatureInit creature:
                foreach (var (path, patch) in (creature.Patches ?? []).Select(p => ($"init.patches.{p.Key}", p.Value)).Prepend(("init.patch", creature.Patch)))
                {
                    if (recipe.World.IsVolume)
                        Require(patch.Size.Length == 3 && patch.Size.All(s => s is > 1 and <= 512), path + ".size", "must be [width, height, depth] in pixels in a world with three dimensions");
                    else
                        Require(patch.Size.Length == 2 && patch.Size.All(s => s is > 0 and <= 4096), path + ".size", "must be [width, height] in pixels");
                    Require(patch.Scale > 0, path + ".scale", "must be above 0");
                    Require(patch.Peak is null or > 0, path + ".peak", "must be above 0");
                    Require(patch.Species is not { Length: 0 }, path + ".species", "at least one is needed");
                    foreach (string name in patch.Species ?? []) Species(path + ".species", name);
                    Patch.FromSpec(patch, recipe.Channels.Length, path);
                }
                Require(creature.Noise is >= 0 and <= 1, "init.noise", "must be 0 to 1");
                Require(creature.Places is not { Length: 0 }, "init.places", "at least one is needed");
                foreach (var (place, i) in (creature.Places ?? []).Select((p, i) => (p, i)))
                {
                    Require(place.Creature == null || creature.Patches?.ContainsKey(place.Creature) == true, $"init.places.{i}.creature", $"'{place.Creature}' is not one of init.patches");
                    if (place.Species != null) Species($"init.places.{i}.species", place.Species);
                    Require(place.Axis == null && place.Z == 0 || recipe.World.IsVolume, $"init.places.{i}", "'z' and 'axis' need a world with three dimensions");
                    Require(place.Axis == null || place.Axis.Length == 3 && place.Axis.All(double.IsFinite) && place.Axis.Any(a => a != 0), $"init.places.{i}.axis", "must be a direction [x, y, z]");
                }
                break;
            case SpotsInit spots:
                Require(spots.Spots.Length > 0, "init.spots", "at least one is needed");
                for (int i = 0; i < spots.Spots.Length; i++)
                {
                    Require(spots.Spots[i].Radius > 0, $"init.spots.{i}.radius", "must be above 0");
                    Channels(spots.Spots[i].Values.Keys);
                    if (spots.Spots[i].Species is { } species) Species($"init.spots.{i}.species", species);
                }
                break;
        }

        void Species(string path, string name) =>
            Require(recipe.Species?.ContainsKey(name) == true, path, Suggestions.Unknown("species", name, recipe.Species?.Keys ?? Enumerable.Empty<string>()));

        void Channels(IEnumerable<string>? names)
        {
            foreach (string name in names ?? [])
                Require(recipe.Channels.Contains(name), "init", Suggestions.Unknown("channel", name, recipe.Channels));
        }
    }

    private static void Range(string path, double[] range, double low, double high) =>
        Require(range.Length == 2 && range[0] <= range[1] && range[0] >= low && range[1] <= high, path,
            high == double.MaxValue ? $"must be [from, to], at least {low}" : $"must be [from, to] within {low} to {high}");

    public static readonly Symbol KernelRadius = new("r", ValueKind.Scalar, "r");

    private static Expression Parse(string path, string text, Symbol[] symbols, bool volume = false)
    {
        try { return Expression.Parse(text, symbols, volume); }
        catch (ExpressionException e) { throw new RecipeException(path, e.Message); }
    }

    private static void Require(bool condition, string path, string message)
    {
        if (!condition) throw new RecipeException(path, message);
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex NamePattern();
}
