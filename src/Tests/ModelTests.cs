using KernelAutomata.Core.Model;
using KernelAutomata.Core.Numerics;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Tests;

public class ModelTests
{
    private static SampledKernel Sample(double scale, KernelSpec kernel) => KernelSampler.Sample(kernel, scale);

    private static KernelSpec Ring(int angular = 0, SkewSpec? skew = null) =>
        new() { Rings = [new RingSpec { R = 6, Width = 2 }], Angular = angular, Skew = skew };

    [Test]
    public void RingKernelAddsUpToItsWeight([Values(1, 2, 4)] double scale) =>
        Assert.That(Sample(scale, Ring()).Components[0].Sum(), Is.EqualTo(1).Within(1e-9));

    [Test]
    public void RingKernelIsSymmetricAndVectorKernelIsOdd()
    {
        var ring = Sample(1, Ring()).Components[0];
        Assert.That(ring.Reverse(), Is.EqualTo(ring).Within(1e-12));

        var arrow = Sample(1, Ring(angular: 1));
        Assert.That(arrow.Components, Has.Length.EqualTo(2));
        foreach (var component in arrow.Components)
            Assert.That(component.Reverse().Select(v => -v), Is.EqualTo(component).Within(1e-12));
    }

    [Test]
    public void SkewMovesWeightInItsDirection()
    {
        var kernel = Sample(1, Ring(skew: new SkewSpec { Amount = 0.8, Angle = 0 }));
        double right = 0, left = 0;
        for (int i = 0; i < kernel.Components[0].Length; i++)
        {
            int x = i % kernel.Side - kernel.Radius;
            if (x > 0) right += kernel.Components[0][i];
            if (x < 0) left += kernel.Components[0][i];
        }
        Assert.That(Math.Abs(right - left), Is.GreaterThan(0.2));
    }

    [Test]
    public void StartingStateIsTheSameAtEveryScale(
        [Values("""{"type":"noise","seed":3,"grain":[1,4]}""", """{"type":"patches","seed":3,"count":9,"radius":[5,20]}""")] string init)
    {
        var recipe = RecipeFile.Parse(TestRecipes.Minimal, ["init=" + init]);
        SimulationModel one = new(recipe, 1), four = new(recipe, 4);
        float[] small = one.BuildInitialState(), large = four.BuildInitialState();
        Assert.That(small.Count(v => v > 0), Is.GreaterThan(500));
        for (int c = 0; c < 2; c++)
            for (int y = 0; y < one.Height; y++)
                for (int x = 0; x < one.Width; x++)
                    Assert.That(large[(c * four.Height + 4 * y + 2) * four.Width + 4 * x + 1], Is.EqualTo(small[(c * one.Height + y) * one.Width + x]));
    }

    [Test]
    public void SeedChangesTheStart() =>
        Assert.That(new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal, ["init.seed=8"])).BuildInitialState(),
            Is.Not.EqualTo(new SimulationModel(RecipeFile.Parse(TestRecipes.Minimal)).BuildInitialState()));

    [Test]
    public void NoiseIsUniform()
    {
        var values = Enumerable.Range(0, 20000).Select(i => Noise.Uniform(1, 2, i)).ToArray();
        Assert.That(values, Has.All.InRange(0, 1));
        Assert.That(values.Average(), Is.EqualTo(0.5).Within(0.01));
        Assert.That(values.Count(v => v < 0.1) / 20000.0, Is.EqualTo(0.1).Within(0.01));
    }

    [Test]
    public void FftMatchesItsDefinition([Values(64, 128, 512)] int n)
    {
        double[] re = Enumerable.Range(0, n).Select(i => Noise.Uniform(1, i)).ToArray(), im = Enumerable.Range(0, n).Select(i => Noise.Uniform(2, i)).ToArray();
        double[] fastRe = [.. re], fastIm = [.. im];
        new Fft(n).Forward(fastRe, fastIm);
        for (int k = 0; k < n; k++)
        {
            double sumRe = 0, sumIm = 0;
            for (int i = 0; i < n; i++)
            {
                var (s, c) = Math.SinCos(-2 * Math.PI * ((long)k * i % n) / n);
                sumRe += re[i] * c - im[i] * s;
                sumIm += re[i] * s + im[i] * c;
            }
            Assert.That(fastRe[k], Is.EqualTo(sumRe).Within(1e-9));
            Assert.That(fastIm[k], Is.EqualTo(sumIm).Within(1e-9));
        }
    }
}
