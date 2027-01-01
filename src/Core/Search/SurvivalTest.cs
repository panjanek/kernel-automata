using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Search;

/// <summary>
/// The offspring of a single creature up to the moment there are enough to judge; later they only crowd the world.
/// </summary>
/// <param name="Founder">Null when nothing lived long enough to count.</param>
/// <param name="Members">Creatures alive at the time <see cref="Until"/>.</param>
/// <param name="Until">In units of time, like End, the last moment observed.</param>
public sealed record Colony(Creature? Founder, IReadOnlyList<Creature> Members, double Until, double End)
{
    private const int Enough = 4;

    public static Colony Of(BatchResult result)
    {
        double dt = result.Model.Recipe.World.Dt;
        var creatures = result.Tracker.Creatures.Where(c => c.Established).ToArray();
        if (creatures.Length == 0) return new Colony(null, [], 0, 0);
        double end = creatures.Max(c => c.Last.Step) * dt;
        Creature[] At(double time) => [.. creatures.Where(c => c.Sightings[0].Step * dt <= time && c.Last.Step * dt >= time)];
        // their number only rises when one is born
        double until = creatures.Select(c => c.Sightings[0].Step * dt).Order().Where(t => At(t).Length >= Enough).FirstOrDefault(end);
        return new Colony(creatures.MinBy(c => c.Sightings[0].Step), At(until), until, end);
    }
}

public enum Verdict
{
    /// <summary>One creature, about as large as before.</summary>
    Survives,

    /// <summary>Several creatures of about the same size as the first.</summary>
    Divides,

    Dies, Grows, Shrinks, FallsApart,

    /// <summary>Survives, but nothing about it changes any more.</summary>
    Freezes,

    /// <summary>The time step is too long for it.</summary>
    Flickers,

    /// <summary>It lives on, but one of the species it consisted of is gone.</summary>
    LosesSpecies,
}

/// <param name="Recipe">Starts with the creature alone in the middle.</param>
/// <param name="Trials">Verdict of every repetition; empty when it did not get that far.</param>
/// <param name="Settled">What happened when it was alone for the first time.</param>
/// <param name="States">Last state of every repetition.</param>
public sealed record TestedCreature(Recipe Recipe, Verdict Settled, IReadOnlyList<Verdict> Trials, Traits? Traits, IReadOnlyList<BatchResult> States)
{
    /// <summary>Which repetitions they were, in rising order; see <see cref="SurvivalTest.Repeat"/>.</summary>
    public IReadOnlyList<int> Numbers { get; init; } = [];

    /// <summary>Largest difference between two repetitions, which shows how exact the traits are.</summary>
    public double Spread { get; init; }

    /// <summary>It survived every time and always did the same.</summary>
    public bool Passed => Trials.Count > 0 && Trials.All(t => t == Trials[0]) && Trials[0] is Verdict.Survives or Verdict.Divides && Traits != null;
}

/// <summary>
/// Finds out whether a creature is an individual: it must live alone in an empty world, also when it is turned or
/// disturbed, without dissolving or growing without end. Patterns that need their neighbours fail.
/// </summary>
public sealed class SurvivalTest(Batch batch, int trials = 6)
{
    /// <summary>Units of time for getting used to being alone, and for every repetition.</summary>
    public const double SettlingTime = 100, TrialTime = 200;

    /// <summary>Share by which every value is changed at the start of a repetition, except the first.</summary>
    public const double Disturbance = 0.3;

    private const int SmallestWorld = 256, LargestWorld = 1024, SmallestVolume = 64, LargestVolume = 256;
    private const double AngleStep = 67; // no multiple of a right angle, so the pixel grid is met differently every time

    /// <summary>A recipe that starts with one copy of the creature in the middle of an empty world.</summary>
    /// <param name="largest">Largest side of the world in units; default: 1024, and 256 for volumes.</param>
    /// <returns>Null when the creature or its kernels need too large a world.</returns>
    public static Recipe? Alone(Recipe recipe, Patch patch, double angle = 0, double noise = 0, long seed = 1, int? largest = null)
    {
        double extent = Math.Max(Math.Max(patch.Width, patch.Height), patch.Depth) / patch.Scale, reach = RecipeValidator.ReachOf(recipe);
        bool volume = recipe.World.IsVolume;
        int size = volume ? SmallestVolume : SmallestWorld;
        // it must not see itself around the world; volumes keep less distance, because twice the size takes ten times as long
        while (size <= 2 * reach || (volume ? size < 1.25 * extent || size < extent - 2 * Cutout.Margin + reach : size < 2 * extent)) size *= 2;
        if (size > (largest ?? (volume ? LargestVolume : LargestWorld))) return null;
        var copy = RecipeFile.Copy(recipe);
        copy.World.Size = volume ? [size, size, size] : [size, size];
        copy.Init = new CreatureInit
        {
            Seed = seed, Noise = noise, Patch = patch.ToSpec(),
            Places = [new PlaceSpec { X = size / 2, Y = size / 2, Z = volume ? size / 2 : 0, Angle = angle, Axis = volume && angle != 0 ? AxisFor(seed) : null }],
        };
        return copy;
    }

    /// <summary>Directions spread evenly over the sphere.</summary>
    private static double[] AxisFor(long number)
    {
        double z = 1 - 2 * (0.618034 * number % 1), radius = Math.Sqrt(1 - z * z);
        var (sin, cos) = Math.SinCos(2.399963 * number);
        return [.. new[] { radius * cos, radius * sin, z }.Select(v => Math.Round(v, 4))];
    }

    /// <summary>First step: alone for a while. What comes out is cut out again, so remains of the old surroundings are gone.</summary>
    /// <returns>For every recipe the verdict and, unless it failed, the settled creature.</returns>
    public (Verdict Verdict, Patch? Patch, Traits? Traits)[] Settle(IReadOnlyList<Recipe> alone, IReadOnlyList<int>? watched, CancellationToken cancel)
    {
        var results = batch.RunFor([.. alone.Select(r => new SimulationModel(r))], SettlingTime, watched, cancel, 0);
        return [.. results.Select(r =>
        {
            if (r == null) return (Verdict.Dies, null, (Traits?)null);
            var verdict = Judge(r, SettlingTime / 2);
            // whether it changes its size while it gets used to being alone does not matter
            if (verdict is Verdict.Dies || r.Metrics.Occupied > Crowded) return (verdict, null, null);
            var patch = Typical(r, watched);
            return patch == null ? (Verdict.Grows, null, null) : (verdict, patch, Traits.Of(r, SettlingTime / 2));
        })];
    }

    /// <summary>Second step: the same creature several times, turned and disturbed.</summary>
    /// <param name="only">Numbers of the repetitions; 0 is undisturbed, see also <see cref="IsSharp"/>. Default: all.</param>
    /// <param name="largest">See <see cref="Alone"/>; creatures that need more space count as growing.</param>
    public TestedCreature[] Repeat(IReadOnlyList<(Recipe Recipe, Patch Patch, Verdict Settled)> creatures, IReadOnlyList<int>? watched, CancellationToken cancel, int[]? only = null, int? largest = null)
    {
        only ??= [.. Enumerable.Range(0, trials)];
        var starts = creatures.Select(c => Alone(c.Recipe, c.Patch, largest: largest)).ToArray();
        var worlds = starts.SelectMany((start, i) => start == null ? [] : only.Select(t => (Index: i, Model: new SimulationModel(Version(start, i, t), IsSharp(t) ? 2 : 1)))).ToArray();
        var results = batch.RunFor([.. worlds.Select(w => w.Model)], TrialTime, watched, cancel, 0);
        return [.. creatures.Select((c, i) =>
        {
            var mine = results.Where((_, w) => worlds[w].Index == i).ToArray();
            if (mine.Length == 0) return new TestedCreature(c.Recipe, Verdict.Grows, [], null, []);
            if (mine.Contains(null)) return new TestedCreature(starts[i]!, c.Settled, [], null, []);
            return Conclude(starts[i]!, c.Settled, [.. mine.Select(r => Judge(r!, TrialTime / 4))], mine!, only);
        })];

        Recipe Version(Recipe start, int i, int trial)
        {
            if (trial == 0) return start;
            var version = Alone(start, creatures[i].Patch, HasDirection(start) ? 0 : trial * AngleStep, Disturbance, trial)!;
            if (IsSharp(trial) && version.Flow != null) version.World.Dt /= 2;
            return version;
        }
    }

    /// <summary>Puts different repetitions of the same creature together.</summary>
    public static TestedCreature Join(TestedCreature a, TestedCreature b)
    {
        var all = Each(a).Concat(Each(b)).OrderBy(t => t.Number).ToArray();
        return Conclude(a.Recipe, a.Settled, [.. all.Select(t => t.Verdict)], [.. all.Select(t => t.World)], [.. all.Select(t => t.Number)]);

        static IEnumerable<(int Number, Verdict Verdict, BatchResult World)> Each(TestedCreature c) => c.Numbers.Select((n, i) => (n, c.Trials[i], c.States[i]));
    }

    private static TestedCreature Conclude(Recipe recipe, Verdict settled, Verdict[] verdicts, BatchResult[] worlds, int[] numbers)
    {
        var living = worlds.Where((_, t) => verdicts[t] is Verdict.Survives or Verdict.Divides).Select(r => Traits.Of(r, TrialTime / 4)).ToArray();
        return new TestedCreature(recipe, settled, verdicts, living.Length == 0 ? null : Traits.Middle(living), worlds)
        {
            Numbers = numbers,
            Spread = living.SelectMany(a => living.Select(a.DistanceTo)).DefaultIfEmpty().Max(),
        };
    }

    /// <summary>
    /// The last repetition has two pixels per unit, and half the time step when matter moves. Some shapes only live on a coarse grid, for example rings that creep
    /// along because of rounding.
    /// </summary>
    public bool IsSharp(int trial) => trial > 0 && trial == trials - 1;

    private const double Crowded = 0.5, SameSize = 1.5, SameKind = 2.5, StillActivity = 0.02, StillSpeed = 0.05;
    private const double GoneSpecies = 0.01;
    private const double WholeTime = 5; // a creature that is in pieces so soon was never one

    /// <summary>Judges a world that started with a single creature.</summary>
    /// <param name="from">Units of time before the size of the creature counts.</param>
    public static Verdict Judge(BatchResult result, double from) =>
        JudgeShape(result, from) is var verdict && verdict is Verdict.Survives or Verdict.Divides && LostSpecies(result) ? Verdict.LosesSpecies : verdict;

    private static bool LostSpecies(BatchResult result)
    {
        if (result.Model.Recipe.Init is not CreatureInit { Patch.Species: { Length: > 1 } species }) return false;
        string[] names = [.. result.Model.Recipe.Species!.Keys];
        var shown = result.Model.Shown;
        double[] mass = result.Metrics.ChannelMass;
        return species.Any(s => Enumerable.Range(0, shown.Length).Where(c => shown[c].Species == Array.IndexOf(names, s)).Sum(c => mass[c]) < GoneSpecies * mass.Sum());
    }

    private static Verdict JudgeShape(BatchResult result, double from)
    {
        double dt = result.Model.Recipe.World.Dt;
        var colony = Colony.Of(result);
        if (!result.Metrics.IsValid || colony.Founder == null) return Verdict.Dies;
        if (Outcome.Classify(result.Metrics) == Outcome.Flickers) return Verdict.Flickers;
        double Size(IEnumerable<Sighting> sightings) => Metrics.Median(sightings.Select(s => (s.Area, 1.0)));

        double begin = colony.Founder.Sightings[0].Step * dt;
        if (result.Tracker.Creatures.Count(c => c.Established && c.Sightings[0].Step * dt < begin + WholeTime) > 1) return Verdict.FallsApart;

        // before it divided for the first time
        long whole = result.Tracker.Creatures.Where(c => c.Established && c != colony.Founder).Select(c => c.Sightings[0].Step).DefaultIfEmpty(long.MaxValue).Min();
        double original = Size(colony.Founder.Sightings.Where(s => s.Step < whole));
        if (colony.Members.Count >= 2 && colony.Until < colony.End || colony.Members.Count >= 2 && !Crowds(result))
        {
            double typical = Metrics.Median(colony.Members.Select(c => (Size(c.Sightings.Where(s => s.Step * dt <= colony.Until)), 1.0)));
            return typical > original * SameKind || typical < original / SameKind ? Verdict.FallsApart
                : result.Metrics.Activity < StillActivity ? Verdict.Freezes : Verdict.Divides; // spots that build a crystal
        }
        if (Crowds(result)) return Verdict.Grows;
        var alive = result.Tracker.Alive.Where(c => c.Established).ToArray();
        if (alive.Length == 0) return Verdict.Dies;
        if (alive.Length > 1 || result.Tracker.Divisions > 0) return Verdict.FallsApart;

        double middle = (from + colony.End) / 2;
        double change = Size(alive[0].Sightings.Where(s => s.Step * dt > middle)) / Size(alive[0].Sightings.Where(s => s.Step * dt >= from && s.Step * dt <= middle));
        if (change > SameSize) return Verdict.Grows;
        if (change < 1 / SameSize) return Verdict.Shrinks;
        return result.Metrics.Activity < StillActivity && alive[0].MotionOf(dt).Speed < StillSpeed ? Verdict.Freezes : Verdict.Survives;
    }

    private static bool Crowds(BatchResult result) =>
        result.Metrics.Occupied > Crowded || result.Tracker.Alive.Any(c => c.Established && c.Last.Spans);

    /// <summary>Cuts out the creature with the most ordinary size.</summary>
    private static Patch? Typical(BatchResult r, IReadOnlyList<int>? watched)
    {
        var model = r.Model;
        var map = BlobFinder.Find(Metrics.Matter(r.State, model.Structure.Channels, model.Grid.Cells, watched), 0, model.Grid, model.Scale);
        if (map.Blobs.Count == 0) return null;
        double middle = Metrics.Median(r.Tracker.Alive.Where(c => c.Established).Select(c => (c.Last.Area * model.Grid.PixelsPerUnit(model.Scale), 1.0)));
        int index = Enumerable.Range(0, map.Blobs.Count).MinBy(i => Math.Abs(map.Blobs[i].Area - middle));
        return Cutout.Take(model, r.State, map, index);
    }

    /// <summary>Skewed kernels make the world itself lopsided, so a turned creature is a different one.</summary>
    private static bool HasDirection(Recipe recipe) => recipe.Kernels.Values.Any(k => k.Skew is { Amount: > 0 });
}
