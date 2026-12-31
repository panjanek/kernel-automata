using System.Globalization;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>ka render: draws saved states again, as a video or as single pictures.</summary>
public static class RenderCommand
{
    private const string FfmpegVariable = "KA_FFMPEG", VideoExtension = ".mp4";

    /// <summary>The option that mixes neighbouring states.</summary>
    public const string Between = "between";

    public const string Help = $"""
        ka render <run folder> --out FILE.mp4 or DIR [options]

          Draws every saved state of a run (see --states-every) as one frame.

          --from N, --to N    first and last step to draw
          --crop X,Y,W,H      part of the world in world units; may reach across its edges; in a volume X,Y,Z,W,H,D
          --width N           width of the picture in pixels (default: as simulated, for volumes 720, for bars 1280)
          --height N          height of the picture in pixels (default: like the width, for bars 9/16 of it); a flat
                              picture is cut to this shape
          --frames N          spreads the states over N pictures; one state is enough for a walk around it
          --blend N           every picture is the mean of N states in a row (default 1); calms matter that flickers from
                              state to state, and blurs fast motion like a film camera; with --follow it moves along
                              with the creature, which stays sharp
          --between           draws the moments between two saved states too, as a mix of both; for smooth and slow motion
                              when a creature takes only few steps, or needs more pictures than there are states
          --fps N             frames per second (default 30)
          --quality N         0 lossless, 16 default, larger is smaller and worse
          --ffmpeg PATH       default: the variable {FfmpegVariable}, then the search path
          --force             replace an existing video or existing pictures
        {PaletteOption.Help}
        the camera; values joined by colons belong to evenly spaced moments of a video, e.g. --turn 0:360 or --zoom 1:1:3:
          --zoom V            enlarges the middle of the picture (default 1)
          --at X,Y[,Z]        what the camera looks at, in world units (default: the middle)
          --follow            looks at the creature that was seen longest
          --eye X,Y,HEIGHT    with --bars: the camera itself flies through these places, HEIGHT world units above the plane, and
                              looks where it flies, or at --at; --turn and --tilt add to that (default 0), e.g. --tilt 90:20:5
          --eye X,Y,Z         the same through a volume with --endless
        a flat world as a landscape up to the horizon:
          --bars SHAPE        square, round or smooth: every pixel is a bar as high as its value; with --turn, and with
                              --tilt from 90 (from above) to 2 (default 14)
          --bar-height V      height of a full pixel in world units (default 10); may change like the camera
          --bar-size V        width of a bar in world units (default: one pixel of the state)
          --lines V           faint lines on the plane every V world units; they appear as the camera leaves the view from above
          --fog V             hides what is further than V world units from what the camera looks at; may change like the camera
          --blur V            depth blur: width of a point at the horizon in percent of the picture's height, e.g. 1; needs
                              --samples 4 or more
          --shutter V         blurs what a fast camera passes: how much of the time between two pictures its shutter is open,
                              0.5 like a film camera; needs --samples 4; creatures that move and what --follow
                              passes stay sharp
        {VolumeOptions.Help}
          --slice Z           draws the layer at this depth as if it were a flat world
        """;

    public static object Run(Arguments args, CancellationToken cancel)
    {
        string source = args.Positional(0, "run folder"), output = args.Text("out") ?? throw new UsageException("--out FILE.mp4 or DIR is needed");
        long from = args.Integer("from", 0) ?? 0, to = args.Integer("to", 0) ?? long.MaxValue;
        double[]? crop = args.Text("crop") is string text ? ReadCrop(text) : null;
        int? outputWidth = (int?)args.Integer("width", 16);
        var palette = PaletteOption.Read(args);
        int? outputHeight = (int?)args.Integer("height", 16), frames = (int?)args.Integer("frames", 1);
        double? slice = args.Number("slice", orZero: true);
        int blend = (int)(args.Integer("blend", 1) ?? 1);
        bool between = args.Flag(Between);
        double framesPerSecond = args.Number("fps") ?? 30;
        int quality = (int)(args.Integer("quality", 0) ?? 16);
        if (quality > 51) throw new UsageException("--quality must be 0 to 51");
        string ffmpeg = args.Text("ffmpeg") ?? Environment.GetEnvironmentVariable(FfmpegVariable) ?? "ffmpeg";
        bool force = args.Flag("force"), video = output.EndsWith(VideoExtension, StringComparison.OrdinalIgnoreCase);

        // some options depend on what is drawn
        var run = new RunReader(source);
        var states = run.States.Where(s => s.Step >= from && s.Step <= to).ToArray();
        if (between && frames == null) throw new UsageException($"--{Between} needs --frames");
        if (states.Length == 0)
            throw new UsageException($"{source} has no saved states{(run.States.Count > 0 ? " between these steps" : "; use ka run with --states-every")}");

        var model = run.Model;
        var grid = model.Grid;
        bool flat = grid.IsFlat || slice != null, bars = args.Text("bars") != null;
        var shape = VolumeOptions.Name(args, "bars", BarShape.Square);
        var barHeight = VolumeOptions.Frames(args, "bar-height", above: 0) ?? new(10);
        int merged = Merged(args.Number("bar-size"), run.Scale, grid);
        var flight = FlightPath.Read(args, !flat);
        var volume = flight != null ? VolumeOptions.Read(args, run.Scale, tilt: 0, turn: 0) : VolumeOptions.Read(args, run.Scale, tilt: bars ? 14 : 25);
        double lines = args.Number("lines") ?? 0, shutter = args.Number("shutter") ?? 0;
        int barSamples = VolumeOptions.Samples(args) ?? 3;
        var zoom = VolumeOptions.Frames(args, "zoom", above: 0) ?? new(1);
        int axes = flat ? 2 : 3;
        var places = FollowPath.ReadPlaces(args, axes);
        var follow = args.Flag(FollowPath.Flag) ? FollowPath.Read(source, run.Model.Recipe.World.Size) : null;
        args.RejectUnknown(1);
        if (places != null && follow != null) throw new UsageException("use either --at or --follow");
        if (flight != null && !bars && !volume.Look.Endless) throw new UsageException($"--{FlightPath.Option} needs --bars, or --endless in a volume");
        if (bars && !flat) throw new UsageException("--bars needs a flat world, or --slice in a volume");
        if (bars && crop != null) throw new UsageException("use --at and --zoom instead of --crop with --bars");
        if (volume.Look is { Endless: false, Fog: > 0 } or { Endless: false, Blur: > 0 } && !bars) throw new UsageException("--fog and --blur need --endless or --bars");
        if (lines > 0 && !bars) throw new UsageException("--lines needs --bars");
        if (shutter > 0 && !bars) throw new UsageException("--shutter needs --bars");
        if (follow != null && slice != null) throw new UsageException("--follow does not work with --slice");
        if (grid.IsFlat && slice != null) throw new UsageException("--slice works only for worlds with three dimensions");
        if (crop != null && crop.Length != (flat ? 4 : 6)) throw new UsageException($"--crop must be {(flat ? "X,Y,WIDTH,HEIGHT" : "X,Y,Z,WIDTH,HEIGHT,DEPTH")} here");
        var view = bars ? new View(0, 0, grid.Width, grid.Height, Even(outputWidth ?? BarsWidth), Even(outputHeight ?? (outputWidth ?? BarsWidth) * 9 / 16))
            : flat ? MakeView(grid.Width, grid.Height, run.Scale, crop, outputWidth, even: video, outputHeight)
            : new View(0, 0, 1, 1, Even(outputWidth ?? VolumeWidth), Even(outputHeight ?? outputWidth ?? VolumeWidth));
        var box = flat || crop == null ? null : new Box(crop[0] * run.Scale, crop[1] * run.Scale, crop[2] * run.Scale, crop[3] * run.Scale, crop[4] * run.Scale, crop[5] * run.Scale);
        if (box != null && (box.Width > grid.Width || box.Height > grid.Height || box.Depth > grid.Depth)) throw new UsageException("--crop is larger than the world");
        if (video) OutputFile.Check(output, VideoExtension, force);
        else PreparePictureFolder(output, force);

        using var gpu = flat && !bars ? null : new GpuContext();
        using var pictures = new Pictures(gpu, palette, volume);
        using var film = video ? new Video(ffmpeg, output, view.OutputWidth, view.OutputHeight, framesPerSecond, quality) : null;
        int drawn = 0, count = frames ?? states.Length;
        if (flat && !bars)
        {
            var waiting = new Queue<Task<Image>>();
            for (int n = 0; n < count && !cancel.IsCancellationRequested; n++)
            {
                double position = PositionOf(n);
                int picture = n;
                waiting.Enqueue(Task.Run(() =>
                {
                    var (state, place) = Read(position);
                    return pictures.Flat(Layer(state), grid, ViewAt(picture, place));
                }));
                if (waiting.Count >= OutputFile.Workers) Use(waiting.Dequeue().GetAwaiter().GetResult()); // frames enter the video in order
            }
            while (waiting.TryDequeue(out var next)) Use(next.GetAwaiter().GetResult());
        }
        else
        {
            // the next state is read from disk while the GPU draws
            double? shown = null;
            double[]? place = null;
            (double Position, Task<(float[], double[]?)> State)? ahead = null;
            for (int n = 0; n < count && !cancel.IsCancellationRequested; n++)
            {
                double position = PositionOf(n);
                if (position != shown)
                {
                    (float[] state, place) = ahead?.Position == position ? ahead.Value.State.GetAwaiter().GetResult() : Read(position);
                    if (bars) pictures.LoadBars(Layer(state), grid, merged, shape);
                    else pictures.LoadShown(model, state);
                }
                shown = position;
                double next = PositionOf(Math.Min(n + 1, count - 1));
                if (next != shown && ahead?.Position != next) ahead = (next, Task.Run(() => Read(next)));
                double open = shutter / 2 / Math.Max(count - 1, 1);
                var camera = CameraAt(ShareOf(n), place);
                Use(bars ? pictures.Bars(camera, new BarLook(shape, barHeight.At(ShareOf(n)) * run.Scale / merged, barSamples, lines * run.Scale / merged, volume.LookAt(ShareOf(n)).Fog / merged, volume.Look.Blur), grid.Width / (double)merged, view.OutputWidth, view.OutputHeight,
                        shutter > 0 ? (CameraAt(ShareOf(n) - open, place), CameraAt(ShareOf(n) + open, place)) : null)
                    : pictures.Again(camera, view.OutputWidth, view.OutputHeight, box, volume.LookAt(ShareOf(n))));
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

        int IndexOf(int picture) => (int)((long)picture * states.Length / count);

        // counted in states; a fraction lies between two of them
        double PositionOf(int picture) => between ? Math.Max(states.Length - blend, 0) * ShareOf(picture) : IndexOf(picture);

        // What the states from here on show in the mean, moved so that the creature the camera follows is in the same place in all, and that place.
        (float[], double[]?) Read(double position)
        {
            int start = (int)position;
            double[] shares = MixOf(position, blend, states.Length);
            double[]? place = follow?.At(states[start].Step);
            double[][] moved = [.. shares.Select((_, i) => place == null ? [0, 0] : follow!.At(states[start + i].Step).Zip(place, (to, from) => (to - from) * run.Scale).ToArray())];
            // whole pixels only; the camera makes up for the rest
            float[] shown = Mix(model, shares.Select((share, i) => (run.Read(states[start + i].Path), moved[i].Select(m => (int)Math.Round(m)).ToArray(), share)));
            if (place != null) place = [.. place.Select((at, a) => at + shares.Select((share, i) => share * (moved[i][a] - Math.Round(moved[i][a])) / run.Scale).Sum())];
            return (shown, place);
        }

        double ShareOf(int picture) => count == 1 ? 0 : picture / (count - 1.0);

        int Even(int size) => video ? (size + 1) / 2 * 2 : size;

        Camera CameraAt(double share, double[]? followed)
        {
            double pixelsPerUnit = bars ? run.Scale / merged : run.Scale;
            var camera = volume.CameraAt(share) with { Zoom = zoom.AtFactor(share), At = PlaceAt(share, followed, pixelsPerUnit) };
            if (flight == null) return camera;
            var (eye, (turn, tilt)) = (flight.At(share), flight.Direction(share));
            return camera with { Turn = camera.Turn + turn, Tilt = camera.Tilt + tilt, Eye = new(eye.X * pixelsPerUnit, eye.Y * pixelsPerUnit, eye.Z * pixelsPerUnit) };
        }

        Place? PlaceAt(double share, double[]? followed, double pixelsPerUnit)
        {
            double[]? at = followed ?? places?.Select(p => p.At(share)).ToArray();
            return at == null ? null : new(at[0] * pixelsPerUnit, at[1] * pixelsPerUnit, at.Length > 2 ? at[2] * pixelsPerUnit : 0);
        }

        // the part of a flat world in this picture
        View ViewAt(int picture, double[]? followed)
        {
            double larger = zoom.AtFactor(ShareOf(picture)), wide = view.Width / larger, high = view.Height / larger;
            var at = PlaceAt(ShareOf(picture), followed, run.Scale) ?? new(view.Left + view.Width / 2, view.Top + view.Height / 2);
            return larger == 1 && follow == null && places == null ? view : view with { Left = at.X - wide / 2, Top = at.Y - high / 2, Width = wide, Height = high };
        }

        // pictures of the same state would overwrite each other if they were numbered by steps
        void Use(Image picture)
        {
            film?.Add(picture);
            if (!video) picture.Save(Path.Combine(output, $"{(frames == null ? states[drawn].Step : drawn):D8}.png"));
            drawn++;
        }

        // a layer of a volume, or everything as it is
        (float[] Values, int Channels) Layer(float[] shownState)
        {
            int channels = model.Shown.Length, cells = grid.Width * grid.Height;
            if (slice == null) return (shownState, channels);
            int z = (int)Math.Min(slice.Value * run.Scale, grid.Depth - 1);
            return ([.. Enumerable.Range(0, channels).SelectMany(c => shownState.AsSpan((c * grid.Depth + z) * cells, cells).ToArray())], channels);
        }
    }

    private const int VolumeWidth = 720, BarsWidth = 1280;

    /// <summary>How many pixels of the state in a row make one bar.</summary>
    private static int Merged(double? barSize, double scale, Grid grid)
    {
        if (barSize == null) return 1;
        double merged = barSize.Value * scale;
        return merged >= 1 && merged == Math.Round(merged) && int.IsPow2((int)merged) && merged * 8 <= Math.Min(grid.Width, grid.Height) ? (int)merged
            : throw new UsageException($"--bar-size must be {string.Join(", ", new[] { 1, 2, 4, 8 }.Select(m => m / scale))} or so in this run, got {barSize}");
    }

    /// <summary>
    /// How much the states from this position on take part in a picture. Together they are 1. When the position moves on evenly,
    /// every state comes and goes evenly too.
    /// </summary>
    /// <param name="position">Counted in states. A fraction lies between two of them.</param>
    /// <param name="blend">How many states in a row are averaged.</param>
    /// <param name="count">All states there are; behind the last one the mean gets shorter.</param>
    public static double[] MixOf(double position, int blend, int count)
    {
        int start = (int)position;
        double late = position - start;
        double[] shares = [1 - late, .. Enumerable.Repeat(1.0, blend - 1), .. late > 0 ? new[] { late } : []];
        shares = shares[..Math.Min(shares.Length, count - start)];
        double sum = shares.Sum();
        return [.. shares.Select(s => s / sum)];
    }

    /// <summary>
    /// The mean of what states show, see <see cref="SimulationModel.Show"/>. Species are told apart before that: the mean of what
    /// two of them carry may look like a third one.
    /// </summary>
    /// <param name="parts">States, how far they are moved, see <see cref="AddMoved"/>, and their shares.</param>
    public static float[] Mix(SimulationModel model, IEnumerable<(float[] State, int[] Moved, double Share)> parts)
    {
        var all = parts.GetEnumerator();
        all.MoveNext();
        var (state, moved, share) = all.Current;
        float[] shown = model.Show(state);
        if (share == 1) return shown;
        var sum = new float[shown.Length];
        AddMoved(sum, shown, model.Grid, moved, (float)share);
        while (all.MoveNext()) AddMoved(sum, model.Show(all.Current.State), model.Grid, all.Current.Moved, (float)all.Current.Share);
        return sum;
    }

    /// <summary>Adds the values that lie further by so many pixels, across the edges of the world.</summary>
    /// <param name="sum">[plane][z][y][x], as <paramref name="more"/>.</param>
    /// <param name="moved">x, y and in a volume z.</param>
    /// <param name="share">The values are multiplied by this.</param>
    public static void AddMoved(float[] sum, float[] more, Grid grid, int[] moved, float share = 1)
    {
        static int Wrap(int at, int size) => ((at % size) + size) % size;
        int width = grid.Width, layer = width * grid.Height, planes = sum.Length / grid.Cells, dx = Wrap(moved[0], width);
        Parallel.For(0, planes * grid.Depth * grid.Height, row =>
        {
            int y = row % grid.Height, z = row / grid.Height % grid.Depth, plane = row / (grid.Height * grid.Depth);
            int from = plane * grid.Cells + (moved.Length > 2 ? Wrap(z + moved[2], grid.Depth) : z) * layer + Wrap(y + moved[1], grid.Height) * width, to = row * width;
            for (int x = 0; x < width; x++) sum[to + x] += share * more[from + (x + dx < width ? x + dx : x + dx - width)];
        });
    }

    /// <param name="crop">World units, or the whole world.</param>
    /// <param name="even">Video needs even sizes.</param>
    /// <param name="outputHeight">Cuts the area to the shape of the picture.</param>
    public static View MakeView(int width, int height, double scale, double[]? crop, int? outputWidth, bool even, int? outputHeight = null)
    {
        double[] area = crop == null ? [0, 0, width, height] : [.. crop.Select(v => v * scale)];
        if (area[2] > width || area[3] > height)
            throw new UsageException($"--crop is larger than the world ({width / scale} x {height / scale})");
        if (outputHeight is int wanted)
        {
            double shape = (outputWidth ?? wanted * area[2] / area[3]) / wanted, wide = Math.Min(area[2], area[3] * shape), high = wide / shape;
            area = [area[0] + (area[2] - wide) / 2, area[1] + (area[3] - high) / 2, wide, high];
            outputWidth ??= (int)Math.Round(wanted * shape);
        }
        int w = outputWidth ?? (int)Math.Round(area[2]), h = outputHeight ?? (int)Math.Round(w * area[3] / area[2]);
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
        string ending = Path.GetExtension(folder); // the end of a name like run-0.05 is none
        if (ending.Length is >= 3 and <= 5 && char.IsAsciiLetter(ending[1]) && ending.Skip(1).All(char.IsAsciiLetterOrDigit) && !Directory.Exists(folder))
            throw new UsageException($"--out must be a folder or a file ending in {VideoExtension}, got '{folder}'");
        Directory.CreateDirectory(folder);
        var old = Directory.GetFiles(folder, "*.png").Where(f => long.TryParse(Path.GetFileNameWithoutExtension(f), out _)).ToArray();
        if (old.Length > 0 && !force)
            throw new UsageException($"{folder} already has pictures; choose another --out or replace them with --force");
        foreach (string file in old) File.Delete(file);
    }
}
