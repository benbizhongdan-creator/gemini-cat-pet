using System;
using System.Globalization;
using System.Text;

namespace GeminiCatPet.Services;

public sealed class MathEvalResult
{
    public bool Success { get; init; }
    public string NormalizedExpr { get; init; } = string.Empty;
    public string DisplayValue { get; init; } = string.Empty;
    public string CopyValue { get; init; } = string.Empty;
}

/// <summary>
/// Fast, zero-dependency recursive-descent expression evaluator for the Alt+E Instant Calculator.
/// Supports + - * / ^ % (percentage), parentheses, Chinese punctuation (（）×÷＋－), pi/e,
/// and common functions (sqrt, abs, round, floor, ceil, sin, cos, tan, log, ln).
/// </summary>
public static class MathEvaluator
{
    public static bool TryEvaluate(string? rawInput, out MathEvalResult result)
    {
        result = new MathEvalResult();
        if (string.IsNullOrWhiteSpace(rawInput)) return false;

        string trimmed = rawInput.Trim();
        bool explicitEquals = trimmed.StartsWith("=") || trimmed.StartsWith("＝");
        string expr = explicitEquals ? trimmed[1..].Trim() : trimmed;
        if (string.IsNullOrWhiteSpace(expr)) return false;

        // Normalize full-width Chinese math symbols
        expr = expr
            .Replace('（', '(').Replace('）', ')')
            .Replace('＋', '+').Replace('－', '-').Replace('—', '-')
            .Replace('×', '*').Replace('＊', '*')
            .Replace('÷', '/').Replace('／', '/')
            .Replace('％', '%').Replace('，', ',')
            .Replace("**", "^");

        // If user did NOT prefix with '=', only trigger calculator when it clearly looks like a math expression
        // (avoids triggering on filenames like "9030 pdf" or "C:\test" or plain single numbers like "2026")
        if (!explicitEquals)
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
            var parser = new Parser(expr);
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
                CopyValue = copyVal
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string FormatRaw(double val)
    {
        if (Math.Abs(val - Math.Round(val)) < 1e-10 && Math.Abs(val) < 1e15)
            return ((long)Math.Round(val)).ToString(CultureInfo.InvariantCulture);
        return val.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private static string FormatPretty(double val)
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
        private int _pos;

        public Parser(string s) => _s = s;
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

            if (_pos < _s.Length && char.IsLetter(_s[_pos]))
            {
                int start = _pos;
                while (_pos < _s.Length && char.IsLetterOrDigit(_s[_pos])) _pos++;
                string ident = _s[start.._pos].ToLowerInvariant();

                SkipWhitespace();
                if (ident == "pi") return Math.PI;
                if (ident == "e") return Math.E;

                if (Match('('))
                {
                    double arg = ParseExpression();
                    SkipWhitespace();
                    if (!Match(')')) throw new FormatException("Missing ')'");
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
                        _ => throw new FormatException($"Unknown func: {ident}")
                    };
                }
                throw new FormatException($"Unknown identifier: {ident}");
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
