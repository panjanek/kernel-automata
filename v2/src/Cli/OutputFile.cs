namespace KernelAutomata.Cli;

internal static class OutputFile
{
    /// <summary>Threads for drawing; half of the processors, so the computer stays usable.</summary>
    public static int Workers => Math.Max(1, Environment.ProcessorCount / 2);

    /// <summary>Refuses wrong file types and existing files, and creates the folder.</summary>
    public static void Check(string path, string extension, bool force)
    {
        if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new UsageException($"'{path}' must end in {extension}");
        if (File.Exists(path) && !force)
            throw new UsageException($"{path} exists; choose another --out or replace it with --force");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
    }
}
