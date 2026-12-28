using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MicroSugar.Mxui.Drawing.Syntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingCssMotionCompiler
{
    private const string Prefix = "global::MicroSugar.Mxui.DrawControls.";
    internal static bool IsOption(string name) => CssMotionSyntax.IsOption(name) || name is "transition" or
        "transition-property" or "transition-duration" or "transition-delay" or "transition-timing-function" or "transition-behavior";
    internal static void Add(Dictionary<string, string> options, string name, string value)
    {
        if (name == "animation")
        {
            var bindings = CssMotionSyntax.Bindings(new Dictionary<string, string> { [name] = value });
            void Set(string key, Func<CssMotionSyntax.Binding, string> get) => options["animation-" + key] = string.Join(",", bindings.Select(get));
            Set("name", b => b.Name); Set("duration", b => b.Duration); Set("delay", b => b.Delay);
            Set("iteration-count", b => b.Count); Set("timing-function", b => b.Easing); Set("direction", b => b.Direction);
            Set("fill-mode", b => b.Fill); Set("play-state", b => b.State);
        }
        else if (name == "transition")
        {
            var names = new List<string>(); var duration = new List<string>(); var delay = new List<string>(); var easing = new List<string>(); var behavior = new List<string>();
            foreach (var item in CssMotionSyntax.Split(value, ','))
            {
                string n = "all", d = "0s", l = "0s", e = "ease", b = "normal"; int times = 0; var seen = new HashSet<string>();
                foreach (var token in CssMotionSyntax.Split(item, ' '))
                {
                    string part;
                    if (Regex.IsMatch(token, @"^[+\-0-9.eE]+(?:ms|s)$", RegexOptions.CultureInvariant))
                    { part = times++ == 0 ? "duration" : "delay"; if (times > 2) throw new FormatException("Too many transition times."); if (times == 1) d = token; else l = token; }
                    else if(token is "normal" or "allow-discrete") { part = "behavior"; b = token; }
                    else if (CssMotionSyntax.IsEasingKeyword(token) || token.Contains('(')) { part = "easing"; e = token; }
                    else { part = "property"; n = token; }
                    if (!seen.Add(part)) throw new FormatException("Duplicate transition option.");
                }
                names.Add(n); duration.Add(d); delay.Add(l); easing.Add(e); behavior.Add(b);
            }
            options["transition-property"] = string.Join(",", names); options["transition-duration"] = string.Join(",", duration);
            options["transition-behavior"] = string.Join(",", behavior);
            options["transition-delay"] = string.Join(",", delay); options["transition-timing-function"] = string.Join(",", easing);
        }
        else options[name] = value;
    }
    internal static string Compile(IReadOnlyDictionary<string, string> options,
        IReadOnlyDictionary<string, IReadOnlyList<CssMotionSyntax.Frame>> keyframes,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties)
    {
        var args = new List<string>();
        if (options.Keys.Any(key => key.StartsWith("transition-", StringComparison.Ordinal)) && !options.ContainsKey("transition-property"))
            args.Add("defaultTransitionProperties: new " + Prefix + "DrawingCssProperty[] { " + string.Join(", ", TransitionProperty("all")) + " }");
        foreach (var pair in options)
        {
            var list = CssMotionSyntax.Split(pair.Value, ',');
            if (list.Count == 0 || list.Count > 256) throw new FormatException("Invalid motion list.");
            var (argument, type, values) = pair.Key switch {
                "animation-name" => ("names", Prefix + "DrawingCssAnimationName", list.Select(Name)),
                "animation-duration" => ("durations", "double", list.Select(v => Time(v, false))),
                "animation-delay" => ("delays", "double", list.Select(v => Time(v, true))),
                "animation-iteration-count" => ("iterations", "double", list.Select(Count)),
                "animation-timing-function" => ("easings", "global::MicroSugar.Mxui.Animations.IAnimationEasing", list.Select(Easing)),
                "animation-direction" => ("directions", "string", list.Select(v => Choice(v, "normal", "reverse", "alternate", "alternate-reverse"))),
                "animation-fill-mode" => ("fills", Prefix + "DrawingAnimationFillMode", list.Select(Fill)),
                "animation-play-state" => ("paused", "bool", list.Select(v => v == "paused" ? "true" : v == "running" ? "false" : throw new FormatException("Invalid play state."))),
                "transition-property" => ("transitionProperties", Prefix + "DrawingCssProperty", list.SelectMany((v, i) => TransitionProperty(v).Select(code => code + ".AtIndex(" + i.ToString(CultureInfo.InvariantCulture) + ")"))),
                "transition-behavior" => ("transitionBehaviors", "bool", list.Select(v=>v=="normal"?"false":v=="allow-discrete"?"true":throw new FormatException("Invalid transition behavior."))),
                "transition-duration" => ("transitionDurations", "double", list.Select(v => Time(v, false))),
                "transition-delay" => ("transitionDelays", "double", list.Select(v => Time(v, true))),
                "transition-timing-function" => ("transitionEasings", "global::MicroSugar.Mxui.Animations.IAnimationEasing", list.Select(Easing)),
                _ => throw new FormatException("Invalid CSS motion declaration.") };
            args.Add(argument + ": new " + type + "[] { " + string.Join(", ", values) + " }");
        }
        return "new " + Prefix + "DrawingCssMotion(" + string.Join(", ", args) + ")";
        string Name(string name)
        {
            if (name != "none") CssMotionSyntax.ValidateName(name);
            var tracks = new List<string>();
            if (keyframes.TryGetValue(name, out var sourceFrames))
            {
                var frames=sourceFrames.Select(frame=>{var values=new Dictionary<string,string>();foreach(var pair in frame.Values){
                    if(pair.Key=="background-position"){var compiled=DrawingCssBackgroundCompiler.Position(pair.Value);values["background-position-x"]="@"+DrawingCssBackgroundCompiler.ProjectPosition(compiled,true);values["background-position-y"]="@"+DrawingCssBackgroundCompiler.ProjectPosition(compiled,false);}
                    else if(pair.Key is "background-position-x" or "background-position-y")values[pair.Key]="@"+DrawingCssBackgroundCompiler.PositionAxis(pair.Value,pair.Key.EndsWith("-x",StringComparison.Ordinal));else values[pair.Key switch {"color"=>"foreground","border-color"=>"border-brush",_=>pair.Key}]=pair.Value;
                }return new CssMotionSyntax.Frame(frame.Position,values);}).ToArray();
                foreach (var property in frames.SelectMany(f => f.Values.Keys).Where(p => p != "animation-timing-function").Distinct(StringComparer.Ordinal))
                {
                    if (!properties.TryGetValue(property, out var symbol) || !TryType(symbol, out var type, out var mix))
                        throw new FormatException("Unsupported CSS animated property: " + property);
                    var transform = symbol.ValueKind == DrawingCssValueKind.Transform;
                    var dynamicColor = symbol.ValueKind is DrawingCssValueKind.Color or DrawingCssValueKind.Brush && frames.Where(frame=>frame.Values.ContainsKey(property)).Any(frame=>Regex.IsMatch(frame.Values[property],@"(?i)currentcolor|\b(?:var|resource)\("));
                    var contextual = dynamicColor || symbol.ValueKind is DrawingCssValueKind.RelativePoint or DrawingCssValueKind.BrushPositionList or DrawingCssValueKind.BrushSizeList || !transform && symbol.ValueKind is DrawingCssValueKind.Double or DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius or DrawingCssValueKind.BoxShadow &&
                        frames.Where(frame => frame.Values.ContainsKey(property)).Any(frame => DrawingCssLengthCompiler.IsRelative(frame.Values[property]) || DrawingCssLengthCompiler.NeedsLayout(frame.Values[property]));
                    if (contextual && symbol.ValueKind == DrawingCssValueKind.Double && frames.Any(frame => frame.Values.TryGetValue(property, out var value) && value.Contains('%')) &&
                        !new[] { ".WidthProperty", ".HeightProperty", ".MinWidthProperty", ".MinHeightProperty", ".MaxWidthProperty", ".MaxHeightProperty", ".FontSizeProperty" }.Any(suffix => symbol.FieldName.EndsWith(suffix, StringComparison.Ordinal)))
                        throw new FormatException("Percentage keyframes require a sizing or font-size property.");
                    if (contextual && symbol.ValueKind == DrawingCssValueKind.Thickness && frames.Any(frame => frame.Values.TryGetValue(property, out var value) && value.Contains('%')) &&
                        !symbol.FieldName.EndsWith(".MarginProperty", StringComparison.Ordinal) && !symbol.FieldName.EndsWith(".PaddingProperty", StringComparison.Ordinal))
                        throw new FormatException("Percentage box keyframes require margin or padding.");
                    if (transform) type = Prefix + "DrawingCssTransformValue";
                    else if (contextual) type = "object?";
                    var cues = frames.Where(f => f.Values.ContainsKey(property)).Select(f =>
                        "new " + Prefix + "DrawingCssKeyframe<" + type + ">(" +
                        Number(double.Parse(f.Position.TrimEnd('%'), CultureInfo.InvariantCulture) / 100) + ", " +
                        (property is "background-position-x" or "background-position-y" && f.Values[property].StartsWith("@",StringComparison.Ordinal) ? f.Values[property][1..] : transform ? DrawingCssTransformCompiler.Compile(f.Values[property]) : dynamicColor ? DrawingCssCompiler.CompileMotionColor(f.Values[property],symbol.ValueKind) : contextual ? DrawingCssCompiler.CompileCssLiteral(f.Values[property], symbol.ValueKind) : Literal(f.Values[property], symbol)) +
                        (f.Values.TryGetValue("animation-timing-function", out var ease) ? ", " + Easing(ease) : "") + ")");
                    tracks.Add(Prefix + "DrawingCssKeyframeTrack." + (transform ? "CreateTransform" : contextual ? "CreateContextual" : "Create") + "(" + symbol.FieldName + ", new " + Prefix +
                        "DrawingCssKeyframe<" + type + ">[] { " + string.Join(", ", cues) + " }" + (transform ? "" : ", " + mix) + ")");
                }
            }
            return "new " + Prefix + "DrawingCssAnimationName(" + DrawingCssCompiler.Quote(name) +
                (tracks.Count == 0 ? "" : ", " + string.Join(", ", tracks)) + ")";
        }
        IEnumerable<string> TransitionProperty(string name)
        {
            name=name switch {"color"=>"foreground","border-color"=>"border-brush",_=>name};
            if (name == "none") return Array.Empty<string>();
            var symbols = name == "all" ? properties.Values.Where(p=>!p.FieldName.EndsWith(".PositionProperty",StringComparison.Ordinal)).DistinctBy(p => p.FieldName) :
                name == "background-position" ? new[]{"background-position-x","background-position-y"}.Where(properties.ContainsKey).Select(key=>properties[key]) :
                name == "background" ? new[] { "background", "background-color", "background-position-x", "background-position-y", "background-size" }.Where(properties.ContainsKey).Select(key => properties[key]) :
                properties.TryGetValue(name, out var symbol) ? new[] { symbol } : Array.Empty<DrawingCssPropertySymbol>();
            return symbols.Where(p => !p.IsReadOnly && p.ValueKind != DrawingCssValueKind.Boolean && TryType(p, out _, out _)).Select(p => {
                TryType(p, out _, out var mix); return Prefix + "DrawingCssProperty.Create(" + p.FieldName + ", " + mix + ")"; });
        }
    }
    private static string Literal(string value, DrawingCssPropertySymbol p) => p.ValueKind switch {
        DrawingCssValueKind.Brush => "new global::MicroSugar.Mxui.Media.SolidColorBrush(" + DrawingCssValueCompiler.CompileColor(value, false) + ")",
        DrawingCssValueKind.Color => DrawingCssValueCompiler.CompileColor(value, false),
        DrawingCssValueKind.Opacity => DrawingCssValueCompiler.CompileOpacity(value),
        DrawingCssValueKind.Double => DrawingCssCompiler.CompileCssLiteral(value, p.ValueKind),
        DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius => DrawingCssCompiler.CompileLiteral(value, p.ValueKind, stringAttribute: false),
        _ => DrawingCssCompiler.CompileLiteral(value, p.ValueKind, stringAttribute: true) };
    internal static bool TryType(DrawingCssPropertySymbol p, out string type, out string mix)
    {
        var css = Prefix + "DrawingCssInterpolation."; var common = Prefix + "DrawingInterpolators.";
        (type, mix) = p.ValueKind switch {
            DrawingCssValueKind.Double => ("double", css + "Double"), DrawingCssValueKind.Opacity => ("double", css + "Opacity"),
            DrawingCssValueKind.Integer => ("int", css + "Integer"), DrawingCssValueKind.Boolean => ("bool", css + "Boolean"),
            DrawingCssValueKind.Color => ("global::MicroSugar.Mxui.Media.Color" + (p.IsNullable ? "?" : ""), css + (p.IsNullable ? "NullableColor" : "Color")),
            DrawingCssValueKind.Brush => ("global::MicroSugar.Mxui.Media.Brush?", css + "Brush"),
            DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius or DrawingCssValueKind.Point or DrawingCssValueKind.Size =>
                ("global::MicroSugar.Mxui." + p.ValueKind, common + p.ValueKind),
            DrawingCssValueKind.BoxShadow => ("global::MicroSugar.Mxui.Rendering.DrawingBoxShadowCollection", css + "BoxShadow"),
            DrawingCssValueKind.Transform => ("global::MicroSugar.Mxui.Rendering.DrawingTransform", Prefix + "DrawingCssTransformValue.InterpolateMatrix"),
            DrawingCssValueKind.RelativePoint => ("global::MicroSugar.Mxui.Rendering.RelativePoint", css + "RelativePoint"),
            DrawingCssValueKind.BrushPositionList => (Prefix + "DrawingBrushList<" + Prefix + "DrawingBrushPosition>", Prefix + "DrawingBrushInterpolation.Positions"),
            DrawingCssValueKind.BrushSizeList => (Prefix + "DrawingBrushList<" + Prefix + "DrawingBrushSize>", Prefix + "DrawingBrushInterpolation.Sizes"),
            _ => ("", "") };
        if (p.IsNullable && p.ValueKind is DrawingCssValueKind.Double or DrawingCssValueKind.Integer or DrawingCssValueKind.Boolean)
        {
            type += "?";
            mix = p.ValueKind switch { DrawingCssValueKind.Double => css + "NullableDouble",
                DrawingCssValueKind.Integer => css + "NullableInteger", _ => css + "NullableBoolean" };
        }
        return type.Length > 0 && !p.IsReadOnly && DrawingCssCompiler.IsValidQualifiedType(p.FieldName);
    }
    private static string Choice(string value, params string[] choices) => choices.Contains(value) ? DrawingCssCompiler.Quote(value) : throw new FormatException("Invalid CSS animation option.");
    private static string Fill(string value) => Prefix + "DrawingAnimationFillMode." + (value switch {
        "none" => "None", "forwards" => "Forward", "backwards" => "Backward", "both" => "Both", _ => throw new FormatException("Invalid fill mode.") });
    private static string Count(string value) => value == "infinite" ? "double.PositiveInfinity" :
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var count) && double.IsFinite(count) && count >= 0 ? Number(count) : throw new FormatException("Invalid iteration count.");
    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture) + "d";
    private static string Time(string value, bool negative)
    {
        var unit = value.EndsWith("ms", StringComparison.Ordinal) ? 2 : value.EndsWith("s", StringComparison.Ordinal) ? 1 : 0;
        if (unit == 0 || !double.TryParse(value[..^unit], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ||
            !double.IsFinite(n) || !negative && n < 0 || Math.Abs(n) > 1e12) throw new FormatException("Invalid CSS time.");
        return Number(n * (unit == 1 ? 1000 : 1));
    }
    private static string Easing(string value)
    {
        var curve = DrawingAnimationEasingCompiler.Compile(value);
        return curve.Function ?? "new global::MicroSugar.Mxui.Animations.QuadraticEasing(global::MicroSugar.Mxui.Animations.QuadraticEasingMode." + curve.Enum + ")";
    }
}

