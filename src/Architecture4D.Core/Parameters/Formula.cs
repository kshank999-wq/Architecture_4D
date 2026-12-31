using System.Globalization;
using System.Text.RegularExpressions;

namespace Architecture4D.Core.Parameters;

/// <summary>Raised for a formula that cannot be read or cannot be evaluated; the message is meant for the user.</summary>
public sealed class FormulaException(string message) : Exception(message);

/// <summary>
/// The parameter formula language, close to what an architect already types in Revit:
/// <c>Width - 2 * Frame</c>, <c>if(Width &gt; 3', 2, 1)</c>, <c>roundup(Height / 7")</c>,
/// <c>[Rough Width] + 1/2"</c>, <c>not(Glazed)</c>.
///
/// Numbers may carry units (<c>3'-6"</c>, <c>42"</c>, <c>900mm</c>, <c>1.2m</c>); they are converted
/// to feet as they are read, so every length in a formula is in the model's own unit.
/// Trigonometry is in degrees. Values are double, bool or string. Functions: if, and, or, not,
/// min, max, abs, mod, sqrt, round, roundup, rounddown, sin, cos, tan, asin, acos, atan, pi.
/// </summary>
public sealed class Formula
{
    public string Text { get; }
    private readonly Node _root;

    private Formula(string text, Node root) { Text = text; _root = root; }

    public static Formula Parse(string text)
    {
        var p = new Parser(Lex(text), text);
        var node = p.ParseExpression();
        p.ExpectEnd();
        return new Formula(text, node);
    }

    /// <summary>The parameter names this formula reads, in the case they were written.</summary>
    public IReadOnlySet<string> References()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _root.CollectNames(set);
        return set;
    }

    public object Evaluate(Func<string, object?> lookup) => _root.Eval(lookup);

    public double EvaluateNumber(Func<string, object?> lookup) => ToNumber(Evaluate(lookup), Text);

    public static double ToNumber(object v, string context) => v switch
    {
        double d => d,
        bool b => b ? 1 : 0,
        int i => i,
        _ => throw new FormulaException($"'{context}' gives text where a number is needed"),
    };

    public static bool ToBool(object v) => v switch
    {
        bool b => b,
        double d => Math.Abs(d) > 1e-12,
        int i => i != 0,
        string s => s.Length > 0,
        _ => false,
    };

    // ------------------------------------------------------------------ lexer
    private enum T { Num, Str, Name, Op, LParen, RParen, Comma, End }
    private readonly record struct Tok(T Kind, string Text, double Value, int Pos);

    private static readonly Regex FeetInch = new(
        @"\G(?<ft>\d+(?:\.\d+)?)'(?:\s*-?\s*(?<in>\d+(?:\.\d+)?)(?:\s+(?<num>\d+)/(?<den>\d+))?"")?",
        RegexOptions.Compiled);
    // inches with a fraction: 1 1/2", 3/4" (a fraction is only read as inches when the quote follows at once)
    private static readonly Regex InchFraction = new(
        @"\G(?:(?<in>\d+)\s+)?(?<num>\d+)/(?<den>\d+)""",
        RegexOptions.Compiled);
    private static readonly Regex NumberUnit = new(
        @"\G(?<n>\d+(?:\.\d+)?(?:[eE][-+]?\d+)?)(?<u>mm|cm|m(?![a-zA-Z_])|in(?![a-zA-Z_])|ft(?![a-zA-Z_])|"")?",
        RegexOptions.Compiled);

    private static List<Tok> Lex(string s)
    {
        var toks = new List<Tok>();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
            {
                var fi = FeetInch.Match(s, i);
                if (fi.Success)
                {
                    double ft = double.Parse(fi.Groups["ft"].Value, CultureInfo.InvariantCulture);
                    double inch = fi.Groups["in"].Success ? double.Parse(fi.Groups["in"].Value, CultureInfo.InvariantCulture) : 0;
                    if (fi.Groups["num"].Success)
                        inch += double.Parse(fi.Groups["num"].Value, CultureInfo.InvariantCulture) /
                                double.Parse(fi.Groups["den"].Value, CultureInfo.InvariantCulture);
                    toks.Add(new Tok(T.Num, fi.Value, ft + inch / 12.0, i));
                    i += fi.Length;
                    continue;
                }
                var fr = InchFraction.Match(s, i);
                if (fr.Success)
                {
                    double den = double.Parse(fr.Groups["den"].Value, CultureInfo.InvariantCulture);
                    if (den == 0) throw new FormulaException($"'{s}': {fr.Value} divides by zero");
                    double inch = (fr.Groups["in"].Success ? double.Parse(fr.Groups["in"].Value, CultureInfo.InvariantCulture) : 0)
                                  + double.Parse(fr.Groups["num"].Value, CultureInfo.InvariantCulture) / den;
                    toks.Add(new Tok(T.Num, fr.Value, inch / 12.0, i));
                    i += fr.Length;
                    continue;
                }
                var nu = NumberUnit.Match(s, i);
                double v = double.Parse(nu.Groups["n"].Value, CultureInfo.InvariantCulture);
                v = nu.Groups["u"].Value switch
                {
                    "mm" => Units.Length.FromMm(v),
                    "cm" => Units.Length.FromMm(v * 10),
                    "m" => Units.Length.FromMetres(v),
                    "in" or "\"" => v / 12.0,
                    _ => v, // ft or unitless
                };
                toks.Add(new Tok(T.Num, nu.Value, v, i));
                i += nu.Length;
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                int st = i;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                toks.Add(new Tok(T.Name, s[st..i], 0, st));
                continue;
            }
            if (c == '[')
            {
                int end = s.IndexOf(']', i + 1);
                if (end < 0) throw new FormulaException($"'{s}': a [name] is not closed");
                toks.Add(new Tok(T.Name, s[(i + 1)..end].Trim(), 0, i));
                i = end + 1;
                continue;
            }
            if (c == '"' || c == '“')
            {
                int end = s.IndexOfAny(new[] { '"', '”' }, i + 1);
                if (end < 0) throw new FormulaException($"'{s}': text is not closed with a quote");
                toks.Add(new Tok(T.Str, s[(i + 1)..end], 0, i));
                i = end + 1;
                continue;
            }
            if (c == '(') { toks.Add(new Tok(T.LParen, "(", 0, i++)); continue; }
            if (c == ')') { toks.Add(new Tok(T.RParen, ")", 0, i++)); continue; }
            if (c == ',') { toks.Add(new Tok(T.Comma, ",", 0, i++)); continue; }
            string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
            if (two is "<=" or ">=" or "<>" or "!=" or "==" or "&&" or "||")
            { toks.Add(new Tok(T.Op, two, 0, i)); i += 2; continue; }
            if ("+-*/^<>=!".IndexOf(c) >= 0) { toks.Add(new Tok(T.Op, c.ToString(), 0, i++)); continue; }
            throw new FormulaException($"'{s}': '{c}' is not part of a formula");
        }
        toks.Add(new Tok(T.End, "", 0, s.Length));
        return toks;
    }

    // ------------------------------------------------------------------ parser
    private sealed class Parser(List<Tok> toks, string text)
    {
        private int _p;
        private Tok Peek => toks[_p];
        private Tok Next() => toks[_p++];
        private bool IsOp(string op) => Peek.Kind == T.Op && Peek.Text == op;
        // "not(x)" at the start of an operand is the function; "a or (b)" after an operand is the operator
        private bool IsWord(string w, bool infix = false) => Peek.Kind == T.Name && Peek.Text.Equals(w, StringComparison.OrdinalIgnoreCase)
                                         && (infix || toks[_p + 1].Kind != T.LParen);

        public void ExpectEnd()
        {
            if (Peek.Kind != T.End) throw new FormulaException($"'{text}': unexpected '{Peek.Text}' at {Peek.Pos + 1}");
        }

        public Node ParseExpression() => ParseOr();

        private Node ParseOr()
        {
            var l = ParseAnd();
            while (IsWord("or", true) || IsOp("||")) { Next(); l = new Bin("or", l, ParseAnd()); }
            return l;
        }
        private Node ParseAnd()
        {
            var l = ParseNot();
            while (IsWord("and", true) || IsOp("&&")) { Next(); l = new Bin("and", l, ParseNot()); }
            return l;
        }
        private Node ParseNot()
        {
            if (IsWord("not") || IsOp("!")) { Next(); return new Call("not", new List<Node> { ParseNot() }); }
            return ParseCmp();
        }
        private Node ParseCmp()
        {
            var l = ParseAdd();
            if (Peek.Kind == T.Op && Peek.Text is "<" or ">" or "<=" or ">=" or "=" or "==" or "<>" or "!=")
            {
                var op = Next().Text;
                return new Bin(op, l, ParseAdd());
            }
            return l;
        }
        private Node ParseAdd()
        {
            var l = ParseMul();
            while (IsOp("+") || IsOp("-")) { var op = Next().Text; l = new Bin(op, l, ParseMul()); }
            return l;
        }
        private Node ParseMul()
        {
            var l = ParseUnary();
            while (IsOp("*") || IsOp("/")) { var op = Next().Text; l = new Bin(op, l, ParseUnary()); }
            return l;
        }
        private Node ParseUnary()
        {
            if (IsOp("-")) { Next(); return new Bin("-", new Num(0), ParseUnary()); }
            if (IsOp("+")) { Next(); return ParseUnary(); }
            return ParsePow();
        }
        private Node ParsePow()
        {
            var b = ParsePrimary();
            if (IsOp("^")) { Next(); return new Bin("^", b, ParseUnary()); }
            return b;
        }
        private Node ParsePrimary()
        {
            var t = Next();
            switch (t.Kind)
            {
                case T.Num: return new Num(t.Value);
                case T.Str: return new Str(t.Text);
                case T.LParen:
                {
                    var e = ParseExpression();
                    if (Next().Kind != T.RParen) throw new FormulaException($"'{text}': missing ')'");
                    return e;
                }
                case T.Name:
                    if (Peek.Kind == T.LParen)
                    {
                        Next();
                        var args = new List<Node>();
                        if (Peek.Kind != T.RParen)
                        {
                            args.Add(ParseExpression());
                            while (Peek.Kind == T.Comma) { Next(); args.Add(ParseExpression()); }
                        }
                        if (Next().Kind != T.RParen) throw new FormulaException($"'{text}': missing ')' after {t.Text}(");
                        return new Call(t.Text.ToLowerInvariant(), args);
                    }
                    if (t.Text.Equals("true", StringComparison.OrdinalIgnoreCase)) return new Bool(true);
                    if (t.Text.Equals("false", StringComparison.OrdinalIgnoreCase)) return new Bool(false);
                    if (t.Text.Equals("pi", StringComparison.OrdinalIgnoreCase)) return new Num(Math.PI);
                    return new Name(t.Text);
                default:
                    throw new FormulaException(t.Kind == T.End
                        ? $"'{text}' ends too soon"
                        : $"'{text}': unexpected '{t.Text}' at {t.Pos + 1}");
            }
        }
    }

    // ------------------------------------------------------------------ tree
    private abstract class Node
    {
        public abstract object Eval(Func<string, object?> look);
        public virtual void CollectNames(HashSet<string> set) { }
    }
    private sealed class Num(double v) : Node { public override object Eval(Func<string, object?> l) => v; }
    private sealed class Str(string v) : Node { public override object Eval(Func<string, object?> l) => v; }
    private sealed class Bool(bool v) : Node { public override object Eval(Func<string, object?> l) => v; }
    private sealed class Name(string n) : Node
    {
        public override object Eval(Func<string, object?> l) =>
            l(n) ?? throw new FormulaException($"there is no parameter called '{n}'");
        public override void CollectNames(HashSet<string> set) => set.Add(n);
    }
    private sealed class Bin(string op, Node a, Node b) : Node
    {
        public override void CollectNames(HashSet<string> set) { a.CollectNames(set); b.CollectNames(set); }
        public override object Eval(Func<string, object?> l)
        {
            if (op == "and") return ToBool(a.Eval(l)) && ToBool(b.Eval(l));
            if (op == "or") return ToBool(a.Eval(l)) || ToBool(b.Eval(l));
            var x = a.Eval(l); var y = b.Eval(l);
            if (op is "=" or "==" or "<>" or "!=")
            {
                bool eq = x is string || y is string
                    ? string.Equals(x?.ToString(), y?.ToString(), StringComparison.OrdinalIgnoreCase)
                    : Math.Abs(ToNumber(x, "comparison") - ToNumber(y, "comparison")) < 1e-9;
                return op is "=" or "==" ? eq : !eq;
            }
            if (op == "+" && (x is string || y is string)) return $"{x}{y}";
            double p = ToNumber(x, op), q = ToNumber(y, op);
            return op switch
            {
                "+" => p + q,
                "-" => p - q,
                "*" => p * q,
                "/" => Math.Abs(q) < 1e-300 ? throw new FormulaException("division by zero") : p / q,
                "^" => Math.Pow(p, q),
                "<" => p < q - 1e-9,
                ">" => p > q + 1e-9,
                "<=" => p <= q + 1e-9,
                ">=" => p >= q - 1e-9,
                _ => throw new FormulaException($"unknown operator {op}"),
            };
        }
    }
    private sealed class Call(string fn, List<Node> args) : Node
    {
        public override void CollectNames(HashSet<string> set) { foreach (var a in args) a.CollectNames(set); }
        private double N(int i, Func<string, object?> l) => ToNumber(args[i].Eval(l), fn);
        private void Need(int n)
        {
            if (args.Count != n) throw new FormulaException($"{fn}() takes {n} value{(n == 1 ? "" : "s")}");
        }
        public override object Eval(Func<string, object?> l)
        {
            const double Deg = Math.PI / 180;
            switch (fn)
            {
                case "if":
                    Need(3);
                    return ToBool(args[0].Eval(l)) ? args[1].Eval(l) : args[2].Eval(l);
                case "not": Need(1); return !ToBool(args[0].Eval(l));
                case "and": return args.All(a => ToBool(a.Eval(l)));
                case "or": return args.Any(a => ToBool(a.Eval(l)));
                case "min": if (args.Count == 0) throw new FormulaException("min() needs values"); return args.Select(a => ToNumber(a.Eval(l), fn)).Min();
                case "max": if (args.Count == 0) throw new FormulaException("max() needs values"); return args.Select(a => ToNumber(a.Eval(l), fn)).Max();
                case "abs": Need(1); return Math.Abs(N(0, l));
                case "mod":
                {
                    Need(2);
                    double a = N(0, l), b = N(1, l);
                    if (Math.Abs(b) < 1e-300) throw new FormulaException("mod() by zero");
                    return a - b * Math.Floor(a / b);
                }
                case "sqrt":
                    Need(1);
                    double sv = N(0, l);
                    if (sv < 0) throw new FormulaException("sqrt() of a negative number");
                    return Math.Sqrt(sv);
                case "round": Need(1); return Math.Round(N(0, l), MidpointRounding.AwayFromZero);
                case "roundup": case "ceil": Need(1); return Math.Ceiling(N(0, l) - 1e-9);
                case "rounddown": case "floor": Need(1); return Math.Floor(N(0, l) + 1e-9);
                case "sin": Need(1); return Math.Sin(N(0, l) * Deg);
                case "cos": Need(1); return Math.Cos(N(0, l) * Deg);
                case "tan": Need(1); return Math.Tan(N(0, l) * Deg);
                case "asin": Need(1); return Math.Asin(N(0, l)) / Deg;
                case "acos": Need(1); return Math.Acos(N(0, l)) / Deg;
                case "atan": Need(1); return Math.Atan(N(0, l)) / Deg;
                case "pi": Need(0); return Math.PI;
                default: throw new FormulaException($"there is no function called {fn}()");
            }
        }
    }
}
