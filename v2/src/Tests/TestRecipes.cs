using System.Runtime.CompilerServices;

namespace KernelAutomata.Tests;

internal static class TestRecipes
{
    /// <summary>A small valid recipe that tests modify through overrides.</summary>
    public const string Minimal = """
        {
          "schema": 1, "name": "minimal", "world": { "size": [128, 64], "dt": 0.1 },
          "channels": ["a", "b"],
          "kernels": {
            "ring": { "rings": [ { "r": 6, "width": 2 } ] },
            "arrow": { "rings": [ { "r": 6, "width": 2 } ], "angular": 1 }
          },
          "potentials": {
            "u": [ { "kernel": "ring", "from": "a" }, { "kernel": "ring", "from": "b", "weight": -0.5 } ],
            "to_a": [ { "kernel": "arrow", "from": "a" } ]
          },
          "params": { "mu": 0.2, "sigma": 0.03 },
          "growth": { "a": "bump(u, mu, sigma)", "b": "length(to_a) - b" },
          "init": { "type": "patches", "seed": 7, "count": 6, "radius": [5, 12] }
        }
        """;

    /// <summary>The recipes folder of this checkout.</summary>
    public static string Folder([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "recipes"));
}
