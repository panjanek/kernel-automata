using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Search;

/// <summary>Makes new recipes, from nothing or from existing ones.</summary>
public static class Variation
{
    /// <summary>World in which new recipes are tried.</summary>
    public const int WorldSize = 256;

    private const double SmallestWidth = 1, SignFlip = 0.02;

    /// <summary>
    /// Every channel sees every channel through up to three rings; growth is a bump, half of the time with decay. All
    /// recipes with the same number of channels have the same structure, so they run side by side.
    /// </summary>
    public static Recipe Random(int channels, Dice dice, string name)
    {
        string[] names = [.. Enumerable.Range(0, channels).Select(c => ((char)('a' + c)).ToString())];
        var recipe = new Recipe { Schema = Recipe.CurrentSchema, Name = name, Channels = names, World = new WorldSpec { Size = [WorldSize, WorldSize], Dt = 0.1 } };
        foreach (string to in names)
        {
            foreach (string from in names)
                recipe.Kernels[$"{to}_from_{from}"] = new KernelSpec
                {
                    Rings = [.. Enumerable.Range(0, 1 + (int)(3 * dice.Next())).Select(i => new RingSpec
                    {
                        R = Rounded(dice.Between(2, 18)), Width = Rounded(dice.Between(1.2, 4)), Weight = i == 0 ? 1 : Rounded(dice.Between(-1, 1)),
                    })],
                };
            recipe.Potentials["u_" + to] = [.. names.Select(from => new TermSpec
            {
                // a quarter of the channels do not see each other
                Kernel = $"{to}_from_{from}", From = from, Weight = from == to ? 1 : dice.Chance(0.25) ? 0 : Rounded(dice.Between(-0.8, 0.8)),
            })];
            double mu = dice.Between(0.05, 0.35);
            recipe.Params["mu_" + to] = Rounded(mu);
            recipe.Params["sigma_" + to] = Rounded(mu * dice.Between(0.08, 0.4));
            recipe.Params["decay_" + to] = dice.Chance(0.5) ? 0 : Rounded(dice.Between(0, 0.15));
            recipe.Growth[to] = $"bump(u_{to}, mu_{to}, sigma_{to}) - decay_{to}*{to}";
        }
        return recipe;
    }

    /// <summary>
    /// The same for matter that moves: every channel likes one density of its surroundings best, is attracted or repelled
    /// by the other channels, and avoids places that are crowded. Attraction need not be mutual, which is what makes
    /// creatures move. Nothing grows or decays.
    /// </summary>
    public static Recipe RandomFlow(int channels, Dice dice, string name)
    {
        string[] names = [.. Enumerable.Range(0, channels).Select(c => ((char)('a' + c)).ToString())];
        var recipe = new Recipe
        {
            Schema = Recipe.CurrentSchema, Name = name, Channels = names, World = new WorldSpec { Size = [WorldSize, WorldSize], Dt = 0.1 },
            Flow = new FlowSpec { Spread = Rounded(dice.Between(0.1, 0.8)) },
        };
        recipe.Kernels["here"] = new KernelSpec { Rings = [new RingSpec { R = 0, Width = 1.5 }] };
        recipe.Potentials["dense"] = [.. names.Select(from => new TermSpec { Kernel = "here", From = from })];
        foreach (string to in names)
        {
            foreach (string from in names)
                recipe.Kernels[$"{to}_from_{from}"] = new KernelSpec
                {
                    Rings = [.. Enumerable.Range(0, 1 + (int)(2 * dice.Next())).Select(i => new RingSpec
                    {
                        R = Rounded(dice.Between(1, 14)), Width = Rounded(dice.Between(1.5, 4)), Weight = i == 0 ? 1 : Rounded(dice.Between(-1, 1)),
                    })],
                };
            recipe.Potentials["u_" + to] = [new TermSpec { Kernel = $"{to}_from_{to}", From = to }];
            double mu = dice.Between(0.05, 0.6);
            recipe.Params["pull_" + to] = Rounded(dice.Between(2, 15));
            recipe.Params["mu_" + to] = Rounded(mu);
            recipe.Params["sigma_" + to] = Rounded(mu * dice.Between(0.2, 0.7));
            recipe.Params["crowd_" + to] = Rounded(dice.Between(0.5, 3));
            string others = "";
            if (channels > 1)
            {
                recipe.Potentials["to_" + to] = [.. names.Where(from => from != to).Select(from => new TermSpec
                {
                    Kernel = $"{to}_from_{from}", From = from, Weight = Rounded(5 * Math.Pow(20, dice.Next()) * (dice.Chance(0.5) ? 1 : -1)), // 5 to 100
                })];
                others = $" + to_{to}";
            }
            recipe.Flow.Attraction[to] = $"pull_{to}*gauss(u_{to}, mu_{to}, sigma_{to}){others} - crowd_{to}*dense^2";
        }
        return recipe;
    }

    /// <summary>A copy with some numbers changed. The structure stays the same.</summary>
    /// <param name="share">How many of the numbers change, 0 to 1.</param>
    /// <param name="amount">Largest change: 0.25 is a factor between 0.78 and 1.28.</param>
    public static Recipe Mutate(Recipe parent, Dice dice, double share, double amount, string name)
    {
        var recipe = RecipeFile.Copy(parent);
        recipe.Name = name;
        recipe.World.Size = [WorldSize, WorldSize];
        double limit = WorldSize / 2.0 - 1;

        foreach (var kernel in recipe.Kernels.Values)
        {
            foreach (var ring in kernel.Rings ?? [])
            {
                double wider = Factor();
                ring.R = Rounded(ring.R * wider);
                if (ring.Cutoff != null) ring.Cutoff = Rounded(Math.Min(limit, ring.Cutoff.Value * wider));
                ring.Width = Rounded(Math.Max(SmallestWidth, ring.Width * Factor()));
                ring.Weight = Rounded(ring.Weight * Factor() * Sign());
                ring.InnerSlope = Rounded(ring.InnerSlope * Factor());
                ring.OuterSlope = Rounded(ring.OuterSlope * Factor());
                if (ring.EffectiveCutoff > limit) ring.Cutoff = limit;
            }
        }
        foreach (var term in recipe.Potentials.Values.SelectMany(p => p))
            term.Weight = Rounded(term.Weight * Factor() * Sign());
        foreach (string param in recipe.Params.Keys.ToArray())
            recipe.Params[param] = Rounded(recipe.Params[param] * Factor());
        if (recipe.Flow != null) recipe.Flow.Spread = Rounded(recipe.Flow.Spread * Factor());
        foreach (var species in recipe.Species?.Values ?? Enumerable.Empty<Dictionary<string, double>>())
            foreach (string param in species.Keys.ToArray())
                species[param] = Rounded(species[param] * Factor());
        return recipe;

        double Factor() => dice.Chance(share) ? Math.Exp(amount * dice.Between(-1, 1)) : 1;
        double Sign() => dice.Chance(SignFlip) ? -1 : 1;
    }

    /// <summary>A few discs of noise, as a start in which something may grow. Smaller ones when matter cannot grow or vanish.</summary>
    public static InitSpec Start(long seed, bool flow) =>
        new PatchesInit { Seed = seed, Count = flow ? 10 : 5, Radius = flow ? [6, 16] : [14, 40], Grain = [1, 5] };

    // short numbers keep recipes readable; the tested recipe has the same short numbers
    private static double Rounded(double value) => double.Parse(value.ToString("G5", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
}
