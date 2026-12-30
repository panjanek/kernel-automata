using KernelAutomata.Core.Expressions;

namespace KernelAutomata.Tests;

public class ExpressionTests
{
    private static readonly Symbol[] Symbols =
    [
        new("u", ValueKind.Scalar, "U[0]"), new("mu", ValueKind.Scalar, "PAR(1)"),
        new("p", ValueKind.Vector, "vec2(1, 2)"), new("q", ValueKind.Vector, "vec2(3, 5)"),
    ];

    private static double Evaluate(string text) => Expression.Parse(text, Symbols).Evaluate(name => name switch
    {
        "u" => 0.3,
        "mu" => 0.1,
        "p" => new Value(1, 2),
        _ => new Value(3, 5),
    }).X;

    [TestCase("1 + 2 * 3", 7)]
    [TestCase("(1 + 2) * 3", 9)]
    [TestCase("8 / 4 / 2", 1)]
    [TestCase("5 - 3 - 1", 1)]
    [TestCase("-2^2", -4)]
    [TestCase("2 * u^2", 0.18)]
    [TestCase("1.5e-1 * 2", 0.3)]
    [TestCase("bump(mu, mu, 0.05)", 1)]
    [TestCase("bump(u, mu, 0.2)", 0.21306131942526685)] // 2 * exp(-1/2) - 1
    [TestCase("gauss(u, mu, 0.2)", 0.60653065971263342)]
    [TestCase("dot(p, q)", 13)]
    [TestCase("cross(p, q)", -1)]
    [TestCase("length(q - 2*p)", 1.4142135623730951)]
    [TestCase("clamp(u, 0.5, 1)", 0.5)]
    public void Evaluates(string text, double expected) => Assert.That(Evaluate(text), Is.EqualTo(expected).Within(1e-12));

    [TestCase("muu + 1", "did you mean 'mu'")]
    [TestCase("bmup(u, mu, 1)", "did you mean 'bump'")]
    [TestCase("bump(u, mu)", "bump")]
    [TestCase("1 +", "column")]
    [TestCase("(1 + 2", "column")]
    [TestCase("1 2", "column 3")]
    [TestCase("u $ 2", "column 3")]
    [TestCase("", "column")]
    [TestCase("p + 1", "vector")]
    [TestCase("bump(p, mu, 1)", "must be a number")]
    public void ExplainsMistakes(string text, string hint) =>
        Assert.That(() => Expression.Parse(text, Symbols), Throws.TypeOf<ExpressionException>().With.Message.Contains(hint));

    [Test]
    public void ListsUsedNames() =>
        Assert.That(Expression.Parse("u * cross(p, q) + clamp(0, 1, 2)", Symbols).UsedNames(), Is.EquivalentTo(new[] { "u", "p", "q" }));
}
