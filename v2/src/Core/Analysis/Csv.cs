using System.Globalization;

namespace KernelAutomata.Core.Analysis;

internal static class Csv
{
    /// <summary>Numbers with five significant digits, whole numbers in full; NaN becomes an empty field.</summary>
    public static string Row(IEnumerable<double> values) => string.Join(',', values.Select(Number));

    public static string Number(double v) =>
        double.IsNaN(v) ? "" : v.ToString(v == Math.Floor(v) && Math.Abs(v) < 1e15 ? "F0" : "G5", CultureInfo.InvariantCulture);
}
