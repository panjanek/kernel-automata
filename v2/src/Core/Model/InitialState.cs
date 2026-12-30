using KernelAutomata.Core.Numerics;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Model;

/// <summary>
/// Builds the starting state. Values are defined per world unit and then spread over pixels, so the same seed gives
/// the same start at every scale.
/// </summary>
public static class InitialState
{
    public static float[] Build(Recipe recipe, double scale, int width, int height)
    {
        int worldWidth = recipe.World.Size[0], worldHeight = recipe.World.Size[1];
        var state = new float[recipe.Channels.Length * width * height];
        for (int c = 0; c < recipe.Channels.Length; c++)
        {
            var value = Sampler(recipe, c);
            int offset = c * width * height;
            Parallel.For(0, height, y =>
            {
                int unitY = Math.Min((int)((y + 0.5) / scale), worldHeight - 1);
                for (int x = 0; x < width; x++)
                {
                    int unitX = Math.Min((int)((x + 0.5) / scale), worldWidth - 1);
                    state[offset + y * width + x] = (float)value(unitX, unitY);
                }
            });
        }
        return state;
    }

    private static Func<int, int, double> Sampler(Recipe recipe, int channel)
    {
        string name = recipe.Channels[channel];
        int width = recipe.World.Size[0], height = recipe.World.Size[1];
        long seed = recipe.Init.Seed;

        switch (recipe.Init)
        {
            case NoiseInit noise when noise.Channels?.Contains(name) != false:
            {
                double density = Noise.Range(noise.Density, Noise.Uniform(seed, channel, 1));
                int grain = Grain(noise.Grain, Noise.Uniform(seed, channel, 2));
                return (x, y) => density * Noise.Uniform(seed, channel, 3, x / grain, y / grain);
            }

            case PatchesInit patches when patches.Channels?.Contains(name) != false:
            {
                var discs = Enumerable.Range(0, patches.Count).Select(p => (
                    Index: p,
                    X: (int)(width * Noise.Uniform(seed, -1, p, 1)),
                    Y: (int)(height * Noise.Uniform(seed, -1, p, 2)),
                    Radius: Noise.Range(patches.Radius, Noise.Uniform(seed, -1, p, 3)),
                    Density: Noise.Range(patches.Density, Noise.Uniform(seed, channel, p, 4)),
                    Grain: Grain(patches.Grain, Noise.Uniform(seed, channel, p, 5)))).ToArray();
                return (x, y) =>
                {
                    double value = 0;
                    foreach (var disc in discs)
                    {
                        int dx = Wrap(x - disc.X, width), dy = Wrap(y - disc.Y, height);
                        if (dx * dx + dy * dy < disc.Radius * disc.Radius)
                            value = disc.Density * Noise.Uniform(seed, channel, 6 + disc.Index,
                                FloorDiv(dx, disc.Grain), FloorDiv(dy, disc.Grain));
                    }
                    return value;
                };
            }

            case SpotsInit spots:
                return (x, y) =>
                {
                    double value = 0;
                    foreach (var spot in spots.Spots)
                    {
                        double dx = Wrap(x + 0.5 - spot.X, width), dy = Wrap(y + 0.5 - spot.Y, height);
                        if (dx * dx + dy * dy < spot.Radius * spot.Radius && spot.Values.TryGetValue(name, out double v))
                            value = Math.Clamp(v, 0, 1);
                    }
                    return value;
                };

            default:
                return (_, _) => 0;
        }
    }

    private static int Grain(double[] range, double uniform) =>
        Math.Max(1, (int)Math.Round(Noise.Range(range, uniform)));

    private static int FloorDiv(int a, int b) => (int)Math.Floor((double)a / b);

    private static int Wrap(int d, int size)
    {
        d = ((d % size) + size) % size;
        return d > size / 2 ? d - size : d;
    }

    private static double Wrap(double d, int size) => d - size * Math.Round(d / size);
}
