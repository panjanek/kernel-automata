using System.Globalization;
using KernelAutomata.Core.Expressions;

namespace KernelAutomata.Cli;

/// <summary>A mistake on the command line.</summary>
public sealed class UsageException(string message) : Exception(message);

/// <summary>
/// Parses "--name value", "--name=value" and "--flag". Every option must be read by the command; anything left over
/// is reported as unknown, so typing mistakes never pass silently.
/// </summary>
public sealed class Arguments
{
    private readonly List<string> positional = [];
    private readonly List<(string Name, string? Value)> options = [];
    private readonly HashSet<string> known = [];

    public Arguments(IEnumerable<string> args, params string[] flags)
    {
        var queue = new Queue<string>(args);
        while (queue.TryDequeue(out string? arg))
        {
            if (!arg.StartsWith("--"))
            {
                positional.Add(arg);
                continue;
            }
            int equals = arg.IndexOf('=');
            string name = equals < 0 ? arg[2..] : arg[2..equals];
            if (flags.Contains(name))
                options.Add((name, equals < 0 ? null : throw new UsageException($"--{name} takes no value")));
            else if (equals >= 0)
                options.Add((name, arg[(equals + 1)..]));
            else
                options.Add((name, queue.TryDequeue(out string? value) ? value : throw new UsageException($"--{name} needs a value")));
        }
    }

    public string Positional(int index, string what) =>
        index < positional.Count ? positional[index] : throw new UsageException($"missing {what}");

    /// <summary>All arguments that are not options; at least one.</summary>
    public string[] Positionals(string what) => positional.Count > 0 ? [.. positional] : throw new UsageException($"missing {what}");

    /// <summary>All arguments that are not options; there may be none.</summary>
    public string[] OptionalPositionals() => [.. positional];

    public bool Flag(string name) => All(name).Length > 0;

    public string? Text(string name) => All(name).LastOrDefault();

    public string[] All(string name)
    {
        known.Add(name);
        return options.Where(o => o.Name == name).Select(o => o.Value ?? "").ToArray();
    }

    public long? Integer(string name, long minimum) => Text(name) is not string text ? null
        : long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) && value >= minimum ? value
        : throw new UsageException($"--{name} must be a whole number of at least {minimum}, got '{text}'");

    public double? Number(string name, bool orZero = false) => Text(name) is not string text ? null
        : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && (value > 0 || orZero && value == 0) && double.IsFinite(value) ? value
        : throw new UsageException($"--{name} must be a number {(orZero ? "of at least" : "above")} 0, got '{text}'");

    /// <summary>Call after reading all options.</summary>
    public void RejectUnknown(int positionalCount)
    {
        if (positional.Count > positionalCount)
            throw new UsageException($"unexpected argument '{positional[positionalCount]}'");
        foreach (var (name, _) in options)
            if (!known.Contains(name))
                throw new UsageException(Suggestions.Unknown("option", "--" + name, known.Select(k => "--" + k)));
    }
}
