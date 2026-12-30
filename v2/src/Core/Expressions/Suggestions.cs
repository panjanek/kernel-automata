namespace KernelAutomata.Core.Expressions;

public static class Suggestions
{
    /// <summary>"unknown name 'muu', did you mean 'mu'?"</summary>
    public static string Unknown(string what, string name, IEnumerable<string> known)
    {
        var options = known.ToArray();
        var closest = options.Select(k => (Name: k, Distance: Distance(name, k))).OrderBy(k => k.Distance).FirstOrDefault();
        string hint = closest.Name != null && closest.Distance < name.Length && closest.Distance <= Math.Max(1, name.Length / 3)
            ? $"did you mean '{closest.Name}'?"
            : options.Length == 0 ? "none are defined" : $"known: {string.Join(", ", options)}";
        return $"unknown {what} '{name}', {hint}";
    }

    /// <summary>Number of typing mistakes between two names: wrong, missing, extra or swapped letters.</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
            for (int j = 0; j <= b.Length; j++)
            {
                if (i == 0 || j == 0)
                {
                    d[i, j] = i + j;
                    continue;
                }
                d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
