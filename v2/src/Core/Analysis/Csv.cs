using System.Globalization;

namespace KernelAutomata.Core.Analysis;

public static class Csv
{
    /// <summary>Numbers with five significant digits, whole numbers in full; NaN becomes an empty field.</summary>
    public static string Row(IEnumerable<double> values) => string.Join(',', values.Select(Number));

    public static string Number(double v) =>
        double.IsNaN(v) ? "" : v.ToString(v == Math.Floor(v) && Math.Abs(v) < 1e15 ? "F0" : "G5", CultureInfo.InvariantCulture);

    public static string Quote(string text) => text.IndexOfAny([',', '"', '\n']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
}
