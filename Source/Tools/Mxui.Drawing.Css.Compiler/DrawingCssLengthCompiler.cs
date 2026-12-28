using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Affine length math is folded at build time; runtime receives only typed coefficients.</summary>
internal static class DrawingCssLengthCompiler
{
    internal readonly record struct Coefficients(double Pixels, double Percent, double Em, double Rem, bool Length,string? Expression=null,bool Unknown=false)
    {
        internal Coefficients Scale(double factor) => Expression is null?new(Pixels * factor, Percent * factor, Em * factor, Rem * factor, Length):Math("multiply",this,new(factor,0,0,0,false));
        internal Coefficients Add(Coefficients other) => Expression is null&&other.Expression is null?new(Pixels + other.Pixels, Percent + other.Percent, Em + other.Em, Rem + other.Rem, Length):Math("add",this,other);
        internal bool Finite => double.IsFinite(Pixels) && double.IsFinite(Percent) && double.IsFinite(Em) && double.IsFinite(Rem);
        internal string Code => Expression is null?$"new global::MicroSugar.Mxui.DrawControls.DrawingLength({Number(Percent)}, true, {Number(Pixels)}, {Number(Em)}, {Number(Rem)})":$"global::MicroSugar.Mxui.DrawControls.DrawingLength.FromExpression({Expression}, {(Percent!=0?"true":"false")})";
        internal string Node => Expression??(Length?"global::MicroSugar.Mxui.DrawControls.DrawingLengthExpression.Length("+Code+")":"global::MicroSugar.Mxui.DrawControls.DrawingLengthExpression.Number("+Number(Pixels)+")");
    }
    private static Coefficients Math(string op,params Coefficients[] values)=>new(0,values.Any(v=>v.Percent!=0)?1:0,1,1,values.Any(v=>v.Length),
        "global::MicroSugar.Mxui.DrawControls.DrawingLengthExpression.Operation("+DrawingCssCompiler.Quote(op)+", "+string.Join(", ",values.Select(v=>v.Node))+")",values.Any(v=>v.Unknown));
    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture) + "d";
    internal static bool IsRelative(string value) => Regex.IsMatch(value, @"(?i)(?:\d|\.)(?:em|rem|vw|vh)\b|\b(?:min|max|clamp|var)\(");
    internal static bool NeedsLayout(string value) => value.Contains('%')||value.Contains("var(",StringComparison.OrdinalIgnoreCase);
    internal static bool HasRadiusSeparator(string value)
    {
        var depth = 0;
        foreach (var c in value)
        {
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == '/' && depth == 0) return true;
        }
        return false;
    }
    internal static string ConstantCorners(string value)
    {
        var depth = 0; var slash = -1;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '(') depth++;
            else if (value[i] == ')') depth--;
            else if (value[i] == '/' && depth == 0)
            { if (slash >= 0 || MicroSugar.Mxui.ColorSyntax.CssColorSyntax.SplitArguments(value).Count>1) throw new FormatException("Only CSS corner radii accept one slash."); slash = i; }
        }
        if (slash < 0) throw new FormatException("Expected a corner-radius separator.");
        var lengths = Expand(value[..slash], true, true).Concat(Expand(value[(slash + 1)..], true, true)).ToArray();
        if (lengths.Any(length => length.Percent != 0 || length.Em != 0 || length.Rem != 0))
            throw new FormatException("Relative corner radii require a layout context.");
        return "new global::MicroSugar.Mxui.CornerRadius(" + string.Join(", ", lengths.Select(length => Number(length.Pixels))) + ")";
    }
    internal static string Box(string value, bool corners, bool css)
    {
        var slash = -1; var depth = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '(') depth++;
            else if (value[i] == ')') depth--;
            else if (value[i] == '/' && depth == 0)
            { if (slash >= 0 || !corners || !css || MicroSugar.Mxui.ColorSyntax.CssColorSyntax.SplitArguments(value).Count>1) throw new FormatException("Only CSS corner radii accept one slash."); slash = i; }
        }
        if (slash >= 0)
        {
            var horizontal = Expand(value[..slash], true, true); var vertical = Expand(value[(slash+1)..], true, true);
            return Emit(true, horizontal.Concat(vertical).ToArray());
        }
        return Emit(corners, Expand(value, corners, css));
    }
    private static string Emit(bool corners, Coefficients[] ordered) => "new global::MicroSugar.Mxui.DrawControls.DrawingCssBoxValue(" + (corners ? "true" : "false") + ", " + string.Join(", ", Array.ConvertAll(ordered, length => length.Code)) + ")";
    private static Coefficients[] Expand(string value, bool corners, bool css)
    {
        var comma = MicroSugar.Mxui.ColorSyntax.CssColorSyntax.SplitArguments(value).Count>1;
        var words = comma ? MicroSugar.Mxui.ColorSyntax.CssColorSyntax.SplitArguments(value).Select(part=>part.Text).ToArray() : Words(value);
        if (words.Length is < 1 or > 4 || (comma || !css) && words.Length == 3)
            throw new FormatException("CSS boxes need 1–4 space-separated or 1/2/4 legacy comma-separated lengths.");
        var parsed = Array.ConvertAll(words, Parse);
        Coefficients[] ordered;
        if (parsed.Length == 1) ordered = [parsed[0], parsed[0], parsed[0], parsed[0]];
        else if (css && !comma)
        {
            var top = parsed[0]; var right = parsed[1]; var bottom = parsed.Length > 2 ? parsed[2] : top; var left = parsed.Length > 3 ? parsed[3] : right;
            ordered = corners ? [top, right, bottom, left] : [left, top, right, bottom];
        }
        else if (parsed.Length == 2) ordered = corners ? [parsed[0], parsed[1], parsed[0], parsed[1]] : [parsed[0], parsed[1], parsed[0], parsed[1]];
        else ordered = parsed;
        return ordered;
    }
    internal static Coefficients Parse(string text)
    {
        var parser = new Parser(text.Trim());
        try { return parser.Read(); }
        catch(FormatException error) when(error is not DrawingCssValueCompiler.ValueException)
        { throw new DrawingCssValueCompiler.ValueException(error.Message,parser.Offset); }
    }
    internal static Coefficients ParseCompatible(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? new(number, 0, 0, 0, true) : Parse(text);
    internal static string Scalar(string value)
    {
        var length = Parse(value);
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingCssLengthValue({length.Code}, {(NeedsLayout(value) ? "true" : "false")})";
    }
    internal static string[] Words(string value)
    {
        var result = new List<string>(); var depth = 0; var start = -1;
        for (var index = 0; index <= value.Length; index++)
        {
            if (index < value.Length)
            {
                if (value[index] == '(') depth++;
                if (value[index] == ')') depth--;
                if (!char.IsWhiteSpace(value[index]) || depth != 0) { if (start < 0) start = index; continue; }
            }
            if (start >= 0) { result.Add(value[start..index]); start = -1; }
        }
        return result.ToArray();
    }
    private sealed class Parser(string text)
    {
        private static readonly Regex Numeric = new(@"\G(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?", RegexOptions.CultureInvariant);
        private int _at, _depth, _terms;
        internal int Offset => _at;
        internal Coefficients Read()
        {
            var result = Factor(); Space();
            if (_at != text.Length || !result.Finite) throw new FormatException("Invalid or nonfinite CSS length.");
            if (!result.Length && result.Pixels != 0) throw new FormatException("A nonzero CSS length needs a unit.");
            return result;
        }
        private Coefficients Sum()
        {
            var left = Product();
            while (true)
            {
                Space();
                if (_at >= text.Length || text[_at] is not ('+' or '-')) return left;
                if (_at == 0 || !char.IsWhiteSpace(text[_at - 1]) || _at + 1 >= text.Length || !char.IsWhiteSpace(text[_at + 1]))
                    throw new FormatException("CSS calc + and - operators need whitespace on both sides.");
                var subtract = text[_at++] == '-'; var right = Product();
                if (left.Length != right.Length&&!left.Unknown&&!right.Unknown) throw new FormatException("CSS calc cannot add a number to a length.");
                left = left.Add(right.Scale(subtract ? -1 : 1));
            }
        }
        private Coefficients Product()
        {
            var left = Factor();
            while (true)
            {
                Space();
                if (_at >= text.Length || text[_at] is not ('*' or '/')) return left;
                var divide = text[_at++] == '/'; var right = Factor();
                if (divide && !right.Unknown&&(right.Length || right.Expression is null&&right.Pixels == 0) || !divide && left.Length && right.Length&&!left.Unknown&&!right.Unknown)
                    throw new FormatException("CSS length math requires scalar multiplication and nonzero scalar division.");
                left = left.Expression is not null||right.Expression is not null?Math(divide?"divide":"multiply",left,right):divide ? left.Scale(1 / right.Pixels) : right.Length ? right.Scale(left.Pixels) : left.Scale(right.Pixels);
            }
        }
        private Coefficients Factor()
        {
            Space();
            if (++_terms > 512) throw new FormatException("CSS length math exceeds 512 terms.");
            if (_at < text.Length && text[_at] is '+' or '-')
            { var sign = text[_at++] == '-' ? -1 : 1; return Factor().Scale(sign); }
            foreach(var function in new[]{"min","max","clamp","var"})
            if(text.AsSpan(_at).StartsWith((function+"(").AsSpan(),StringComparison.OrdinalIgnoreCase))
            {
                _at+=function.Length+1;if(++_depth>64)throw new FormatException("CSS math exceeds 64 nesting levels.");
                if(function=="var")
                {
                    Space();var startName=_at;while(_at<text.Length&&(char.IsLetterOrDigit(text[_at])||text[_at] is '-' or '_'))_at++;
                    var name=text[startName.._at];if(!Regex.IsMatch(name,@"^--[A-Za-z_][A-Za-z0-9_-]*$"))throw new FormatException("Invalid CSS length variable.");
                    Space();Coefficients? fallback=null;if(_at<text.Length&&text[_at]==','){_at++;fallback=Sum();Space();}
                    if(_at>=text.Length||text[_at++]!=')')throw new FormatException("Unclosed CSS variable.");_depth--;
                    return new(0,0,1,1,true,"global::MicroSugar.Mxui.DrawControls.DrawingLengthExpression.Variable("+DrawingCssCompiler.Quote(name)+(fallback is {} f?", "+f.Node:"")+")",true);
                }
                var values=new List<Coefficients>();
                do{values.Add(Sum());Space();if(_at>=text.Length||text[_at]!=',')break;_at++;}while(true);
                if(_at>=text.Length||text[_at++]!=')'||values.Count>256||function=="clamp"&&values.Count!=3)throw new FormatException("Invalid CSS comparison function.");_depth--;
                if(values.Any(v=>!v.Unknown&&v.Length!=values[0].Length)&&!values[0].Unknown)throw new FormatException("CSS comparison arguments need compatible dimensions.");
                return Math(function,values.ToArray());
            }
            if (text.AsSpan(_at).StartsWith("calc(".AsSpan(), StringComparison.OrdinalIgnoreCase)) _at += 4;
            if (_at < text.Length && text[_at] == '(')
            {
                if (++_depth > 64) throw new FormatException("CSS length math exceeds 64 nesting levels.");
                _at++; var result = Sum(); Space();
                if (_at >= text.Length || text[_at++] != ')') throw new FormatException("Unclosed CSS length calculation.");
                _depth--; return result;
            }
            var match = Numeric.Match(text, _at);
            if (!match.Success || match.Index != _at) throw new FormatException("Expected a CSS length or scalar.");
            var number = double.Parse(match.Value, CultureInfo.InvariantCulture); _at += match.Length;
            if(!double.IsFinite(number))throw new FormatException("A CSS length must be finite.");
            var start = _at;
            while (_at < text.Length && (char.IsLetter(text[_at]) || text[_at] == '%')) _at++;
            return text[start.._at].ToLowerInvariant() switch
            {
                "" => new(number, 0, 0, 0, false), "%" => new(0, number / 100, 0, 0, true),
                "em" => new(0, 0, number, 0, true), "rem" => new(0, 0, 0, number, true),
                "vw"=>new(0,0,1,1,true,"global::MicroSugar.Mxui.DrawControls.DrawingLengthExpression.Viewport("+Number(number)+", 0d)"),
                "vh"=>new(0,0,1,1,true,"global::MicroSugar.Mxui.DrawControls.DrawingLengthExpression.Viewport(0d, "+Number(number)+")"),
                "px" or "dp" => new(number, 0, 0, 0, true), "pt" => new(number * 96 / 72, 0, 0, 0, true),
                "in" => new(number * 96, 0, 0, 0, true), "cm" => new(number * 96 / 2.54, 0, 0, 0, true),
                "mm" => new(number * 96 / 25.4, 0, 0, 0, true),
                _ => throw new FormatException("Unsupported CSS length unit.")
            };
        }
        private void Space() { while (_at < text.Length && char.IsWhiteSpace(text[_at])) _at++; }
    }
}
