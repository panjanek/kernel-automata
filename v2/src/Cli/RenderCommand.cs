using System.Globalization;
using KernelAutomata.Core.Gpu;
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
          --crop X,Y,W,H      part of the world in world units; may reach across its edges; in a volume X,Y,Z,W,H,D
          --width N           width of the picture in pixels (default: as simulated, for volumes 720)
        {PaletteOption.Help}
        {VolumeOptions.Help}
          --zoom V            enlarges the middle of the picture (default 1)
          --height N          height of the picture in pixels (default: like the width)
          --frames N          spreads the states over N pictures; one state is enough for a walk around it
          --slice Z           draws the layer at this depth as if it were a flat world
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
        var volume = VolumeOptions.Read(args, zoomable: true);
        int? outputHeight = (int?)args.Integer("height", 16), frames = (int?)args.Integer("frames", 1);
        double? slice = args.Number("slice", orZero: true);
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

        var model = run.Model;
        var grid = model.Grid;
        bool flat = grid.IsFlat || slice != null;
        if (grid.IsFlat && slice != null) throw new UsageException("--slice works only for worlds with three dimensions");
        if (flat && outputHeight != null) throw new UsageException("--height follows from --width and --crop for flat pictures");
        if (crop != null && crop.Length != (flat ? 4 : 6)) throw new UsageException($"--crop must be {(flat ? "X,Y,WIDTH,HEIGHT" : "X,Y,Z,WIDTH,HEIGHT,DEPTH")} here");
        var view = flat ? MakeView(grid.Width, grid.Height, run.Scale, crop, outputWidth, even: video) : VolumeView(outputWidth ?? VolumeWidth, outputHeight, even: video);
        var box = flat || crop == null ? null : new Box(crop[0] * run.Scale, crop[1] * run.Scale, crop[2] * run.Scale, crop[3] * run.Scale, crop[4] * run.Scale, crop[5] * run.Scale);
        if (box != null && (box.Width > grid.Width || box.Height > grid.Height || box.Depth > grid.Depth)) throw new UsageException("--crop is larger than the world");
        if (video) OutputFile.Check(output, VideoExtension, force);
        else PreparePictureFolder(output, force);

        using var gpu = flat ? null : new GpuContext();
        using var pictures = new Pictures(gpu, palette, volume);
        using var film = video ? new Video(ffmpeg, output, view.OutputWidth, view.OutputHeight, framesPerSecond, quality) : null;
        int drawn = 0, count = frames ?? states.Length;
        if (flat)
        {
            var waiting = new Queue<Task<Image>>();
            for (int n = 0; n < count && !cancel.IsCancellationRequested; n++)
            {
                var state = StateOf(n);
                waiting.Enqueue(Task.Run(() => pictures.Flat(Layer(run.Read(state.Path)), grid, view)));
                if (waiting.Count >= OutputFile.Workers) Use(waiting.Dequeue().GetAwaiter().GetResult()); // frames enter the video in order
            }
            while (waiting.TryDequeue(out var next)) Use(next.GetAwaiter().GetResult());
        }
        else
        {
            // the next state is read from disk while the GPU draws
            string? shown = null;
            (string Path, Task<float[]> State)? ahead = null;
            for (int n = 0; n < count && !cancel.IsCancellationRequested; n++)
            {
                string path = StateOf(n).Path;
                if (path != shown) pictures.Load(model, ahead?.Path == path ? ahead.Value.State.GetAwaiter().GetResult() : run.Read(path));
                shown = path;
                string next = StateOf(Math.Min(n + 1, count - 1)).Path;
                if (next != shown && ahead?.Path != next) ahead = (next, Task.Run(() => run.Read(next)));
                Use(pictures.Again(volume.CameraAt(count == 1 ? 0 : n / (count - 1.0)), view.OutputWidth, view.OutputHeight, box));
            }
        }
        film?.Finish();
        return new
        {
            command = "render",
            ok = true,
            @out = output,
            frames = drawn,
            size = new[] { view.OutputWidth, view.OutputHeight },
            seconds = video ? Math.Round(drawn / framesPerSecond, 2) : (double?)null,
            interrupted = drawn < count ? true : (bool?)null,
        };

        (long Step, string Path) StateOf(int picture) => states[(int)((long)picture * states.Length / count)];

        // pictures of the same state would overwrite each other if they were numbered by steps
        void Use(Image picture)
        {
            film?.Add(picture);
            if (!video) picture.Save(Path.Combine(output, $"{(frames == null ? StateOf(drawn).Step : drawn):D8}.png"));
            drawn++;
        }

        // a layer of a volume, or the state as it is
        (float[] Values, int Channels) Layer(float[] state)
        {
            int channels = model.Shown.Length, cells = grid.Width * grid.Height;
            float[] shownState = model.Show(state);
            if (slice == null) return (shownState, channels);
            int z = (int)Math.Min(slice.Value * run.Scale, grid.Depth - 1);
            return ([.. Enumerable.Range(0, channels).SelectMany(c => shownState.AsSpan((c * grid.Depth + z) * cells, cells).ToArray())], channels);
        }
    }

    private const int VolumeWidth = 720;

    private static View VolumeView(int width, int? height, bool even)
    {
        int h = height ?? width;
        return even ? new View(0, 0, 1, 1, (width + 1) / 2 * 2, (h + 1) / 2 * 2) : new View(0, 0, 1, 1, width, h);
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
        return parts.Length is 4 or 6 && parts.All(double.IsFinite) && parts[(parts.Length / 2)..].All(p => p > 0) ? parts
            : throw new UsageException($"--crop must be X,Y,WIDTH,HEIGHT, or X,Y,Z,WIDTH,HEIGHT,DEPTH in a volume, got '{text}'");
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
