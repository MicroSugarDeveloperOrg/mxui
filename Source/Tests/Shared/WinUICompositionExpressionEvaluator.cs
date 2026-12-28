using System.Globalization;

namespace MicroSugar.Mxui.CompositionTestSupport;

// Test-only interpreter for the exact expression text sent to Composition. This is
// not a WinUI runtime/raster emulator and is never imported by a framework project.
internal static class WinUICompositionExpressionEvaluator
{
    internal static float Evaluate(string expression, IReadOnlyList<KeyValuePair<string, float>> parameters,
        float progress, float state)
    {
        var values = parameters.ToDictionary(pair => pair.Key, pair => pair.Value);
        values.Add("clock.Progress", progress); values.Add("clock.State", state);
        return new Parser(expression, values).Evaluate();
    }

    private sealed class Parser(string text, IReadOnlyDictionary<string, float> values)
    {
        private int _position;
        internal float Evaluate()
        {
            var result = Conditional(); Skip();
            if (_position != text.Length) throw new FormatException("Unconsumed Composition expression.");
            return result;
        }
        private void Skip() { while (_position < text.Length && char.IsWhiteSpace(text[_position])) _position++; }
        private bool Take(string token)
        {
            Skip(); if (!text.AsSpan(_position).StartsWith(token, StringComparison.Ordinal)) return false;
            _position += token.Length; return true;
        }
        private void Require(string token) { if (!Take(token)) throw new FormatException("Expected " + token); }
        private float Conditional()
        {
            var condition = Comparison();
            if (!Take("?")) return condition;
            var yes = Conditional(); Require(":"); var no = Conditional();
            return condition != 0 ? yes : no;
        }
        private float Comparison()
        {
            var left = Add();
            if (Take("<=")) return left <= Add() ? 1 : 0;
            if (Take(">=")) return left >= Add() ? 1 : 0;
            if (Take("<")) return left < Add() ? 1 : 0;
            if (Take(">")) return left > Add() ? 1 : 0;
            return left;
        }
        private float Add()
        {
            var value = Multiply();
            while (true)
            {
                if (Take("+")) value += Multiply();
                else if (Take("-")) value -= Multiply();
                else return value;
            }
        }
        private float Multiply()
        {
            var value = Primary();
            while (true)
            {
                if (Take("*")) value *= Primary();
                else if (Take("/")) value /= Primary();
                else return value;
            }
        }
        private float Primary()
        {
            if (Take("-")) return -Primary();
            if (Take("(")) { var value = Conditional(); Require(")"); return value; }
            Skip(); var start = _position;
            if (_position < text.Length && (char.IsDigit(text[_position]) || text[_position] == '.'))
            {
                while (_position < text.Length && (char.IsDigit(text[_position]) || text[_position] == '.')) _position++;
                return float.Parse(text.AsSpan(start, _position - start), CultureInfo.InvariantCulture);
            }
            while (_position < text.Length && (char.IsLetterOrDigit(text[_position]) || text[_position] == '.')) _position++;
            if (start == _position) throw new FormatException("Expected an expression operand.");
            var name = text[start.._position];
            if (!Take("(")) return values[name];
            var first = Conditional();
            if (name == "Square") { Require(")"); return first * first; }
            Require(","); var second = Conditional(); Require(")");
            return name switch { "Max" => MathF.Max(first, second), "Mod" => first % second,
                _ => throw new FormatException("Unknown function " + name) };
        }
    }
}
