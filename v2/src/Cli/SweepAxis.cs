using System.Globalization;

namespace KernelAutomata.Cli;

/// <summary>A recipe value and the values it takes in a sweep: "path=from:to:count" or "path=a,b,c".</summary>
public sealed record SweepAxis(string Path, string[] Values)
{
    private const int MaximumCount = 200;

    public static SweepAxis Parse(string option, string text)
    {
        int equals = text.IndexOf('=');
        if (equals <= 0 || equals == text.Length - 1)
            throw new UsageException($"--{option} must look like params.mu=0.1:0.3:9 or params.mu=0.1,0.2, got '{text}'");
        string path = text[..equals].Trim(), values = text[(equals + 1)..];

        string[] range = values.Split(':');
        if (range.Length != 3) return new SweepAxis(path, SplitList(values));
        if (!Number(range[0], out double from) || !Number(range[1], out double to)
            || !int.TryParse(range[2], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count is < 2 or > MaximumCount)
            throw new UsageException($"--{option}: a range is from:to:count with a count of 2 to {MaximumCount}, got '{values}'");
        // rounded, so that the label is exactly the value used
        return new SweepAxis(path, [.. Enumerable.Range(0, count).Select(i =>
            (from + (to - from) * i / (count - 1)).ToString("G5", CultureInfo.InvariantCulture))]);
    }

    /// <summary>Splits at commas, but not inside brackets, so formulas and arrays can be values.</summary>
    private static string[] SplitList(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if ("([{".Contains(text[i])) depth++;
            if (")]}".Contains(text[i])) depth--;
            if (text[i] != ',' || depth != 0) continue;
            parts.Add(text[start..i].Trim());
            start = i + 1;
        }
        return [.. parts, text[start..].Trim()];
    }

    private static bool Number(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
