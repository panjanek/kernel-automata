using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Search;

/// <param name="Given">Recipes to start from; their own creatures count as known.</param>
/// <param name="RandomChannels">Numbers of channels for recipes made from nothing.</param>
/// <param name="Flow">Recipes made from nothing let matter move instead of grow.</param>
/// <param name="Volume">Searches in worlds with three dimensions. Flat recipes are carried over, see <see cref="Variation.Carry"/>.</param>
/// <param name="Amount">Largest change of a number, see <see cref="Variation.Mutate"/>.</param>
/// <param name="Distance">How different a creature must be from all others, see <see cref="Traits.DistanceTo"/>.</param>
/// <param name="Formulas">Share of the new recipes in which a formula is changed too, see <see cref="Variation.Reform"/>.</param>
/// <param name="Watched">Channels that make up the creatures, the same numbers in all recipes. Default: all.</param>
public sealed record SearchPlan(
    IReadOnlyList<Recipe> Given, IReadOnlyList<int> RandomChannels, long Seed = 1, double Amount = 0.25, double Distance = 1, int Trials = 6, bool Flow = false, bool Volume = false,
    double Formulas = 0, IReadOnlyList<int>? Watched = null);

/// <param name="From">What it was made from: a recipe, another creature or "random".</param>
/// <param name="Known">Comes from an unchanged recipe the search was given.</param>
/// <param name="Spread">See <see cref="TestedCreature.Spread"/>.</param>
/// <param name="Example">Its world at the end of the undisturbed repetition.</param>
public sealed record FoundCreature(string Name, Recipe Recipe, Traits Traits, string From, int Experiment, bool Known, double Spread, BatchResult Example);

/// <param name="Source">given, random, recipe, creature, or carried from a flat world.</param>
/// <param name="Result">How far it got: dead, frozen, flickering, filled, no creature, too large, dies alone, grows, freezes, unstable, known or new.</param>
public sealed record Experiment(int Number, string Source, string From, int Channels, string Result);

/// <summary>
/// Tries many recipes and collects creatures that survive alone and differ from each other. Found creatures become
/// parents of new recipes, so the search moves away from what is known.
/// </summary>
public sealed class CreatureSearch
{
    private const double ExploringTime = 100, ExploringTimeInVolumes = 60;
    private const int GivenStarts = 3; // starting states tried for every unchanged recipe
    private const int CreaturesPerWorld = 2;
    private const double ShareFromCreatures = 0.5, NearlyKnown = 0.7, SameCreature = 0.2;

    private static readonly string[] Ranking =
        ["dead", "frozen", "flickering", "filled", "no creature", "too large", "dies alone", "grows", "freezes", "unstable", "known", "new"];

    private readonly Batch batch;
    private readonly SurvivalTest test;
    private readonly SearchPlan plan;
    private readonly List<FoundCreature> archive = [];
    private readonly List<Experiment> experiments = [];

    public CreatureSearch(Batch batch, SearchPlan plan)
    {
        this.batch = batch;
        this.plan = plan;
        test = new SurvivalTest(batch, plan.Trials);
        Learnable = plan.Volume ? [.. plan.Given.Where(r => r.World.IsVolume)] : plan.Given;
    }

    public IReadOnlyList<FoundCreature> Archive => archive;

    public IReadOnlyList<Experiment> Experiments => experiments;

    /// <summary>The given recipes that have creatures of their own to learn. Flat ones mean nothing in a volume before they are carried over.</summary>
    public IReadOnlyList<Recipe> Learnable { get; }

    /// <summary>
    /// Finds the creatures of some of the given recipes, so that they are not reported as new. Living alone once is
    /// enough here, because being too strict would make known creatures look new later.
    /// </summary>
    /// <returns>False when cancelled; nothing of the round is kept then.</returns>
    public bool LearnGiven(int skip, int count, CancellationToken cancel)
    {
        var trials = Learnable.Skip(skip).Take(count).SelectMany(recipe => Enumerable.Range(1, recipe.Init is CreatureInit ? 1 : GivenStarts).Select(start =>
            new Trial(0, "given", recipe.Name, Resized(recipe), Patch.Of(recipe), start))).Select((t, i) => t with { Number = -1 - i }).ToArray();
        return Try(trials, cancel, known: true);
    }

    /// <summary>Tries the given number of new recipes.</summary>
    /// <returns>False when cancelled; nothing of the round is kept then.</returns>
    public bool Round(int count, CancellationToken cancel)
    {
        int first = experiments.Count + 1;
        return Try([.. Enumerable.Range(first, count).Select(Make)], cancel, known: false);
    }

    /// <summary>Tries some of the given recipes as they are, with their own starts, and makes no new ones.</summary>
    /// <returns>False when cancelled; nothing of the round is kept then.</returns>
    public bool TryGiven(int skip, int count, CancellationToken cancel) =>
        Try([.. plan.Given.Skip(skip).Take(count).Select((recipe, i) => new Trial(skip + i + 1, "given", recipe.Name, recipe, Patch.Of(recipe), null))], cancel, known: false);

    private Trial Make(int number)
    {
        var dice = new Dice(plan.Seed, number);
        var trial = Make(number, dice);
        return plan.Formulas > 0 && dice.Chance(plan.Formulas) ? trial with { Recipe = Variation.Reform(trial.Recipe, dice) } : trial;
    }

    private Trial Make(int number, Dice dice)
    {
        string name = $"experiment-{number}";
        if (archive.Count > 0 && dice.Chance(ShareFromCreatures))
        {
            var parent = dice.Pick(archive);
            return new Trial(number, "creature", parent.Name, Mutated(parent.Recipe), Patch.Of(parent.Recipe), number);
        }
        bool random = plan.RandomChannels.Count > 0 && (plan.Given.Count == 0 || dice.Chance(0.5));
        if (random)
            return new Trial(number, "random", "random", plan.Flow
                ? Variation.RandomFlow(dice.Pick(plan.RandomChannels), dice, name) : Variation.Random(dice.Pick(plan.RandomChannels), dice, name, plan.Volume), null, number);
        var given = dice.Pick(plan.Given);
        if (plan.Volume && !given.World.IsVolume)
        {
            var carried = Variation.Carry(given, dice, name);
            return new Trial(number, "carried", given.Name, dice.Chance(0.5) ? carried : Mutated(carried), null, number);
        }
        return new Trial(number, "recipe", given.Name, Mutated(given), Patch.Of(given), number);

        // sometimes a few numbers change, sometimes nearly all of them
        Recipe Mutated(Recipe parent) => Variation.Mutate(parent, dice, dice.Pick([0.1, 0.3, 1.0]), plan.Amount, name);
    }

    private bool Try(IReadOnlyList<Trial> trials, CancellationToken cancel, bool known)
    {
        var results = trials.ToDictionary(t => t.Number, _ => "dead");
        void Note(Trial trial, string result)
        {
            if (Array.IndexOf(Ranking, result) > Array.IndexOf(Ranking, results[trial.Number])) results[trial.Number] = result;
        }

        // 1. see what grows from noise
        var fromNoise = trials.Where(t => t.Patch == null).ToArray();
        var worlds = batch.RunFor([.. fromNoise.Select(t => new SimulationModel(WithStart(t)))], plan.Volume ? ExploringTimeInVolumes : ExploringTime, plan.Watched, cancel, 0.5);
        var candidates = trials.Where(t => t.Patch != null).Select(t => (Trial: t, Patch: t.Patch!)).ToList();
        if (cancel.IsCancellationRequested) return false;
        for (int i = 0; i < worlds.Length; i++)
        {
            string outcome = Outcome.Classify(worlds[i]!.Metrics);
            Note(fromNoise[i], outcome is "active" ? "no creature" : outcome is "invalid" ? "dead" : outcome);
            if (outcome is "active" or "filled")
                candidates.AddRange(Candidates.Pick(worlds[i]!.Model, worlds[i]!.State, plan.Watched, CreaturesPerWorld).Select(p => (fromNoise[i], p)));
        }

        // 2. let each creature live alone for a while
        int? largest = plan.Volume && !known ? Variation.VolumeSize : null; // twice the size takes ten times as long
        var alone = candidates.Select(c => (c.Trial, Recipe: SurvivalTest.Alone(c.Trial.Recipe, c.Patch, largest: largest))).ToArray();
        foreach (var (trial, _) in alone.Where(a => a.Recipe == null)) Note(trial, "too large");
        alone = [.. alone.Where(a => a.Recipe != null)];
        var settled = test.Settle([.. alone.Select(a => a.Recipe!)], plan.Watched, cancel);
        if (cancel.IsCancellationRequested) return false;
        var promising = new List<(Trial Trial, Patch Patch, Verdict Settled)>();
        for (int i = 0; i < settled.Length; i++)
        {
            var (verdict, patch, traits) = settled[i];
            bool near = !known && traits != null && Nearest(traits) < NearlyKnown * plan.Distance;
            Note(alone[i].Trial, patch == null ? verdict == Verdict.Dies ? "dies alone" : "grows" : verdict == Verdict.Freezes ? "freezes" : near ? "known" : "unstable");
            if (patch != null && verdict != Verdict.Freezes && !near) promising.Add((alone[i].Trial, patch, verdict));
        }

        // 3. one disturbed copy tells most of the weak ones
        int[] blunt = [.. Enumerable.Range(0, plan.Trials).Where(t => !test.IsSharp(t))], sharp = [.. Enumerable.Range(0, plan.Trials).Where(test.IsSharp)];
        int quick = known ? 0 : plan.Volume ? blunt[^1] : 1;
        var once = Repeat([quick]);
        if (cancel.IsCancellationRequested) return false;
        if (known)
        {
            for (int i = 0; i < once.Length; i++)
                if (once[i].Passed && Nearest(once[i].Traits!) > SameCreature)
                    Keep(promising[i].Trial, once[i], known);
            return true;
        }
        once = Promising(once);

        // 4. all repetitions, turned and disturbed; in a volume the sharp copy takes longer than all others together, so it comes last
        var tested = plan.Volume ? Join(once, [.. blunt.Where(t => t != quick)]) : Repeat([.. Enumerable.Range(0, plan.Trials)]);
        if (cancel.IsCancellationRequested) return false;
        if (plan.Volume)
        {
            tested = Join(Promising(tested), sharp);
            if (cancel.IsCancellationRequested) return false;
        }
        for (int i = 0; i < tested.Length; i++)
        {
            if (!tested[i].Passed) continue;
            var (trial, traits) = (promising[i].Trial, tested[i].Traits!);
            // an erratic creature must differ by more than it differs from itself
            bool isNew = plan.Distance == 0 || Nearest(traits) >= Math.Max(plan.Distance, tested[i].Spread);
            Note(trial, isNew ? "new" : "known");
            if (isNew) Keep(trial, tested[i], known);
        }
        experiments.AddRange(trials.Select(t => new Experiment(t.Number, t.Source, t.From, t.Recipe.Channels.Length, results[t.Number])));
        return true;

        TestedCreature[] Repeat(int[] numbers) => test.Repeat([.. promising.Select(p => (p.Trial.Recipe, p.Patch, p.Settled))], plan.Watched, cancel, numbers, largest);

        TestedCreature[] Join(TestedCreature[] before, int[] numbers) =>
            numbers.Length == 0 || cancel.IsCancellationRequested ? before : [.. before.Zip(Repeat(numbers), SurvivalTest.Join)];

        // forgets those that failed or are like a creature we have
        TestedCreature[] Promising(TestedCreature[] creatures)
        {
            var left = creatures.ToList();
            for (int i = left.Count - 1; i >= 0; i--)
            {
                bool near = left[i].Passed && Nearest(left[i].Traits!) < NearlyKnown * plan.Distance;
                if (near) Note(promising[i].Trial, "known");
                if (!near && left[i].Passed) continue;
                promising.RemoveAt(i);
                left.RemoveAt(i);
            }
            return [.. left];
        }
    }

    private void Keep(Trial trial, TestedCreature creature, bool known)
    {
        string name = known ? trial.From : $"{creature.Traits!.Kind}-{trial.Number:D4}";
        while (archive.Any(a => a.Name == name)) name += "b";
        var recipe = creature.Recipe;
        recipe.Name = name;
        recipe.Notes = $"Found by ka search ({trial.Source}: {trial.From}). Survived {plan.Trials} of {plan.Trials} times alone, turned and with every value changed by up to {SurvivalTest.Disturbance:0%}.";
        archive.Add(new FoundCreature(name, recipe, creature.Traits!, trial.From, trial.Number, known, creature.Spread, creature.States[0]));
    }

    private double Nearest(Traits traits) => archive.Count == 0 ? double.MaxValue : archive.Min(a => a.Traits.DistanceTo(traits));

    private static Recipe WithStart(Trial trial)
    {
        if (trial.Start == null) return trial.Recipe;
        var recipe = RecipeFile.Copy(trial.Recipe);
        recipe.Init = Variation.Start(trial.Start.Value, recipe.Flow != null, recipe.World.IsVolume);
        return recipe;
    }

    /// <summary>The unchanged recipe in a world of the size used for the search, or larger when its kernels need it.</summary>
    private static Recipe Resized(Recipe recipe)
    {
        var copy = RecipeFile.Copy(recipe);
        int size = recipe.World.IsVolume ? Variation.VolumeSize : Variation.WorldSize;
        while (size <= 2 * RecipeValidator.ReachOf(recipe)) size *= 2;
        copy.World.Size = [.. recipe.World.Size.Select(_ => size)];
        return copy;
    }

    /// <param name="Patch">The creature it starts with; without one it starts from noise.</param>
    /// <param name="Start">Seed of the noise; null for the start of the recipe itself.</param>
    private sealed record Trial(int Number, string Source, string From, Recipe Recipe, Patch? Patch, long? Start);
}
