using System.Globalization;

namespace KernelAutomata.Core.Expressions;

/// <summary>A name a formula may use, and how the shader refers to it.</summary>
public sealed record Symbol(string Name, ValueKind Kind, string Glsl);

public sealed class ExpressionException(string message, int column)
    : Exception($"{message} (column {column})");

/// <summary>A parsed, type-checked formula that can be turned into GLSL or evaluated on the CPU.</summary>
public abstract record Expression(ValueKind Kind)
{
    public abstract string ToGlsl();

    public abstract Value Evaluate(Func<string, Value> lookup);

    /// <summary>The channels, potentials and parameters this formula reads.</summary>
    public HashSet<string> UsedNames()
    {
        var names = new HashSet<string>();
        Evaluate(name => { names.Add(name); return default; }); // evaluation visits every part of a formula
        return names;
    }

    /// <param name="volume">For a world with three dimensions: vectors have three components.</param>
    public static Expression Parse(string text, IEnumerable<Symbol> symbols, bool volume = false) => new Parser(text, symbols, volume).Parse();

    private sealed record Number(double Value) : Expression(ValueKind.Scalar)
    {
        public override string ToGlsl()
        {
            string s = ((float)Value).ToString("R", CultureInfo.InvariantCulture);
            return s.AsSpan().IndexOfAny('.', 'E') < 0 ? s + ".0" : s;
        }

        public override Value Evaluate(Func<string, Value> lookup) => Value;
    }

    private sealed record Name(Symbol Symbol) : Expression(Symbol.Kind)
    {
        public override string ToGlsl() => Symbol.Glsl;

        public override Value Evaluate(Func<string, Value> lookup) => lookup(Symbol.Name);
    }

    private sealed record Negate(Expression Operand) : Expression(Operand.Kind)
    {
        public override string ToGlsl() => $"(-{Operand.ToGlsl()})";

        public override Value Evaluate(Func<string, Value> lookup)
        {
            var v = Operand.Evaluate(lookup);
            return new Value(-v.X, -v.Y, -v.Z);
        }
    }

    private sealed record Binary(char Operator, Expression Left, Expression Right, ValueKind Kind) : Expression(Kind)
    {
        public override string ToGlsl() => $"({Left.ToGlsl()} {Operator} {Right.ToGlsl()})";

        public override Value Evaluate(Func<string, Value> lookup)
        {
            Value a = Left.Evaluate(lookup), b = Right.Evaluate(lookup);
            return Operator switch
            {
                '+' => new Value(a.X + b.X, a.Y + b.Y, a.Z + b.Z),
                '-' => new Value(a.X - b.X, a.Y - b.Y, a.Z - b.Z),
                '*' when Left.Kind == ValueKind.Vector => new Value(a.X * b.X, a.Y * b.X, a.Z * b.X),
                '*' => new Value(a.X * b.X, a.X * b.Y, a.X * b.Z),
                _ => new Value(a.X / b.X, a.Y / b.X, a.Z / b.X),
            };
        }
    }

    /// <summary>Whole-number power, kept separate because GLSL pow() is undefined for negative bases.</summary>
    private sealed record Power(Expression Base, int Exponent) : Expression(ValueKind.Scalar)
    {
        public override string ToGlsl() =>
            Exponent == 0 ? "1.0" : "(" + string.Join(" * ", Enumerable.Repeat(Base.ToGlsl(), Exponent)) + ")";

        public override Value Evaluate(Func<string, Value> lookup) => Math.Pow(Base.Evaluate(lookup).X, Exponent);
    }

    private sealed record Call(Builtin Function, Expression[] Arguments) : Expression(Function.Result)
    {
        public override string ToGlsl() =>
            $"{Function.GlslName}({string.Join(", ", Arguments.Select(a => a.ToGlsl()))})";

        public override Value Evaluate(Func<string, Value> lookup) =>
            Function.Evaluate(Arguments.Select(a => a.Evaluate(lookup)).ToArray());
    }

    /// <summary>Recursive descent: sum, product, unary minus, power, atom.</summary>
    private sealed class Parser(string text, IEnumerable<Symbol> symbols, bool volume)
    {
        private readonly Dictionary<string, Symbol> symbols = symbols.ToDictionary(s => s.Name);
        private int position;

        public Expression Parse()
        {
            var result = Sum();
            if (Peek() != '\0')
                throw Error($"unexpected '{Peek()}'");
            return result;
        }

        private Expression Sum()
        {
            var left = Product();
            while (Peek() is '+' or '-')
            {
                int at = position;
                char op = text[position++];
                var right = Product();
                if (left.Kind != right.Kind)
                    throw Error($"cannot use '{op}' between a number and a vector", at);
                left = new Binary(op, left, right, left.Kind);
            }
            return left;
        }

        private Expression Product()
        {
            var left = Unary();
            while (Peek() is '*' or '/')
            {
                int at = position;
                char op = text[position++];
                var right = Unary();
                if (right.Kind == ValueKind.Vector && (op == '/' || left.Kind == ValueKind.Vector))
                    throw Error(op == '/' ? "cannot divide by a vector" : "use dot(v, w) or cross(v, w) to multiply vectors", at);
                var kind = left.Kind == ValueKind.Vector ? ValueKind.Vector : right.Kind;
                left = new Binary(op, left, right, kind);
            }
            return left;
        }

        private Expression Unary()
        {
            if (Peek() == '-')
            {
                position++;
                return new Negate(Unary());
            }
            return Exponentiation();
        }

        private Expression Exponentiation()
        {
            var left = Atom();
            if (Peek() != '^')
                return left;

            int at = position++;
            var right = Unary();
            if (left.Kind == ValueKind.Vector || right.Kind == ValueKind.Vector)
                throw Error("'^' needs numbers, not vectors", at);
            return right is Number { Value: >= 0 and <= 16 } n && n.Value == Math.Floor(n.Value)
                ? new Power(left, (int)n.Value)
                : new Call(Builtins.All["pow"], [left, right]);
        }

        private Expression Atom()
        {
            char c = Peek();
            if (c == '(')
            {
                position++;
                var inner = Sum();
                Expect(')');
                return inner;
            }
            if (char.IsAsciiDigit(c) || c == '.')
                return NumberLiteral();
            if (char.IsAsciiLetter(c) || c == '_')
                return NameOrCall();
            throw Error(c == '\0' ? "formula ends too early" : $"unexpected '{c}'");
        }

        private Expression NumberLiteral()
        {
            int start = position;
            while (position < text.Length && (char.IsAsciiDigit(text[position]) || text[position] == '.'))
                position++;
            if (position < text.Length && text[position] is 'e' or 'E')
            {
                position++;
                if (position < text.Length && text[position] is '+' or '-') position++;
                while (position < text.Length && char.IsAsciiDigit(text[position])) position++;
            }
            if (!double.TryParse(text.AsSpan(start, position - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                throw Error($"'{text[start..position]}' is not a number", start);
            return new Number(value);
        }

        private Expression NameOrCall()
        {
            int start = position;
            while (position < text.Length && (char.IsAsciiLetterOrDigit(text[position]) || text[position] == '_'))
                position++;
            string name = text[start..position];

            if (Peek() != '(')
            {
                if (symbols.TryGetValue(name, out var symbol))
                    return new Name(symbol);
                throw Error(Suggestions.Unknown("name", name, symbols.Keys), start);
            }

            var functions = Builtins.For(volume);
            if (!functions.TryGetValue(name, out var function))
                throw Error(Builtins.All.ContainsKey(name) ? $"'{name}' needs a world with three dimensions" : Suggestions.Unknown("function", name, functions.Keys), start);

            position++;
            var arguments = new List<Expression>();
            if (Peek() != ')')
            {
                arguments.Add(Sum());
                while (Peek() == ',')
                {
                    position++;
                    arguments.Add(Sum());
                }
            }
            Expect(')');

            if (arguments.Count != function.Arguments.Length)
                throw Error($"{function.Signature} takes {function.Arguments.Length} values, got {arguments.Count}", start);
            for (int i = 0; i < arguments.Count; i++)
                if (arguments[i].Kind != function.Arguments[i])
                    throw Error($"value {i + 1} of {function.Signature} must be a {(function.Arguments[i] == ValueKind.Vector ? "vector" : "number")}", start);
            return new Call(function, [.. arguments]);
        }

        private char Peek()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
            return position < text.Length ? text[position] : '\0';
        }

        private void Expect(char c)
        {
            if (Peek() != c)
                throw Error($"expected '{c}'");
            position++;
        }

        private ExpressionException Error(string message, int? at = null) => new(message, (at ?? position) + 1);
    }
}
