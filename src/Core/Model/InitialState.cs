using KernelAutomata.Core.Numerics;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Model;

/// <summary>
/// Builds the starting state. Values are defined per world unit and then spread over pixels, so the same seed gives
/// the same start at every scale.
/// </summary>
public static class InitialState
{
    public static float[] Build(Recipe recipe, double scale, Grid grid)
    {
        int width = grid.Width, height = grid.Height;
        int worldWidth = recipe.World.Size[0], worldHeight = recipe.World.Size[1], worldDepth = DepthOf(recipe);
        var state = new float[(long)recipe.Channels.Length * grid.Cells];
        for (int c = 0; c < recipe.Channels.Length; c++)
        {
            var value = recipe.Init is CreatureInit ? null : Sampler(recipe, c);
            var creatures = recipe.Init is CreatureInit creature ? Creatures(recipe, creature, c) : null;
            int offset = c * grid.Cells;
            double most = recipe.Flow?.Attraction.ContainsKey(recipe.Channels[c]) == true ? double.MaxValue : 1;
            Parallel.For(0, grid.Rows, row =>
            {
                int y = row % height, unitY = Unit(y, worldHeight), unitZ = grid.IsFlat ? 0 : Unit(row / height, worldDepth);
                for (int x = 0; x < width; x++)
                {
                    int unitX = Unit(x, worldWidth);
                    state[offset + row * width + x] = (float)Math.Min(most, value?.Invoke(unitX, unitY, unitZ)
                        ?? creatures!((x + 0.5) / scale, (y + 0.5) / scale, (row / height + 0.5) / scale) * Shake(recipe, c, unitX, unitY, unitZ));
                }
            });
        }
        return state;

        int Unit(int pixel, int size) => Math.Min((int)((pixel + 0.5) / scale), size - 1);
    }

    /// <summary>Flat worlds are one unit deep.</summary>
    private static int DepthOf(Recipe recipe) => recipe.World.IsVolume ? recipe.World.Size[2] : 1;

    private const int NoiseBlock = 32;

    /// <summary>The number of the species of every cell; what it says about empty cells does not matter.</summary>
    public static int[] SpeciesMap(Recipe recipe, double scale, int width, int height)
    {
        string[] names = [.. recipe.Species!.Keys];
        int[] turn = [.. (recipe.Init.Species ?? names).Select(n => Array.IndexOf(names, n))];
        int Of(string? name, int index) => name == null ? turn[index % turn.Length] : Array.IndexOf(names, name);
        int worldWidth = recipe.World.Size[0], worldHeight = recipe.World.Size[1];
        long seed = recipe.Init.Seed;

        var creatures = recipe.Init is CreatureInit start ? PatchesOf(recipe, start) : null;

        // places with a radius; the last one that covers a cell counts, as for the values
        (double X, double Y, double Radius, int Species)[] places = recipe.Init switch
        {
            PatchesInit patches => [.. Discs(recipe, patches, 0).Select((d, i) => (d.X - 0.5, d.Y - 0.5, d.Radius, Of(null, i)))],
            SpotsInit spots => [.. spots.Spots.Select((s, i) => (s.X, s.Y, s.Radius, Of(s.Species, i)))],
            CreatureInit creature => [.. PlacesOf(recipe, creature).Select((p, i) => (p.X, p.Y, 0.0, Of(p.Species ?? creatures![i].Species?[0], i)))],
            _ => [],
        };
        var map = new int[width * height];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                double px = (x + 0.5) / scale, py = (y + 0.5) / scale, nearest = double.MaxValue;
                int species = recipe.Init is NoiseInit ? turn[(int)(turn.Length * Noise.Uniform(seed, -2, (int)px / NoiseBlock, (int)py / NoiseBlock))] : 0;
                for (int p = 0; p < places.Length; p++)
                {
                    var place = places[p];
                    double dx = Wrap(px - place.X, worldWidth), dy = Wrap(py - place.Y, worldHeight);
                    double outside = Math.Max(0, Math.Sqrt(dx * dx + dy * dy) - place.Radius);
                    if (outside > nearest) continue;
                    (nearest, species) = (outside, place.Species);
                    if (recipe.Init is CreatureInit creature && creature.Places?[p].Species == null && creatures![p] is { Kinds: { } kinds } patch)
                    {
                        var (x1, y1, _) = InPatch(creature.Places?[p] ?? new PlaceSpec(), patch, dx, dy, 0);
                        int column = (int)Math.Clamp(Math.Round(x1), 0, patch.Width - 1), row = (int)Math.Clamp(Math.Round(y1), 0, patch.Height - 1);
                        species = Of(patch.Species![kinds[row * patch.Width + column]], 0);
                    }
                }
                map[y * width + x] = species;
            }
        });
        return map;
    }

    private static (int Index, int X, int Y, int Z, double Radius, double Density, int Grain)[] Discs(Recipe recipe, PatchesInit patches, int channel)
    {
        long seed = patches.Seed;
        return [.. Enumerable.Range(0, patches.Count).Select(p => (
            p,
            (int)(recipe.World.Size[0] * Noise.Uniform(seed, -1, p, 1)),
            (int)(recipe.World.Size[1] * Noise.Uniform(seed, -1, p, 2)),
            (int)(DepthOf(recipe) * Noise.Uniform(seed, -1, p, 6)),
            Noise.Range(patches.Radius, Noise.Uniform(seed, -1, p, 3)),
            Noise.Range(patches.Density, Noise.Uniform(seed, channel, p, 4)),
            Grain(patches.Grain, Noise.Uniform(seed, channel, p, 5))))];
    }

    private static PlaceSpec[] PlacesOf(Recipe recipe, CreatureInit init) =>
        init.Places ?? [new PlaceSpec { X = recipe.World.Size[0] / 2, Y = recipe.World.Size[1] / 2, Z = DepthOf(recipe) / 2 }];

    private static Func<int, int, int, double> Sampler(Recipe recipe, int channel)
    {
        string name = recipe.Channels[channel];
        int width = recipe.World.Size[0], height = recipe.World.Size[1], depth = DepthOf(recipe);
        long seed = recipe.Init.Seed;
        double Grainy(int what, int x, int y, int z) => recipe.World.IsVolume ? Noise.Uniform(seed, channel, what, x, y, z) : Noise.Uniform(seed, channel, what, x, y);

        switch (recipe.Init)
        {
            case NoiseInit noise when noise.Channels?.Contains(name) != false:
            {
                double density = Noise.Range(noise.Density, Noise.Uniform(seed, channel, 1));
                int grain = Grain(noise.Grain, Noise.Uniform(seed, channel, 2));
                return (x, y, z) => density * Grainy(3, x / grain, y / grain, z / grain);
            }

            case PatchesInit patches when patches.Channels?.Contains(name) != false:
            {
                var discs = Discs(recipe, patches, channel);
                return (x, y, z) =>
                {
                    double value = 0;
                    foreach (var disc in discs)
                    {
                        int dx = Wrap(x - disc.X, width), dy = Wrap(y - disc.Y, height), dz = Wrap(z - disc.Z, depth);
                        if (dx * dx + dy * dy + dz * dz < disc.Radius * disc.Radius)
                            value = disc.Density * Grainy(6 + disc.Index, FloorDiv(dx, disc.Grain), FloorDiv(dy, disc.Grain), FloorDiv(dz, disc.Grain));
                    }
                    return value;
                };
            }

            case SpotsInit spots:
                return (x, y, z) =>
                {
                    double value = 0;
                    foreach (var spot in spots.Spots)
                    {
                        double dx = Wrap(x + 0.5 - spot.X, width), dy = Wrap(y + 0.5 - spot.Y, height), dz = recipe.World.IsVolume ? Wrap(z + 0.5 - spot.Z, depth) : 0;
                        if (dx * dx + dy * dy + dz * dz < spot.Radius * spot.Radius && spot.Values.TryGetValue(name, out double v))
                            value = Math.Max(v, 0);
                    }
                    return value;
                };

            default:
                return (_, _, _) => 0;
        }
    }

    /// <summary>The value at any point of the world, because a rotated or enlarged creature does not fit its old grid.</summary>
    private static Func<double, double, double, double> Creatures(Recipe recipe, CreatureInit init, int channel)
    {
        int width = recipe.World.Size[0], height = recipe.World.Size[1], depth = DepthOf(recipe);
        var places = PlacesOf(recipe, init).Zip(PatchesOf(recipe, init)).ToArray();
        return (x, y, z) =>
        {
            double value = 0;
            foreach (var (place, patch) in places)
            {
                var (px, py, pz) = InPatch(place, patch, Wrap(x - place.X, width), Wrap(y - place.Y, height), Wrap(z - place.Z, depth));
                value = Math.Max(value, patch.At(channel, px, py, pz));
            }
            return value;
        };
    }

    /// <summary>The creature at every place.</summary>
    private static Patch[] PatchesOf(Recipe recipe, CreatureInit init)
    {
        var others = (init.Patches ?? []).ToDictionary(p => p.Key, p => Patch.FromSpec(p.Value, recipe.Channels.Length));
        var first = Patch.FromSpec(init.Patch, recipe.Channels.Length);
        return [.. PlacesOf(recipe, init).Select(p => p.Creature == null ? first : others[p.Creature])];
    }

    /// <summary>Where a point near a place lies in the picture of the creature, in pixels.</summary>
    private static (double X, double Y, double Z) InPatch(PlaceSpec place, Patch patch, double dx, double dy, double dz)
    {
        var (sin, cos) = Math.SinCos(place.Angle * Math.PI / 180);
        var (x, y, z) = (dx * cos + dy * sin, dy * cos - dx * sin, dz);
        if (place.Axis is { } axis)
        {
            // Rodrigues' formula, backwards from the world into the picture
            double length = Math.Sqrt(axis.Sum(a => a * a)), ax = axis[0] / length, ay = axis[1] / length, az = axis[2] / length;
            double along = (ax * dx + ay * dy + az * dz) * (1 - cos);
            x = dx * cos - (ay * dz - az * dy) * sin + ax * along;
            y = dy * cos - (az * dx - ax * dz) * sin + ay * along;
            z = dz * cos - (ax * dy - ay * dx) * sin + az * along;
        }
        double Pixel(double unit, int size) => unit * patch.Scale + size / 2.0 - 0.5;
        return (Pixel(place.Mirror ? -x : x, patch.Width), Pixel(y, patch.Height), patch.Depth == 1 ? 0 : Pixel(z, patch.Depth));
    }

    private static double Shake(Recipe recipe, int channel, int unitX, int unitY, int unitZ) => recipe.Init is not CreatureInit { Noise: > 0 } c ? 1
        : 1 + c.Noise * (2 * (recipe.World.IsVolume ? Noise.Uniform(c.Seed, channel, 7, unitX, unitY, unitZ) : Noise.Uniform(c.Seed, channel, 7, unitX, unitY)) - 1);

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
