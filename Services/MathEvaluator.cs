using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GeminiCatPet.Services;

public sealed class MathEvalResult
{
    public bool Success { get; init; }
    public string NormalizedExpr { get; init; } = string.Empty;
    public string DisplayValue { get; init; } = string.Empty;
    public string CopyValue { get; init; } = string.Empty;
    public string? FormulaTitle { get; init; }
}

/// <summary>
/// Fast, zero-dependency recursive-descent expression evaluator for the Alt+E Instant Calculator
/// and Quick Formula Presets. Supports + - * / ^ % (percentage), parentheses, Chinese punctuation
/// (（）×÷＋－％), variables, constants (pi/e), and functions (sqrt, abs, round, floor, ceil, sin, cos, tan, log, ln, min, max, pow).
/// </summary>
public static class MathEvaluator
{
    private static readonly HashSet<string> ReservedConstants = new(StringComparer.OrdinalIgnoreCase)
    {
        "pi", "e"
    };

    private static readonly HashSet<string> KnownFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "sqrt", "abs", "round", "floor", "ceil", "ceiling",
        "log", "log10", "ln", "sin", "cos", "tan",
        "min", "max", "pow"
    };

    public static string NormalizeSymbols(string raw)
    {
        return (raw ?? string.Empty).Trim()
            .Replace('（', '(').Replace('）', ')')
            .Replace('＋', '+').Replace('－', '-').Replace('—', '-')
            .Replace('×', '*').Replace('＊', '*')
            .Replace('÷', '/').Replace('／', '/')
            .Replace('％', '%').Replace('，', ',')
            .Replace("**", "^");
    }

    public static bool TryEvaluate(string? rawInput, out MathEvalResult result)
        => TryEvaluate(rawInput, variables: null, out result);

    public static bool TryEvaluate(
        string? rawInput,
        IReadOnlyDictionary<string, double>? variables,
        out MathEvalResult result,
        string? formulaTitle = null)
    {
        result = new MathEvalResult();
        if (string.IsNullOrWhiteSpace(rawInput)) return false;

        string trimmed = rawInput.Trim();
        bool explicitEquals = trimmed.StartsWith("=") || trimmed.StartsWith("＝");
        string expr = explicitEquals ? trimmed[1..].Trim() : trimmed;
        if (string.IsNullOrWhiteSpace(expr)) return false;

        expr = NormalizeSymbols(expr);

        // If user did NOT prefix with '=' and no explicit variables were supplied, only trigger
        // calculator when it clearly looks like a math expression (avoids triggering on "9030 pdf" or paths).
        if (!explicitEquals && (variables == null || variables.Count == 0))
        {
            if (expr.Contains('\\') || expr.Contains(':') || expr.Contains(';')) return false;
            bool hasDigit = false;
            bool hasMathSignal = false;
            foreach (char ch in expr)
            {
                if (char.IsDigit(ch)) hasDigit = true;
                else if ("+-*/^%()".IndexOf(ch) >= 0) hasMathSignal = true;
            }
            if (!hasDigit || !hasMathSignal) return false;
        }

        try
        {
            var parser = new Parser(expr, variables);
            double value = parser.ParseExpression();
            parser.SkipWhitespace();
            if (!parser.IsAtEnd) return false;
            if (double.IsNaN(value) || double.IsInfinity(value)) return false;

            // Clean IEEE-754 tiny rounding artifacts (e.g., 0.1 + 0.2 -> 0.3)
            double cleaned = Math.Abs(value) < 1e14 ? Math.Round(value, 10) : value;
            if (Math.Abs(cleaned) < 1e-12) cleaned = 0;

            string copyVal = FormatRaw(cleaned);
            string dispVal = FormatPretty(cleaned);
            result = new MathEvalResult
            {
                Success = true,
                NormalizedExpr = expr,
                DisplayValue = dispVal,
                CopyValue = copyVal,
                FormulaTitle = formulaTitle
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Extracts distinct variable names in order of first appearance (excluding constants pi/e and function names).
    /// </summary>
    public static List<string> ExtractVariables(string? expression)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(expression)) return list;

        string norm = NormalizeSymbols(expression);
        int i = 0;
        while (i < norm.Length)
        {
            if (char.IsLetter(norm[i]) || norm[i] == '_')
            {
                int start = i;
                while (i < norm.Length && (char.IsLetterOrDigit(norm[i]) || norm[i] == '_')) i++;
                string ident = norm[start..i];

                // Skip whitespace to check if followed by '(' (function call)
                int probe = i;
                while (probe < norm.Length && char.IsWhiteSpace(norm[probe])) probe++;
                bool isFuncCall = probe < norm.Length && norm[probe] == '(';

                if (!isFuncCall &&
                    !ReservedConstants.Contains(ident) &&
                    !KnownFunctions.Contains(ident) &&
                    seen.Add(ident))
                {
                    list.Add(ident);
                }
            }
            else
            {
                i++;
            }
        }
        return list;
    }

    /// <summary>
    /// Replaces variable identifiers in an expression with formatted numeric literals for display or direct editing.
    /// </summary>
    public static string SubstitutePreview(string expression, IReadOnlyDictionary<string, double> values)
    {
        string norm = NormalizeSymbols(expression);
        if (values == null || values.Count == 0) return norm;

        return Regex.Replace(norm, @"\b([A-Za-z_][A-Za-z0-9_]*)\b", m =>
        {
            string name = m.Groups[1].Value;
            // Don't replace function calls like sqrt(...)
            int after = m.Index + m.Length;
            while (after < norm.Length && char.IsWhiteSpace(norm[after])) after++;
            if (after < norm.Length && norm[after] == '(') return name;

            if (values.TryGetValue(name, out double val))
            {
                string formatted = FormatRaw(val);
                return val < 0 ? $"({formatted})" : formatted;
            }
            return name;
        });
    }

    /// <summary>
    /// Validates that a formula expression compiles and evaluates cleanly with sample positive values.
    /// </summary>
    public static bool ValidateFormula(string? expression, out List<string> variables, out string error)
    {
        variables = ExtractVariables(expression);
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "公式表达式不能为空。";
            return false;
        }

        string norm = NormalizeSymbols(expression);
        if (norm.StartsWith("=")) norm = norm[1..].Trim();
        var dummy = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < variables.Count; i++)
        {
            dummy[variables[i]] = 10.0 + i * 2.0;
        }

        if (!TryEvaluate("=" + norm, dummy, out _))
        {
            error = "公式语法无法解析（请检查括号、运算符或函数名，例如 x * (1 + r%)）。";
            return false;
        }
        return true;
    }

    public static string FormatRaw(double val)
    {
        if (Math.Abs(val - Math.Round(val)) < 1e-10 && Math.Abs(val) < 1e15)
            return ((long)Math.Round(val)).ToString(CultureInfo.InvariantCulture);
        return val.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    public static string FormatPretty(double val)
    {
        if (Math.Abs(val - Math.Round(val)) < 1e-10 && Math.Abs(val) < 1e15)
            return ((long)Math.Round(val)).ToString("N0", CultureInfo.InvariantCulture);
        if (Math.Abs(val) >= 1000 && Math.Abs(val) < 1e15)
            return val.ToString("#,##0.##########", CultureInfo.InvariantCulture);
        return val.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private sealed class Parser
    {
        private readonly string _s;
        private readonly IReadOnlyDictionary<string, double>? _vars;
        private int _pos;

        public Parser(string s, IReadOnlyDictionary<string, double>? vars)
        {
            _s = s;
            _vars = vars;
        }

        public bool IsAtEnd => _pos >= _s.Length;

        public void SkipWhitespace()
        {
            while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++;
        }

        public double ParseExpression()
        {
            double left = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (Match('+')) left += ParseTerm();
                else if (Match('-')) left -= ParseTerm();
                else break;
            }
            return left;
        }

        private double ParseTerm()
        {
            double left = ParsePower();
            while (true)
            {
                SkipWhitespace();
                if (Match('*')) left *= ParsePower();
                else if (Match('/'))
                {
                    double right = ParsePower();
                    if (Math.Abs(right) < 1e-15) throw new DivideByZeroException();
                    left /= right;
                }
                else break;
            }
            return left;
        }

        private double ParsePower()
        {
            double left = ParseUnary();
            SkipWhitespace();
            if (Match('^'))
            {
                double right = ParsePower(); // right-associative
                return Math.Pow(left, right);
            }
            return left;
        }

        private double ParseUnary()
        {
            SkipWhitespace();
            if (Match('+')) return ParseUnary();
            if (Match('-')) return -ParseUnary();
            return ParsePostfix();
        }

        private double ParsePostfix()
        {
            double val = ParsePrimary();
            while (true)
            {
                SkipWhitespace();
                if (Match('%')) val /= 100.0;
                else break;
            }
            return val;
        }

        private double ParsePrimary()
        {
            SkipWhitespace();
            if (Match('('))
            {
                double v = ParseExpression();
                SkipWhitespace();
                if (!Match(')')) throw new FormatException("Missing ')'");
                return v;
            }

            if (_pos < _s.Length && (char.IsDigit(_s[_pos]) || _s[_pos] == '.'))
            {
                int start = _pos;
                bool hasDot = false;
                while (_pos < _s.Length && (char.IsDigit(_s[_pos]) || _s[_pos] == '.'))
                {
                    if (_s[_pos] == '.')
                    {
                        if (hasDot) throw new FormatException("Double dot");
                        hasDot = true;
                    }
                    _pos++;
                }
                string numStr = _s[start.._pos];
                return double.Parse(numStr, CultureInfo.InvariantCulture);
            }

            if (_pos < _s.Length && (char.IsLetter(_s[_pos]) || _s[_pos] == '_'))
            {
                int start = _pos;
                while (_pos < _s.Length && (char.IsLetterOrDigit(_s[_pos]) || _s[_pos] == '_')) _pos++;
                string rawIdent = _s[start.._pos];
                string ident = rawIdent.ToLowerInvariant();

                SkipWhitespace();
                if (Match('('))
                {
                    var args = new List<double> { ParseExpression() };
                    SkipWhitespace();
                    while (Match(','))
                    {
                        args.Add(ParseExpression());
                        SkipWhitespace();
                    }
                    if (!Match(')')) throw new FormatException("Missing ')'");

                    if (args.Count == 1)
                    {
                        double arg = args[0];
                        return ident switch
                        {
                            "sqrt" => Math.Sqrt(arg),
                            "abs" => Math.Abs(arg),
                            "round" => Math.Round(arg),
                            "floor" => Math.Floor(arg),
                            "ceil" or "ceiling" => Math.Ceiling(arg),
                            "log" or "log10" => Math.Log10(arg),
                            "ln" => Math.Log(arg),
                            "sin" => Math.Sin(arg),
                            "cos" => Math.Cos(arg),
                            "tan" => Math.Tan(arg),
                            _ => throw new FormatException($"Unknown 1-arg func: {ident}")
                        };
                    }
                    if (args.Count == 2)
                    {
                        return ident switch
                        {
                            "min" => Math.Min(args[0], args[1]),
                            "max" => Math.Max(args[0], args[1]),
                            "pow" => Math.Pow(args[0], args[1]),
                            "round" => Math.Round(args[0], (int)Math.Clamp(Math.Round(args[1]), 0, 10)),
                            _ => throw new FormatException($"Unknown 2-arg func: {ident}")
                        };
                    }
                    throw new FormatException($"Unsupported arg count for {ident}");
                }

                if (_vars != null)
                {
                    if (_vars.TryGetValue(rawIdent, out double boundVal)) return boundVal;
                    if (_vars.TryGetValue(ident, out double boundLower)) return boundLower;
                }
                if (ident == "pi") return Math.PI;
                if (ident == "e") return Math.E;

                throw new FormatException($"Unknown identifier: {rawIdent}");
            }

            throw new FormatException("Unexpected token");
        }

        private bool Match(char c)
        {
            if (_pos < _s.Length && _s[_pos] == c)
            {
                _pos++;
                return true;
            }
            return false;
        }
    }
}
