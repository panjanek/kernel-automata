using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using KernelAutomata.Cli;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Recipes;

// stdout carries exactly one line of JSON per command; everything for people goes to stderr
const int Success = 0, Failure = 1, UsageError = 2;

const string Help = $"""
    ka - kernel automata

    {RunCommand.Help}

    {SweepCommand.Help}

    {IsolateCommand.Help}

    {SearchCommand.Help}

    {RenderCommand.Help}

    {SheetCommand.Help}

    {BenchCommand.Help}

    {SelfTestCommand.Help}

    Every command prints one line of JSON to stdout. Exit codes: 0 success, 1 failure, 2 wrong usage or recipe.
    """;

var json = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
};
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = !cancel.IsCancellationRequested; // the second Ctrl+C stops at once
    cancel.Cancel();
};

if (args.Length == 0 || args[0] is "help" or "--help" or "-h" || args.Contains("--help"))
{
    Console.Error.WriteLine(Help);
    return args.Length == 0 ? UsageError : Success;
}

try
{
    object summary = args[0] switch
    {
        "run" => RunCommand.Run(new Arguments(args[1..], ["force", .. VolumeOptions.Flags]), cancel.Token),
        "sweep" => SweepCommand.Run(new Arguments(args[1..], ["force", .. VolumeOptions.Flags]), cancel.Token),
        "isolate" => IsolateCommand.Run(new Arguments(args[1..], ["force", .. VolumeOptions.Flags]), cancel.Token),
        "search" => SearchCommand.Run(new Arguments(args[1..], "force", "as-given", "flow", "volume"), cancel.Token),
        "render" => RenderCommand.Run(new Arguments(args[1..], ["force", FollowPath.Flag, RenderCommand.Between, .. VolumeOptions.Flags]), cancel.Token),
        "sheet" => SheetCommand.Run(new Arguments(args[1..], ["force", .. VolumeOptions.Flags])),
        "bench" => BenchCommand.Run(new Arguments(args[1..], "volume")),
        "selftest" => SelfTestCommand.Run(new Arguments(args[1..])),
        _ => throw new UsageException($"unknown command '{args[0]}'; use run, sweep, isolate, search, render, sheet, bench, selftest or help"),
    };
    Print(summary);
    return Success;
}
catch (RunFailedException e)
{
    Console.Error.WriteLine($"error: {e.Message}");
    Print(e.Summary);
    return Failure;
}
catch (OperationCanceledException)
{
    Print(new { command = args[0], ok = false, error = "interrupted" });
    return Failure;
}
catch (Exception e) when (e is UsageException or RecipeException or GpuException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"error: {e.Message}");
    Print(new { command = args[0], ok = false, error = e.Message });
    return e is UsageException or RecipeException ? UsageError : Failure;
}

void Print(object value) => Console.WriteLine(JsonSerializer.Serialize(value, json));
