using System;
using System.Collections.Generic;
using System.Linq;
using MicroSugar.Mxui.ColorSyntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingCssBackgroundCompiler
{
    private const string P = "global::MicroSugar.Mxui.DrawControls.";
    internal static string Boxes(string value) => List("DrawingBrushBox", value, part => BoxCode(part.Trim().ToLowerInvariant()));
    private static string BoxCode(string value) => P + "DrawingBrushBox." + (value switch {
        "border-box" => "BorderBox", "padding-box" => "PaddingBox", "content-box" => "ContentBox", _ => throw new FormatException("CSS background areas require border-box, padding-box or content-box.") });
    internal static string Position(string value, bool contextual = true)
    {
        var fonts = false;
        var result = List("DrawingBrushPosition", value, part => {
            var (x, y) = Coordinates(part, true); fonts |= x.Expression is not null || y.Expression is not null || x.Em != 0 || x.Rem != 0 || y.Em != 0 || y.Rem != 0;
            return "new " + P + "DrawingBrushPosition(" + x.Code + ", " + y.Code + ")";
        });
        return fonts && contextual ? "new " + P + "DrawingCssBackgroundLengths(" + result + ")" : result;
    }
    internal static string PositionAxis(string value,bool horizontal)
    {
        var fonts=false;
        var list=List("DrawingBrushPosition",value,part=>{
            var words=Words(part);if(words.Length is <1 or >2)throw new FormatException("A position axis requires a coordinate or edge offset.");
            var length=Axis(words[0],horizontal);
            if(words.Length==2){if(!(horizontal?Horizontal(words[0]):Vertical(words[0])))throw new FormatException("An offset requires an axis edge.");var offset=DrawingCssLengthCompiler.ParseCompatible(words[1]);length=length.Add(words[0] is "right" or "bottom"?offset.Scale(-1):offset);}
            fonts|=length.Expression is not null||length.Em!=0||length.Rem!=0;
            return "new "+P+"DrawingBrushPosition("+(horizontal?length.Code+", default":"default, "+length.Code)+")";
        });
        return fonts?"new "+P+"DrawingCssBackgroundLengths("+list+")":list;
    }
    internal static string ProjectPosition(string expression,bool horizontal)=>"new "+P+"DrawingCssBackgroundAxis("+expression+", "+(horizontal?"true":"false")+")";
    internal static string Origin(string value)
    {
        var tokens = Words(value.Replace(',', ' '));
        value = string.Join(" ", tokens);
        if (tokens.Length == 3)
        {
            var z = DrawingCssLengthCompiler.ParseCompatible(tokens[2]);
            if (tokens[2].Contains('%') || z.Pixels != 0 || z.Percent != 0 || z.Em != 0 || z.Rem != 0) throw new FormatException("Only a zero Z transform origin is supported by the 2D renderer.");
            value = string.Join(" ", tokens.Take(2));
        }
        var (x, y) = Coordinates(value, false);
        return "new " + P + "DrawingCssOriginValue(" + x.Code + ", " + y.Code + ")";
    }
    internal static string Size(string value, bool contextual = true)
    {
        var fonts = false;
        var result = List("DrawingBrushSize", value, part => {
        var words = Words(part);
        if (words.Length == 1 && words[0] is "cover" or "contain")
            return "new " + P + "DrawingBrushSize(null, null, " + P + "DrawingBrushSizeMode." + (words[0] == "cover" ? "Cover" : "Contain") + ")";
        if (words.Length is < 1 or > 2) throw new FormatException("background-size requires auto/length pairs, cover or contain.");
        string Length(string word)
        {
            if (word == "auto") return "null";
            var length = DrawingCssLengthCompiler.ParseCompatible(word);
            fonts |= length.Expression is not null || length.Em != 0 || length.Rem != 0;
            if (!word.StartsWith("calc(", StringComparison.Ordinal) && (length.Pixels < 0 || length.Percent < 0 || length.Em < 0 || length.Rem < 0)) throw new FormatException("background-size cannot be negative.");
            return length.Code;
        }
        return "new " + P + "DrawingBrushSize(" + Length(words[0]) + ", " + (words.Length == 2 ? Length(words[1]) : "null") + ")";
        });
        return fonts && contextual ? "new " + P + "DrawingCssBackgroundLengths(" + result + ")" : result;
    }
    internal static string Repeat(string value) => List("DrawingBrushRepeat", value, part => {
        var words = Words(part);
        if (words.Length == 1 && words[0] is "repeat-x" or "repeat-y") words = words[0] == "repeat-x" ? new[] { "repeat", "no-repeat" } : new[] { "no-repeat", "repeat" };
        if (words.Length is < 1 or > 2) throw new FormatException("background-repeat requires one or two repeat keywords.");
        string Mode(string word) => P + "DrawingBrushRepeatMode." + (word switch { "repeat" => "Repeat", "no-repeat" => "NoRepeat", "space" => "Space", "round" => "Round", _ => throw new FormatException("Unknown background-repeat mode.") });
        return "new " + P + "DrawingBrushRepeat(" + Mode(words[0]) + ", " + Mode(words.Length == 2 ? words[1] : words[0]) + ")";
    });
    private static string List(string type, string value, Func<string, string> compile)
    {
        var parts = CssColorSyntax.SplitArguments(value);
        if (parts.Count is < 1 or > 16 || parts.Any(part => string.IsNullOrWhiteSpace(part.Text))) throw new FormatException("A background list requires 1 to 16 items.");
        return "new " + P + "DrawingBrushList<" + P + type + ">(" + string.Join(", ", parts.Select(part => compile(part.Text))) + ")";
    }
    private static string[] Words(string value) => DrawingCssLengthCompiler.Words(value.ToLowerInvariant());
    private static bool Horizontal(string word) => word is "left" or "right";
    private static bool Vertical(string word) => word is "top" or "bottom";
    private static DrawingCssLengthCompiler.Coefficients Fraction(double value) => new(0, value, 0, 0, true);
    private static DrawingCssLengthCompiler.Coefficients Axis(string word, bool horizontal) => word switch {
        "center" => Fraction(.5), "left" when horizontal => Fraction(0), "right" when horizontal => Fraction(1),
        "top" when !horizontal => Fraction(0), "bottom" when !horizontal => Fraction(1),
        _ when Horizontal(word) || Vertical(word) => throw new FormatException("Position keyword on the wrong axis."),
        _ => DrawingCssLengthCompiler.ParseCompatible(word) };
    private static (DrawingCssLengthCompiler.Coefficients X, DrawingCssLengthCompiler.Coefficients Y) Coordinates(string value, bool edges)
    {
        var words = Words(value);
        if (edges && words.Length is 3 or 4)
        {
            DrawingCssLengthCompiler.Coefficients? x = null, y = null;
            for (var i = 0; i < words.Length; i++)
            {
                var word = words[i]; var horizontal = Horizontal(word); var vertical = Vertical(word);
                if (!horizontal && !vertical && word != "center") throw new FormatException("An edge offset requires an edge keyword.");
                var length = Axis(word, horizontal);
                if (word != "center" && i + 1 < words.Length && !Horizontal(words[i + 1]) && !Vertical(words[i + 1]) && words[i + 1] != "center")
                {
                    var offset = DrawingCssLengthCompiler.ParseCompatible(words[++i]);
                    length = length.Add(word is "right" or "bottom" ? offset.Scale(-1) : offset);
                }
                if (horizontal || word == "center" && (x is null && y is not null || x is null && words.Skip(i + 1).Any(Vertical))) { if (x is not null) throw new FormatException("Duplicate horizontal edge."); x = length; }
                else { if (y is not null) throw new FormatException("Duplicate vertical edge."); y = length; }
            }
            if (x is null || y is null) throw new FormatException("An edge position needs two axes.");
            return (x.Value, y.Value);
        }
        if (words.Length is < 1 or > 2) throw new FormatException("A 2D position requires one or two coordinates.");
        if (words.Length == 1) words = Vertical(words[0]) ? new[] { "center", words[0] } : new[] { words[0], "center" };
        else if ((Vertical(words[0]) && (Horizontal(words[1]) || words[1] == "center")) || Horizontal(words[1]) && words[0] == "center") words = new[] { words[1], words[0] };
        return (Axis(words[0], true), Axis(words[1], false));
    }
    internal static (string Paint, string Position, string Size, string Repeat, string Origin, string Clip) Shorthand(string value)
    {
        // Preserve the existing whole-value resource/variable and explicit null conventions.
        if (value is "null" or "none" || value.StartsWith("resource(", StringComparison.Ordinal) && Words(value).Length == 1 || value.StartsWith("var(", StringComparison.Ordinal) && Words(value).Length == 1)
            return (value, Position("0% 0%"), Size("auto"), Repeat("repeat"), Boxes("padding-box"), Boxes("border-box"));
        var paints = new List<string>(); var positions = new List<string>(); var sizes = new List<string>(); var repeats = new List<string>();
        var origins = new List<string>(); var clips = new List<string>();
        string? color = null; var parts = CssColorSyntax.SplitArguments(value);
        for (var layer = 0; layer < parts.Count; layer++)
        {
            string? image = null; var position = new List<string>(); var size = new List<string>(); var repeat = new List<string>(); var slash = false;
            var boxes = new List<string>();
            foreach (var token in ShorthandWords(parts[layer].Text))
            {
                var lower = token.ToLowerInvariant();
                if (lower is "border-box" or "padding-box" or "content-box")
                { if (boxes.Count == 2) throw new FormatException("A background layer accepts at most two area keywords."); boxes.Add(lower); continue; }
                if (token == "/") { if (slash || position.Count == 0) throw new FormatException("A background size slash follows its position."); slash = true; continue; }
                if (lower is "repeat" or "repeat-x" or "repeat-y" or "no-repeat" or "round" or "space") { repeat.Add(lower); continue; }
                if (lower == "none" || DrawingCssPaintCompiler.IsGradient(token) || token.StartsWith("resource(", StringComparison.Ordinal) || token.StartsWith("var(", StringComparison.Ordinal))
                { if (image is not null) throw new FormatException("Only one image is allowed per background layer."); image = token; continue; }
                if (DrawingCssValueCompiler.LooksLikeColor(lower) || CssColorSyntax.IsCurrent(token))
                { if (color is not null || layer != parts.Count - 1) throw new FormatException("A background color is allowed only once in the final layer."); color = token; continue; }
                (slash ? size : position).Add(token);
            }
            if (slash && size.Count == 0) throw new FormatException("Missing background-size after slash.");
            positions.Add(position.Count == 0 ? "0% 0%" : string.Join(" ", position)); sizes.Add(size.Count == 0 ? "auto" : string.Join(" ", size)); repeats.Add(repeat.Count == 0 ? "repeat" : string.Join(" ", repeat));
            origins.Add(boxes.Count == 0 ? "padding-box" : boxes[0]); clips.Add(boxes.Count == 0 ? "border-box" : boxes[^1]);
            paints.Add(image ?? "none");
        }
        var paint = paints.Count == 1 && paints[0] == "none" ? color ?? "none" : string.Join(", ", paints) +
            (color is not null ? ", " + color : paints.Count > 1 ? ", transparent" : "");
        return (paint, Position(string.Join(", ", positions)), Size(string.Join(", ", sizes)), Repeat(string.Join(", ", repeats)), Boxes(string.Join(", ", origins)), Boxes(string.Join(", ", clips)));
    }
    private static IEnumerable<string> ShorthandWords(string text)
    {
        var start = 0; var depth = 0; var quote = '\0';
        for (var i = 0; i <= text.Length; i++)
        {
            var c = i == text.Length ? '\0' : text[i];
            if (quote != '\0') { if (c == quote && (i == 0 || text[i - 1] != '\\')) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '(') depth++; if (c == ')') depth--;
            if (depth == 0 && (i == text.Length || char.IsWhiteSpace(c) || c == '/'))
            { if (i > start) yield return text[start..i]; if (c == '/') yield return "/"; start = i + 1; }
        }
    }
}
