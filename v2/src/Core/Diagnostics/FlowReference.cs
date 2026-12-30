using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Core.Diagnostics;

/// <summary>One step of a world with moving matter, calculated directly from the formulas on the CPU. Slow, for small worlds.</summary>
internal sealed class FlowReference
{
    private readonly SimulationModel model;
    private readonly Recipe recipe;
    private readonly int width, height, cells, channels;
    private readonly string[] inputs;
    private readonly Expression?[] growth, attraction;
    private readonly Expression[] signals;
    private readonly Expression? strength;

    public FlowReference(SimulationModel model)
    {
        this.model = model;
        recipe = model.Recipe;
        (width, height, cells, channels) = (model.Width, model.Height, model.Width * model.Height, recipe.Channels.Length);
        inputs = RecipeValidator.InputsOf(recipe);
        var symbols = recipe.Channels.Concat(recipe.Params.Keys).Union(model.Carried).Select(n => new Symbol(n, ValueKind.Scalar, n))
            .Concat(recipe.Potentials.Select(p => new Symbol(p.Key, RecipeValidator.KindOf(recipe, p.Value), p.Key))).ToArray();
        growth = [.. recipe.Channels.Select(c => recipe.Growth.TryGetValue(c, out var f) ? Expression.Parse(f, symbols) : null)];
        attraction = [.. recipe.Channels.Select(c => recipe.Flow!.Attraction.TryGetValue(c, out var f) ? Expression.Parse(f, symbols) : null)];
        signals = [.. (recipe.Signals ?? []).Values.Select(f => Expression.Parse(f, symbols))];
        strength = recipe.Flow!.Strength == null ? null : Expression.Parse(recipe.Flow.Strength, symbols);
    }

    /// <summary>
    /// The matter after one step as [channel][y][x], and what arrived where in the last move:
    /// [cell][0 to 8] = sender and its chance to decide which rule holds in the cell.
    /// </summary>
    public (double[] Matter, (int From, double Chance)[][] Arrivals) Step(float[] before)
    {
        var start = Array.ConvertAll(before[..(channels * cells)], v => (double)v);
        var matter = (double[])start.Clone();
        float[] carried = before[(channels * cells)..];
        var potentials = Potentials(matter, carried);

        for (int c = 0; c < channels; c++)
            if (growth[c] is { } formula)
            {
                double most = attraction[c] == null ? 1 : double.MaxValue;
                for (int i = 0; i < cells; i++)
                    matter[c * cells + i] = Math.Clamp(start[c * cells + i] + recipe.World.Dt * formula.Evaluate(Reader(start, carried, potentials, i, i)).X, 0, most);
            }

        var arrivals = new (int, double)[cells][];
        // the first move judges the matter as it was before growth, the next ones as it is after the move before
        var judged = start;
        int moves = model.Structure.Flow!.Substeps;
        double hopRate = recipe.Flow!.Spread * recipe.World.Dt * model.Scale * model.Scale / moves;
        for (int m = 0; m < moves; m++)
        {
            var sent = new double[channels, cells, 9]; // to the cell at (dx, dy) = (d % 3 - 1, d / 3 - 1)
            var force = new double[cells];
            for (int i = 0; i < cells; i++)
            {
                force[i] = strength == null ? 1 : Math.Exp(strength.Evaluate(Reader(judged, carried, potentials, i, i)).X * 0.15 / recipe.Flow.Spread / model.Scale / model.Scale);
                for (int c = 0; c < channels; c++)
                {
                    if (attraction[c] is not { } formula) continue;
                    double here = formula.Evaluate(Reader(judged, carried, potentials, i, i)).X, total = 0;
                    var rate = new double[9];
                    for (int d = 0; d < 9; d++)
                    {
                        if (d == 4) continue;
                        double difference = (formula.Evaluate(Reader(judged, carried, potentials, Neighbour(i, d, 1), i)).X - here) / recipe.Flow.Spread;
                        rate[d] = hopRate * (d % 2 == 1 ? 2 / 3.0 : 1 / 6.0) * (Math.Abs(difference) < 1e-6 ? 1 : difference / (1 - Math.Exp(-difference)));
                        total += rate[d];
                    }
                    double leaving = Math.Tanh(total);
                    for (int d = 0; d < 9; d++)
                        sent[c, i, d] = matter[c * cells + i] * (d == 4 ? 1 - leaving : leaving * rate[d] / total);
                }
            }
            for (int i = 0; i < cells; i++)
            {
                arrivals[i] = new (int, double)[9];
                for (int d = 0; d < 9; d++)
                {
                    int from = Neighbour(i, d, -1);
                    double mass = Enumerable.Range(0, channels).Sum(c => sent[c, from, d]);
                    arrivals[i][d] = (from, mass * force[from]);
                }
                for (int c = 0; c < channels; c++)
                    if (attraction[c] != null) matter[c * cells + i] = Enumerable.Range(0, 9).Sum(d => sent[c, Neighbour(i, d, -1), d]);
            }
            judged = (double[])matter.Clone();
        }
        return (matter, arrivals);
    }

    private int Neighbour(int i, int d, int sign) =>
        (i / width + sign * (d / 3 - 1) + height) % height * width + (i % width + sign * (d % 3 - 1) + width) % width;

    /// <summary>Values that formulas see at a cell, for matter that carries the params of another cell.</summary>
    private Func<string, Value> Reader(double[] matter, float[] carried, Dictionary<string, Value[]> potentials, int cell, int judge) => name =>
    {
        int channel = Array.IndexOf(recipe.Channels, name), param = Array.IndexOf(model.Carried, name);
        return channel >= 0 ? matter[channel * cells + cell]
            : param >= 0 ? carried[param * cells + judge]
            : potentials.TryGetValue(name, out var values) ? values[cell] : recipe.Params[name];
    };

    private Dictionary<string, Value[]> Potentials(double[] matter, float[] carried)
    {
        var seen = new double[inputs.Length * cells];
        matter.CopyTo(seen, 0);
        for (int s = 0; s < signals.Length; s++)
            for (int i = 0; i < cells; i++)
                seen[(channels + s) * cells + i] = signals[s].Evaluate(Reader(matter, carried, [], i, i)).X;

        var sums = new double[model.Structure.Potentials * cells];
        foreach (var slot in model.Structure.Slots)
        {
            var kernel = model.SpatialKernel(slot);
            Parallel.For(0, cells, i =>
            {
                double sum = 0;
                for (int dy = -kernel.Radius; dy <= kernel.Radius; dy++)
                    for (int dx = -kernel.Radius; dx <= kernel.Radius; dx++)
                        sum += kernel.Components[0][(dy + kernel.Radius) * kernel.Side + dx + kernel.Radius]
                            * seen[slot.Input * cells + (i / width - dy + height) % height * width + (i % width - dx + width) % width];
                sums[slot.Potential * cells + i] += sum;
            });
        }

        int next = 0;
        var result = new Dictionary<string, Value[]>();
        foreach (var (name, terms) in recipe.Potentials)
        {
            int first = next, second = RecipeValidator.KindOf(recipe, terms) == ValueKind.Vector ? first + 1 : -1;
            next += second < 0 ? 1 : 2;
            result[name] = [.. Enumerable.Range(0, cells).Select(i => new Value(sums[first * cells + i], second < 0 ? 0 : sums[second * cells + i]))];
        }
        return result;
    }
}
