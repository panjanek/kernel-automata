namespace KernelAutomata.Core.Expressions;

public static class Suggestions
{
    /// <summary>"unknown name 'muu', did you mean 'mu'?"</summary>
    public static string Unknown(string what, string name, IEnumerable<string> known)
    {
        var options = known.ToArray();
        var closest = options.Select(k => (Name: k, Distance: Distance(name, k))).OrderBy(k => k.Distance).FirstOrDefault();
        string hint = closest.Name != null && closest.Distance <= Math.Max(1, name.Length / 3)
            ? $"did you mean '{closest.Name}'?"
            : options.Length == 0 ? "none are defined" : $"known: {string.Join(", ", options)}";
        return $"unknown {what} '{name}', {hint}";
    }

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = row[j];
                row[j] = cost;
            }
        }
        return row[^1];
    }
}
