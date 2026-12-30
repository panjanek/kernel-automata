using KernelAutomata.Core.Diagnostics;
using KernelAutomata.Core.Gpu;

namespace KernelAutomata.Cli;

/// <summary>ka selftest: checks that this GPU and driver calculate correctly.</summary>
public static class SelfTestCommand
{
    public const string Help = "ka selftest\n\n  Compares the GPU engine with a slow CPU reference and checks symmetries.";

    public static object Run(Arguments args)
    {
        args.RejectUnknown(0);
        using var gpu = new GpuContext();
        Console.Error.WriteLine($"{gpu.Name}, {gpu.DriverVersion}");
        var failed = new List<string>();
        foreach (var (name, run) in SelfTest.Cases)
        {
            var result = run(gpu);
            if (!result.Passed) failed.Add(name);
            Console.Error.WriteLine($"{(result.Passed ? "ok  " : "FAIL")} {name,-32} error {result.Error:0.0E+00}, allowed {result.Tolerance:0.0E+00}  ({result.Detail})");
        }

        var summary = new { command = "selftest", ok = failed.Count == 0, checks = SelfTest.Cases.Count, failed, gpu = gpu.Name, driver = gpu.DriverVersion };
        return failed.Count == 0 ? summary : throw new RunFailedException($"{failed.Count} checks failed", summary);
    }
}
