using System.Globalization;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>ka render: draws saved states again, as a video or as single pictures.</summary>
public static class RenderCommand
{
    private const string FfmpegVariable = "KA_FFMPEG", VideoExtension = ".mp4";

    public const string Help = $"""
        ka render <run folder> --out FILE.mp4 or DIR [options]

          Draws every saved state of a run (see --states-every) as one frame.

          --from N, --to N    first and last step to draw
          --crop X,Y,W,H      part of the world in world units; may reach across its edges
          --width N           width of the picture in pixels (default: as simulated)
        {PaletteOption.Help}
          --fps N             frames per second (default 30)
          --quality N         0 lossless, 16 default, larger is smaller and worse
          --ffmpeg PATH       default: the variable {FfmpegVariable}, then the search path
          --force             replace an existing video or existing pictures
        """;

    public static object Run(Arguments args, CancellationToken cancel)
    {
        string source = args.Positional(0, "run folder"), output = args.Text("out") ?? throw new UsageException("--out FILE.mp4 or DIR is needed");
        long from = args.Integer("from", 0) ?? 0, to = args.Integer("to", 0) ?? long.MaxValue;
        double[]? crop = args.Text("crop") is string text ? ReadCrop(text) : null;
        int? outputWidth = (int?)args.Integer("width", 16);
        var palette = PaletteOption.Read(args);
        double framesPerSecond = args.Number("fps") ?? 30;
        int quality = (int)(args.Integer("quality", 0) ?? 16);
        if (quality > 51) throw new UsageException("--quality must be 0 to 51");
        string ffmpeg = args.Text("ffmpeg") ?? Environment.GetEnvironmentVariable(FfmpegVariable) ?? "ffmpeg";
        bool force = args.Flag("force"), video = output.EndsWith(VideoExtension, StringComparison.OrdinalIgnoreCase);
        args.RejectUnknown(1);

        var run = new RunReader(source);
        var states = run.States.Where(s => s.Step >= from && s.Step <= to).ToArray();
        if (states.Length == 0)
            throw new UsageException($"{source} has no saved states{(run.States.Count > 0 ? " between these steps" : "; use ka run with --states-every")}");

        var (_, _, width, height) = Npz.Read(states[0].Path);
        var view = MakeView(width, height, run.Scale, crop, outputWidth, even: video);
        if (video) OutputFile.Check(output, VideoExtension, force);
        else PreparePictureFolder(output, force);

        using var film = video ? new Video(ffmpeg, output, view.OutputWidth, view.OutputHeight, framesPerSecond, quality) : null;
        int drawn = 0;
        var waiting = new Queue<Task<Image>>();
        foreach (var (step, path) in states)
        {
            if (cancel.IsCancellationRequested) break;
            waiting.Enqueue(Task.Run(() => Draw(step, path)));
            if (waiting.Count >= OutputFile.Workers) UseNext(); // frames enter the video in order
        }
        while (waiting.Count > 0) UseNext();
        film?.Finish();
        return new
        {
            command = "render",
            ok = true,
            @out = output,
            frames = drawn,
            size = new[] { view.OutputWidth, view.OutputHeight },
            seconds = video ? Math.Round(drawn / framesPerSecond, 2) : (double?)null,
            interrupted = drawn < states.Length ? true : (bool?)null,
        };

        Image Draw(long step, string path)
        {
            var (state, channels, w, h) = run.ReadShown(path);
            if (w != width || h != height)
                throw new IOException($"{path} is {w} x {h}, but the first state is {width} x {height}");
            var picture = palette.Paint(view.Apply(state, channels, w, h), channels, view.OutputWidth, view.OutputHeight);
            if (!video) picture.Save(Path.Combine(output, $"{step:D8}.png"));
            return picture;
        }

        void UseNext()
        {
            film?.Add(waiting.Peek().GetAwaiter().GetResult());
            waiting.Dequeue().GetAwaiter().GetResult();
            drawn++;
        }
    }

    /// <param name="crop">World units, or the whole world.</param>
    /// <param name="even">Video needs even sizes.</param>
    public static View MakeView(int width, int height, double scale, double[]? crop, int? outputWidth, bool even)
    {
        double[] area = crop == null ? [0, 0, width, height] : [.. crop.Select(v => v * scale)];
        if (area[2] > width || area[3] > height)
            throw new UsageException($"--crop is larger than the world ({width / scale} x {height / scale})");
        int w = outputWidth ?? (int)Math.Round(area[2]), h = (int)Math.Round(w * area[3] / area[2]);
        if (even) (w, h) = ((w + 1) / 2 * 2, (h + 1) / 2 * 2);
        return new View(area[0], area[1], area[2], area[3], w, Math.Max(even ? 2 : 1, h));
    }

    private static double[] ReadCrop(string text)
    {
        double[] parts = [.. text.Split(',').Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN)];
        return parts.Length == 4 && parts.All(double.IsFinite) && parts[2] > 0 && parts[3] > 0 ? parts
            : throw new UsageException($"--crop must be X,Y,WIDTH,HEIGHT, got '{text}'");
    }

    private static void PreparePictureFolder(string folder, bool force)
    {
        if (Path.HasExtension(folder) && !Directory.Exists(folder))
            throw new UsageException($"--out must be a folder or a file ending in {VideoExtension}, got '{folder}'");
        Directory.CreateDirectory(folder);
        var old = Directory.GetFiles(folder, "*.png").Where(f => long.TryParse(Path.GetFileNameWithoutExtension(f), out _)).ToArray();
        if (old.Length > 0 && !force)
            throw new UsageException($"{folder} already has pictures; choose another --out or replace them with --force");
        foreach (string file in old) File.Delete(file);
    }
}
