using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>The options --palette and --colors, shared by all commands that draw.</summary>
internal static class PaletteOption
{
    public const string Help = """
          --palette NAME      neon (default), ember, ocean, paper or mono
          --colors A,B,...    own colours instead: background, then one per channel or species, e.g. #000,#f80,#0cf
          --bright V          the value drawn at full brightness (default 1; flowing matter can pile up higher)
        """;

    public static Palette Read(Arguments args)
    {
        var palette = ReadColors(args);
        return args.Number("bright") is not double full ? palette
            : full > 0 ? palette.WithFull(full) : throw new UsageException("--bright must be above 0");
    }

    private static Palette ReadColors(Arguments args)
    {
        string? name = args.Text("palette"), colors = args.Text("colors");
        if (colors != null)
        {
            if (name != null) throw new UsageException("use either --palette or --colors");
            var parsed = colors.Split(',').Select(t => Color.TryParse(t, out var c) ? c
                : throw new UsageException($"'{t}' is not a colour like #ff8800")).ToArray();
            return parsed.Length >= 2 ? new Palette(parsed[0], parsed[1..])
                : throw new UsageException("--colors needs a background and at least one channel colour");
        }
        if (name == null) return Palette.Default;
        return Palette.TryGet(name, out var palette) ? palette : throw new UsageException(Suggestions.Unknown("palette", name, Palette.Names));
    }
}
