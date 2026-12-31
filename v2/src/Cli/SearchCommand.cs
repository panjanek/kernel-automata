using System.Diagnostics;
using System.Globalization;
using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;
using KernelAutomata.Core.Search;

namespace KernelAutomata.Cli;

/// <summary>ka search: collects different creatures without supervision.</summary>
public static class SearchCommand
{
    public const string Help = $"""
        ka search [<recipe.json or folder> ...] [options]

          Tries many recipes and keeps creatures that survive alone (see ka isolate) and differ from all others. New
          recipes are changed copies of the given ones and of creatures found so far, or random. Writes
          creatures/*.json, sheet.png, archive.csv and experiments.csv after every round; Ctrl+C keeps all of them.
          Give a creatures folder of an earlier search to continue from there.

          --volume            search in worlds with three dimensions. Flat recipes are carried over: shells instead of
                              rings, and chance looks for growth centres and widths that fit
          --as-given          try the given recipes as they are, with their own starts, and make no new ones
          --random A,B        also recipes from nothing with this many channels (default 1,2,3 if no recipe is given)
          --flow              recipes from nothing let matter move instead of grow
          --count N           recipes to try (default 1000)
          --minutes M         start no new round after this time
          --change C          largest change of a number (default 0.25, which is about a quarter)
          --watch A,B         channels that make up the creatures, in all given recipes at the same places (default all)
          --formulas S        share of the new recipes in which a formula of growth is changed too, not only numbers
                              (0 to 1, default 0)
          --distance D        how different creatures must be; larger keeps fewer, 0 keeps all (default 1)
          --trials N          repetitions of the survival test (default 6)
          --seed N            another seed tries other recipes (default 1)
          --out DIR           output folder (default runs/search-<time>)
          {Pictures.ZoomHelp}, in volumes 48
        {PaletteOption.Help}
          --force             replace an existing search in the output folder
        """;

    private const int RoundSize = 96, VolumeRoundSize = 48, LearnSize = 16, TileSize = 192;

    public static object Run(Arguments args, CancellationToken cancel)
    {
        string[] paths = args.OptionalPositionals();
        int[]? random = args.Text("random")?.Split(',').Select(t => int.TryParse(t, out int n) && n is >= 1 and <= 8 ? n
            : throw new UsageException($"--random must be numbers of channels from 1 to 8, got '{t}'")).ToArray();
        int count = (int)(args.Integer("count", 1) ?? 1000);
        double? minutes = args.Number("minutes");
        double change = args.Number("change") ?? 0.25, distance = args.Number("distance", orZero: true) ?? 1;
        double formulas = args.Number("formulas", orZero: true) ?? 0;
        double? zoom = args.Number("zoom");
        int trials = (int)(args.Integer("trials", 1) ?? 6);
        long seed = args.Integer("seed", 0) ?? 1;
        string[]? watch = args.Text("watch")?.Split(',');
        string? outPath = args.Text("out");
        var palette = PaletteOption.Read(args);
        bool force = args.Flag("force"), asGiven = args.Flag("as-given"), flow = args.Flag("flow"), volume = args.Flag("volume");
        args.RejectUnknown(paths.Length);
        if (formulas > 1) throw new UsageException("--formulas is a share from 0 to 1");
        if (formulas > 0 && (flow || asGiven)) throw new UsageException("--formulas changes formulas of growth in new recipes; it has no meaning with --flow or --as-given");
        if (volume && flow) throw new UsageException("--flow works only in flat worlds so far");
        if (volume && asGiven) throw new UsageException("--as-given takes flat recipes and volumes as they are, so --volume has no meaning");

        var total = Stopwatch.StartNew();
        string[] files = [.. paths.SelectMany(RecipesIn)];
        if (paths.Length > 0 && files.Length == 0) throw new UsageException("there are no recipes in the given folders");
        if (asGiven && files.Length == 0) throw new UsageException("--as-given needs recipes");
        if (asGiven && random != null) throw new UsageException("--as-given makes no new recipes, so --random has no meaning");
        var given = files.Select(f => RecipeFile.Load(f)).ToArray();
        if (!asGiven)
        {
            var fitting = given.Where(g => volume ? g.World.IsVolume || Variation.CanBeCarried(g) : !g.World.IsVolume).ToArray();
            if (fitting.Length < given.Length)
                Console.Error.WriteLine(volume ? $"leaving out {given.Length - fitting.Length} recipes that cannot be carried into a volume: they need rings, no directions, and growth like bump(u, mu, sigma)"
                    : $"leaving out {given.Length - fitting.Length} recipes with three dimensions; --volume searches among them");
            if (files.Length > 0 && fitting.Length == 0) throw new UsageException("no recipes are left");
            given = fitting;
        }
        if (asGiven) count = given.Length;
        if (watch != null && (given.Length == 0 || random != null)) throw new UsageException("--watch needs given recipes, and recipes from nothing have no channels to leave out");
        int[][] watched = [.. given.Select(g => StartOptions.Channels(watch, g)).OfType<int[]>()];
        if (watched.Any(w => !w.SequenceEqual(watched[0]))) throw new UsageException("the channels of --watch must have the same places in all given recipes");
        var plan = new SearchPlan(given, random ?? (given.Length == 0 ? [1, 2, 3] : []), seed, change, distance, trials, flow, volume, formulas, watched.FirstOrDefault());

        using var gpu = new GpuContext();
        using var pictures = new Pictures(gpu, palette, VolumeOptions.Default);
        var folder = RunFolder.Create(outPath, "search", force, files);
        var search = new CreatureSearch(new Batch(gpu, OutputFile.Workers), plan);
        var portraits = new Dictionary<string, Image>();
        Console.Error.WriteLine($"searching among {count} recipes, {given.Length} given, on {gpu.Name}");
        folder.WriteSummary(Summary("running"));

        bool finished = true;
        int roundSize = volume ? VolumeRoundSize : RoundSize;
        for (int learned = 0; !asGiven && finished && learned < search.Learnable.Count; learned += LearnSize)
        {
            finished = search.LearnGiven(learned, LearnSize, cancel);
            if (finished) Console.Error.WriteLine($"{Math.Min(search.Learnable.Count, learned + LearnSize)} of {search.Learnable.Count} given recipes, {search.Archive.Count} known creatures, {total.Elapsed.TotalSeconds:0} s");
        }
        if (finished) Report();
        while (finished && search.Experiments.Count < count && !(total.Elapsed.TotalMinutes >= minutes))
        {
            int next = Math.Min(roundSize, count - search.Experiments.Count);
            finished = asGiven ? search.TryGiven(search.Experiments.Count, next, cancel) : search.Round(next, cancel);
            if (finished) Report();
        }
        var summary = Summary(finished ? "done" : "interrupted");
        folder.WriteSummary(summary);
        return summary;

        object Summary(string outcome) => new
        {
            command = "search",
            ok = true,
            @out = folder.Root,
            outcome,
            experiments = search.Experiments.Count,
            found = search.Archive.Count(a => !a.Known),
            known = search.Archive.Count(a => a.Known),
            kinds = search.Archive.Where(a => !a.Known).GroupBy(a => a.Traits.Kind).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            results = search.Experiments.GroupBy(e => e.Result).OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()),
            plan = new { given = paths, asGiven, random = plan.RandomChannels, flow, volume, watch, seed, change, formulas, distance, trials },
            seconds = Math.Round(total.Elapsed.TotalSeconds, 1),
            gpu = gpu.Name,
            driver = gpu.DriverVersion,
        };

        void Report()
        {
            foreach (var creature in search.Archive.Where(a => !portraits.ContainsKey(a.Name)))
            {
                portraits[creature.Name] = pictures.Portrait(creature.Example, zoom ?? (creature.Example.Model.Grid.IsFlat ? 128 : 48), TileSize);
                if (creature.Known) continue;
                Directory.CreateDirectory(folder.PathOf("creatures"));
                File.WriteAllText(folder.PathOf($"creatures/{creature.Name}.json"), RecipeFile.ToJson(creature.Recipe));
            }
            var found = search.Archive.Where(a => !a.Known).OrderBy(a => a.Traits.Kind).ThenBy(a => a.Experiment).ToArray();
            if (found.Length > 0) Sheet.Compose([.. found.Select(a => (a.Name, portraits[a.Name]))]).Save(folder.PathOf("sheet.png"));
            WriteArchive(folder.PathOf("archive.csv"), search.Archive);
            File.WriteAllLines(folder.PathOf("experiments.csv"),
                ["number,source,from,channels,result", .. search.Experiments.Select(e => $"{e.Number},{e.Source},{Csv.Quote(e.From)},{e.Channels},{e.Result}")]);
            folder.WriteSummary(Summary("running"));
            Console.Error.WriteLine($"{search.Experiments.Count} of {count} recipes, {found.Length} new creatures, {total.Elapsed.TotalSeconds:0} s");
        }
    }

    private static IEnumerable<string> RecipesIn(string path) =>
        Directory.Exists(path) ? Directory.GetFiles(path, "*.json", SearchOption.AllDirectories).Order()
        : File.Exists(path) ? [path] : throw new UsageException($"'{path}' does not exist");

    private static void WriteArchive(string path, IReadOnlyList<FoundCreature> archive)
    {
        string N(double v) => v.ToString("G4", CultureInfo.InvariantCulture);
        File.WriteAllLines(path, ["name,kind,given,from,experiment,channels,speed,straightness,turning,stretch,holes,size,activity,doublings,mix,spread,nearest,nearest_distance",
            .. archive.Select(a =>
            {
                var t = a.Traits;
                var nearest = archive.Where(b => b != a).OrderBy(b => b.Traits.DistanceTo(t)).FirstOrDefault();
                return string.Join(',', Csv.Quote(a.Name), t.Kind, a.Known, Csv.Quote(a.From), a.Known ? "" : a.Experiment, a.Recipe.Channels.Length, N(t.Speed), N(t.Straightness), N(t.Turning),
                    N(t.Stretch), N(t.Holes), N(t.Size), N(t.Activity), N(t.Doublings), string.Join('/', t.Mix.Select(m => m.ToString("0.00", CultureInfo.InvariantCulture))), N(a.Spread),
                    Csv.Quote(nearest?.Name ?? ""), nearest == null ? "" : N(nearest.Traits.DistanceTo(t)));
            })]);
    }
}
