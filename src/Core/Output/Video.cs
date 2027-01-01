using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace KernelAutomata.Core.Output;

/// <summary>Sends pictures to ffmpeg, which writes an H.264 video that plays everywhere.</summary>
public sealed class Video : IDisposable
{
    private readonly Process process;
    private readonly StringBuilder messages = new();
    private readonly int width, height;

    /// <param name="ffmpeg">Path of the program, or its name if it is on the search path.</param>
    /// <param name="quality">x264 rate factor: 0 is lossless, 18 looks lossless, 28 is small.</param>
    public Video(string ffmpeg, string path, int width, int height, double framesPerSecond, int quality)
    {
        if (width % 2 != 0 || height % 2 != 0)
            throw new ArgumentException($"video size must be even, got {width} x {height}");
        (this.width, this.height) = (width, height);

        var start = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string arg in new[]
        {
            "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", $"{width}x{height}",
            "-r", framesPerSecond.ToString(CultureInfo.InvariantCulture), "-i", "-",
            // say which colour standard is used, otherwise players guess and colours shift
            "-vf", "scale=out_color_matrix=bt709:out_range=tv", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
            "-c:v", "libx264", "-preset", "slow", "-crf", quality.ToString(CultureInfo.InvariantCulture), "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", path,
        })
            start.ArgumentList.Add(arg);

        try { process = Process.Start(start)!; }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new IOException($"cannot start ffmpeg ('{ffmpeg}'): {e.Message}", e);
        }
        process.ErrorDataReceived += (_, e) => { lock (messages) messages.AppendLine(e.Data); };
        process.BeginErrorReadLine();
    }

    public void Add(Image frame)
    {
        if (frame.Width != width || frame.Height != height)
            throw new ArgumentException($"the video is {width} x {height}, the frame {frame.Width} x {frame.Height}");
        try { process.StandardInput.BaseStream.Write(frame.Rgb); }
        catch (IOException) { Finish(); throw; } // ffmpeg has ended; its own message says why
    }

    /// <summary>Waits until the file is complete.</summary>
    public void Finish()
    {
        try { process.StandardInput.Close(); }
        catch (IOException) { } // already gone
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new IOException($"ffmpeg failed: {messages.ToString().Trim()}");
    }

    public void Dispose()
    {
        if (!process.HasExited) process.Kill(); // only after an error; Finish waits for the normal end
        process.Dispose();
    }
}
